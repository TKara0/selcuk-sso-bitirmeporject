using Selcuk.Otomasyon.Mezuniyet.Sozlesme;
using Selcuk.Otomasyon.Ortak;

namespace Selcuk.Otomasyon.Mezuniyet.Veri;

/// <summary>
/// "Melez" veri kaynağı: "Mezuniyet durumum"daki GNO ve AKTS (kurumsal öğrencinin kendi ogrenci_no'su) ile komisyon,
/// bölüm sekreteri ve fakülte sekreteri listelerindeki adaylar (kurumsal personel) fakülte test API'sinden; ders, staj ve
/// süreç durumu örnek veriden. Diğer her şey Mock ile aynıdır. API 2.1.0'da mezuniyet uygunluğu alanı yoktur: aday 4.
/// sınıf ve üstü öğrencidir, uygunluk API'deki AKTS ve GANO'nun öğrencinin bölüm şartlarıyla (gereken AKTS, GNO alt
/// sınırı) karşılaştırılmasıdır.
/// </summary>
public sealed class MelezMezuniyetVeriKaynagi(
    MockMezuniyetVeriKaynagi ornek,
    FakulteApiIstemcisi api,
    FakulteApiAyarlari ayarlar,
    FakulteVeriBildirimi bildirim,
    BolumSartlari<MezuniyetSartlari> sartlar,
    IHttpContextAccessor httpContextAccessor) : IMezuniyetVeriKaynagi
{
    /// <summary>Bu sınıf ve üstündeki öğrenci mezuniyet adayıdır (lisans programı dört yıl).</summary>
    public const int AdaySinifi = 4;

    public Task<IReadOnlyList<MezuniyetAdayi>> DurumumAsync(CancellationToken cancellationToken = default) =>
        ornek.DurumumAsync(cancellationToken);

    public Task<IReadOnlyList<IlisikKesmeBirimi>> IlisikKesmeAsync(CancellationToken cancellationToken = default) =>
        ornek.IlisikKesmeAsync(cancellationToken);

    public Task<IReadOnlyList<MezuniyetAdayi>> AdaylarAsync(MezuniyetDurumu? durum, CancellationToken cancellationToken = default) =>
        ornek.AdaylarAsync(durum, cancellationToken);

    public Task<IReadOnlyList<MezuniyetAdayi>> FakulteListeleriAsync(CancellationToken cancellationToken = default) =>
        ornek.FakulteListeleriAsync(cancellationToken);

    public async Task<IReadOnlyList<FakulteAdayi>?> FakulteAdaylariAsync(
        bool fakulteGeneli, CancellationToken cancellationToken = default)
    {
        var kapsam = Kapsam;
        if (!ayarlar.Etkin || kapsam.PersonelEposta is null)
        {
            return null;
        }

        var sonuc = fakulteGeneli
            ? await api.GetFakulteOgrencileriAsync(kapsam.Fakulte, cancellationToken)
            : await api.GetBolumOgrencileriAsync(kapsam.Bolum, kapsam.Fakulte, cancellationToken);
        if (sonuc.Basarisiz)
        {
            bildirim.Hata(sonuc.Durum);
            return null;
        }

        bildirim.Fakulteden();
        var adaylar = (sonuc.Veri ?? []).Where(o => o.Sinif >= AdaySinifi).ToList();
        await sartlar.YukleAsync(adaylar.Select(o => ((string?)o.Fakulte.Trim(), (string?)FakulteKurallari.BolumAdi(o.Bolum))),
            cancellationToken);
        return [.. adaylar.Select(o =>
        {
            var bolum = FakulteKurallari.BolumAdi(o.Bolum);
            var ornekKayit = OrnekMezuniyetVerisi.Kayitlar
                .Where(a => a.OgrenciNo == o.OgrenciNo && a.Bolum == bolum && a.Fakulte == o.Fakulte)
                .OrderByDescending(a => a.BasvuruTarihi ?? DateOnly.MaxValue).FirstOrDefault();
            return new FakulteAdayi(o.OgrenciNo, o.AdSoyad, bolum, o.Gano, o.Akts, MezunOlabilir(o), ornekKayit);
        })];
    }

    private KullaniciKapsami Kapsam => KullaniciKapsami.Oku(
        httpContextAccessor.HttpContext?.User ?? throw new InvalidOperationException("İstek dışında veri okunamaz."));

    public async Task<FakulteMezuniyetBilgisi?> FakulteBilgisiAsync(CancellationToken cancellationToken = default)
    {
        if (!ayarlar.Etkin || Kapsam.OgrenciNo is not { } ogrenciNo)
        {
            return null;
        }

        var sonuc = await api.GetOgrenciAsync(ogrenciNo, cancellationToken);
        if (sonuc.Basarisiz)
        {
            bildirim.Hata(sonuc.Durum);
            return null;
        }

        bildirim.Fakulteden();
        if (sonuc.Veri is not { } o)
        {
            return null;
        }

        await sartlar.YukleAsync([(o.Fakulte.Trim(), FakulteKurallari.BolumAdi(o.Bolum))], cancellationToken);
        return new FakulteMezuniyetBilgisi(o.Gano, o.Akts, MezunOlabilir(o));
    }

    /// <summary>Öğrencinin kendi bölümünün şartlarıyla: AKTS ve GANO yeterli mi.</summary>
    private bool MezunOlabilir(FakulteOgrenci o)
    {
        var sart = sartlar.Icin(o.Fakulte.Trim(), FakulteKurallari.BolumAdi(o.Bolum));
        return o.Akts >= sart.GerekenAkts && o.Gano >= sart.GnoAltSiniri;
    }
}
