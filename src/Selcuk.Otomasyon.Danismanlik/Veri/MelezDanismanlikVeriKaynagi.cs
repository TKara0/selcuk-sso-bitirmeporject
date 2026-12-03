using Selcuk.Otomasyon.Danismanlik.Sozlesme;
using Selcuk.Otomasyon.Ortak;

namespace Selcuk.Otomasyon.Danismanlik.Veri;

/// <summary>
/// "Melez" veri kaynağı: öğrenci, danışman ve personel bilgisi fakülte test API'sinden; görüşme notları ve talepleri
/// örnek veriden. Sicil/ogrenci_no claim'i olmayan (yerel) kullanıcıda ve API kapalı ayarlıyken Mock ile aynıdır.
/// API'ye ulaşılamazsa örnek veriye döner ve bildirim bırakır. Kapsam: danışman yalnızca kendi sicilinin listesini,
/// öğrenci yalnızca kendi numarasının kaydını, bölüm başkanı yalnızca kendi bölümünün biriminin personelini ve o
/// danışmanların bu bölümdeki öğrencilerini görür.
/// </summary>
public sealed class MelezDanismanlikVeriKaynagi(
    MockDanismanlikVeriKaynagi ornek,
    FakulteApiIstemcisi api,
    FakulteApiAyarlari ayarlar,
    FakulteVeriBildirimi bildirim,
    IHttpContextAccessor httpContextAccessor) : IDanismanlikVeriKaynagi
{
    private KullaniciKapsami Kapsam => KullaniciKapsami.Oku(
        httpContextAccessor.HttpContext?.User ?? throw new InvalidOperationException("İstek dışında veri okunamaz."));

    public async Task<IReadOnlyList<DanismanlikOgrencisi>> OgrencilerimAsync(CancellationToken cancellationToken = default)
    {
        var k = Kapsam;
        if (!ayarlar.Etkin || k.Sicil is not { } sicil)
        {
            return await ornek.OgrencilerimAsync(cancellationToken);
        }

        var sonuc = await api.GetDanismanOgrencileriAsync(sicil, cancellationToken);
        if (sonuc.Durum == FakulteDurumu.Ulasilamiyor)
        {
            bildirim.Ulasilamiyor();
            return await ornek.OgrencilerimAsync(cancellationToken);
        }

        bildirim.Fakulteden();
        return sonuc.Veri is { } liste
            ? [.. liste.Ogrenciler.Select(o => Kayit(o, sicil, liste.Danisman))]
            : [];
    }

    // Görüşme notları ve talepler uygulamanın kendi kayıtlarıdır.
    public Task<IReadOnlyList<GorusmeNotu>> GorusmeNotlarimAsync(CancellationToken cancellationToken = default) =>
        ornek.GorusmeNotlarimAsync(cancellationToken);

    public Task<IReadOnlyList<GorusmeTalebi>> TaleplerimAsync(CancellationToken cancellationToken = default) =>
        ornek.TaleplerimAsync(cancellationToken);

    public async Task<IReadOnlyList<DanismanlikOgrencisi>> KaydimAsync(CancellationToken cancellationToken = default)
    {
        if (!ayarlar.Etkin || Kapsam.OgrenciNo is not { } ogrenciNo)
        {
            return await ornek.KaydimAsync(cancellationToken);
        }

        var sonuc = await api.GetOgrenciAsync(ogrenciNo, cancellationToken);
        if (sonuc.Durum == FakulteDurumu.Ulasilamiyor)
        {
            bildirim.Ulasilamiyor();
            return await ornek.KaydimAsync(cancellationToken);
        }

        bildirim.Fakulteden();
        return sonuc.Veri is { } o ? [Kayit(o, o.DanismanSicil, o.Danisman)] : [];
    }

    public async Task<IReadOnlyList<DanismanlikOgrencisi>> BolumOgrencileriAsync(CancellationToken cancellationToken = default)
    {
        var k = Kapsam;
        if (!ayarlar.Etkin || k.Sicil is null)
        {
            return await ornek.BolumOgrencileriAsync(cancellationToken);
        }

        if (await AkademisyenlerAsync(k, cancellationToken) is not { } akademisyenler)
        {
            return await UlasilamadiAsync(cancellationToken);
        }

        var ogrenciler = new Dictionary<string, DanismanlikOgrencisi>(StringComparer.Ordinal);
        foreach (var akademisyen in akademisyenler)
        {
            var sonuc = await api.GetDanismanOgrencileriAsync(akademisyen.Sicil, cancellationToken);
            if (sonuc.Durum == FakulteDurumu.Ulasilamiyor)
            {
                // İlk hatada durulur: kalan istekler yapılmaz.
                return await UlasilamadiAsync(cancellationToken);
            }

            foreach (var o in sonuc.Veri?.Ogrenciler ?? [])
            {
                var kayit = Kayit(o, akademisyen.Sicil, Ad(akademisyen));
                if (k.Kapsar(KayitKapsami.Bolum, null, kayit.Bolum, kayit.Fakulte))
                {
                    ogrenciler.TryAdd(kayit.OgrenciNo, kayit);
                }
            }
        }

        bildirim.Fakulteden();
        return [.. ogrenciler.Values.OrderBy(o => o.OgrenciNo, StringComparer.Ordinal)];
    }

    public async Task<IReadOnlyList<DanismanAdayi>?> DanismanAdaylariAsync(CancellationToken cancellationToken = default)
    {
        var k = Kapsam;
        if (!ayarlar.Etkin || k.Sicil is null || bildirim.Ulasilamadi)
        {
            return null;
        }

        return await AkademisyenlerAsync(k, cancellationToken) is { } akademisyenler
            ? [.. akademisyenler.Select(a => new DanismanAdayi(a.Sicil, Ad(a)))]
            : null;
    }

    private async Task<IReadOnlyList<DanismanlikOgrencisi>> UlasilamadiAsync(CancellationToken cancellationToken)
    {
        bildirim.Ulasilamiyor();
        return await ornek.BolumOgrencileriAsync(cancellationToken);
    }

    /// <summary>
    /// Kullanıcının bölümünün birimindeki akademik personel. Birim yoksa boş; API'ye ulaşılamazsa null.
    /// </summary>
    private async Task<IReadOnlyList<FakultePersonel>?> AkademisyenlerAsync(KullaniciKapsami k, CancellationToken cancellationToken)
    {
        var birimler = await api.GetBirimlerAsync(cancellationToken);
        if (birimler.Veri is null)
        {
            return null;
        }

        var birim = birimler.Veri.FirstOrDefault(b => FakulteKurallari.BirimdenBolum(b.BirimAdi) is { } bolum
            && k.Kapsar(KayitKapsami.Bolum, null, bolum, b.Fakulte.Trim()));
        if (birim is null)
        {
            return [];
        }

        var personel = await api.GetBirimPersoneliAsync(birim.BirimKod, cancellationToken);
        return personel.Durum switch
        {
            FakulteDurumu.Var => [.. personel.Veri!.Personel!.Where(p => FakulteKurallari.AkademikMi(p.Unvan))],
            FakulteDurumu.Yok => [],
            _ => null,
        };
    }

    private static string Ad(FakultePersonel personel) => $"{personel.Unvan.Trim()} {personel.AdSoyad.Trim()}";

    /// <summary>API kaydı: AKTS yoktur (gösterilmez); son görüşme uygulamanın kendi notlarındandır.</summary>
    private DanismanlikOgrencisi Kayit(FakulteOgrenci o, string? danismanSicil, string? danisman)
    {
        var kullaniciAdi = Kapsam.KullaniciAdi;
        var sonGorusme = OrnekDanismanlikVerisi.Notlar
            .Where(n => n.OgrenciNo == o.OgrenciNo && n.DanismanKullaniciAdi == kullaniciAdi)
            .Select(n => (DateOnly?)n.Tarih).Max();
        var atanmis = !string.IsNullOrWhiteSpace(danisman);
        return new DanismanlikOgrencisi(o.OgrenciNo, o.AdSoyad.Trim(), o.Fakulte.Trim(), FakulteKurallari.BolumAdi(o.Bolum),
            o.Sinif, ToplamAkts: 0, o.Gano, atanmis ? danismanSicil : null, atanmis ? danisman!.Trim() : null, sonGorusme,
            o.OgrenimDurumu.Trim());
    }
}
