using Selcuk.Otomasyon.Danismanlik.Sozlesme;
using Selcuk.Otomasyon.Ortak;

namespace Selcuk.Otomasyon.Danismanlik.Veri;

/// <summary>
/// "Melez" veri kaynağı: öğrenci ve danışman bilgisi fakülte test API'sinden; görüşme notları ve talepleri örnek
/// veriden. personel_eposta/ogrenci_no claim'i olmayan (yerel) kullanıcıda ve API kapalı ayarlıyken Mock ile aynıdır.
/// API verisi kullanılamazsa örnek veriye döner ve bildirim bırakır. Kapsam: danışman yalnızca kendi e-postasının
/// listesini (GET danisman/{eposta}), öğrenci yalnızca kendi numarasının kaydını, bölüm başkanı yalnızca kendi
/// bölümünün danışmanlarını (GET birim/{kod}/danismanlar) ve onların bu bölümdeki öğrencilerini görür.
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
        if (!ayarlar.Etkin || k.PersonelEposta is not { } eposta)
        {
            return await ornek.OgrencilerimAsync(cancellationToken);
        }

        var sonuc = await api.GetDanismanAsync(eposta, cancellationToken);
        if (sonuc.Basarisiz)
        {
            bildirim.Hata(sonuc.Durum);
            return await ornek.OgrencilerimAsync(cancellationToken);
        }

        // 404: danışman değil, "kayıt yok" (boş liste).
        bildirim.Fakulteden();
        return sonuc.Veri is { } liste
            ? [.. liste.Ogrenciler.Select(o => Kayit(o, liste.Eposta, liste.UnvanAdSoyad))]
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
        if (sonuc.Basarisiz)
        {
            bildirim.Hata(sonuc.Durum);
            return await ornek.KaydimAsync(cancellationToken);
        }

        bildirim.Fakulteden();
        return sonuc.Veri is { } o ? [Kayit(o, FakulteApiIstemcisi.Eposta(o.DanismanEposta), o.Danisman)] : [];
    }

    public async Task<IReadOnlyList<DanismanlikOgrencisi>> BolumOgrencileriAsync(CancellationToken cancellationToken = default)
    {
        var k = Kapsam;
        if (!ayarlar.Etkin || k.PersonelEposta is null)
        {
            return await ornek.BolumOgrencileriAsync(cancellationToken);
        }

        var danismanlar = await api.GetBolumDanismanlariAsync(k.Bolum, k.Fakulte, cancellationToken);
        if (danismanlar.Basarisiz)
        {
            return await HataAsync(danismanlar.Durum, cancellationToken);
        }

        var ogrenciler = new Dictionary<string, DanismanlikOgrencisi>(StringComparer.Ordinal);
        foreach (var danisman in danismanlar.Veri ?? [])
        {
            var sonuc = await api.GetDanismanAsync(danisman.Eposta!, cancellationToken);
            if (sonuc.Basarisiz)
            {
                // İlk hatada durulur: kalan istekler yapılmaz.
                return await HataAsync(sonuc.Durum, cancellationToken);
            }

            foreach (var o in sonuc.Veri?.Ogrenciler ?? [])
            {
                var kayit = Kayit(o, danisman.Eposta, sonuc.Veri!.UnvanAdSoyad);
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
        if (!ayarlar.Etkin || k.PersonelEposta is null || bildirim.Ulasilamadi)
        {
            return null;
        }

        var sonuc = await api.GetBolumDanismanlariAsync(k.Bolum, k.Fakulte, cancellationToken);
        return sonuc.Durum switch
        {
            FakulteDurumu.Var => [.. sonuc.Veri!.Select(d => new DanismanAdayi(d.Eposta!, d.UnvanAdSoyad.Trim()))],
            FakulteDurumu.Yok => [],
            _ => null,
        };
    }

    private async Task<IReadOnlyList<DanismanlikOgrencisi>> HataAsync(FakulteDurumu durum, CancellationToken cancellationToken)
    {
        bildirim.Hata(durum);
        return await ornek.BolumOgrencileriAsync(cancellationToken);
    }

    /// <summary>API kaydı: AKTS API'dendir (2.1.0); son görüşme uygulamanın kendi notlarındandır.</summary>
    private DanismanlikOgrencisi Kayit(FakulteOgrenci o, string? danismanEposta, string? danisman)
    {
        var kullaniciAdi = Kapsam.KullaniciAdi;
        var sonGorusme = OrnekDanismanlikVerisi.Notlar
            .Where(n => n.OgrenciNo == o.OgrenciNo && n.DanismanKullaniciAdi == kullaniciAdi)
            .Select(n => (DateOnly?)n.Tarih).Max();
        var atanmis = !string.IsNullOrWhiteSpace(danisman);
        return new DanismanlikOgrencisi(o.OgrenciNo, o.AdSoyad, o.Fakulte.Trim(), FakulteKurallari.BolumAdi(o.Bolum),
            o.Sinif, (int)Math.Round(o.Akts, MidpointRounding.AwayFromZero), o.Gano,
            atanmis ? danismanEposta : null, atanmis ? danisman!.Trim() : null, sonGorusme, o.OgrenimDurumu.Trim());
    }
}
