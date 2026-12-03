using Selcuk.Otomasyon.Mezuniyet.Sozlesme;
using Selcuk.Otomasyon.Ortak;

namespace Selcuk.Otomasyon.Mezuniyet.Veri;

/// <summary>
/// "Melez" veri kaynağı: "Mezuniyet durumum"daki GNO ve mezuniyet uygunluğu (kurumsal öğrencinin kendi ogrenci_no'su)
/// ile komisyon, bölüm sekreteri ve fakülte sekreteri listelerindeki adaylar (sicili olan personel) fakülte test
/// API'sinden; AKTS, ders, staj ve süreç durumu örnek veriden. Diğer her şey Mock ile aynıdır.
/// </summary>
public sealed class MelezMezuniyetVeriKaynagi(
    MockMezuniyetVeriKaynagi ornek,
    FakulteApiIstemcisi api,
    FakulteApiAyarlari ayarlar,
    FakulteVeriBildirimi bildirim,
    IHttpContextAccessor httpContextAccessor) : IMezuniyetVeriKaynagi
{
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
        if (!ayarlar.Etkin || kapsam.Sicil is null)
        {
            return null;
        }

        var sonuc = fakulteGeneli
            ? await api.GetFakulteOgrencileriAsync(kapsam.Fakulte, cancellationToken)
            : await api.GetBolumOgrencileriAsync(kapsam.Bolum, kapsam.Fakulte, cancellationToken);
        if (sonuc.Durum == FakulteDurumu.Ulasilamiyor)
        {
            bildirim.Ulasilamiyor();
            return null;
        }

        bildirim.Fakulteden();
        return [.. (sonuc.Veri ?? [])
            .Where(o => o.MezunOlabilir || o.OgrenimDurumu.Trim() == MezuniyetAsamasinda)
            .Select(o =>
            {
                var bolum = FakulteKurallari.BolumAdi(o.Bolum);
                var ornekKayit = OrnekMezuniyetVerisi.Kayitlar
                    .Where(a => a.OgrenciNo == o.OgrenciNo && a.Bolum == bolum && a.Fakulte == o.Fakulte)
                    .OrderByDescending(a => a.BasvuruTarihi ?? DateOnly.MaxValue).FirstOrDefault();
                return new FakulteAdayi(o.OgrenciNo, o.AdSoyad.Trim(), bolum, o.Gano, o.MezunOlabilir, ornekKayit);
            })];
    }

    private const string MezuniyetAsamasinda = "Mezuniyet Aşamasında";

    private KullaniciKapsami Kapsam => KullaniciKapsami.Oku(
        httpContextAccessor.HttpContext?.User ?? throw new InvalidOperationException("İstek dışında veri okunamaz."));

    public async Task<FakulteMezuniyetBilgisi?> FakulteBilgisiAsync(CancellationToken cancellationToken = default)
    {
        if (!ayarlar.Etkin || Kapsam.OgrenciNo is not { } ogrenciNo)
        {
            return null;
        }

        var sonuc = await api.GetOgrenciAsync(ogrenciNo, cancellationToken);
        if (sonuc.Durum == FakulteDurumu.Ulasilamiyor)
        {
            bildirim.Ulasilamiyor();
            return null;
        }

        bildirim.Fakulteden();
        return sonuc.Veri is { } o ? new FakulteMezuniyetBilgisi(o.Gano, o.MezunOlabilir) : null;
    }
}
