using Selcuk.Otomasyon.LisansProjeleri.Sozlesme;
using Selcuk.Otomasyon.Ortak;

namespace Selcuk.Otomasyon.LisansProjeleri.Veri;

/// <summary>
/// "Melez" veri kaynağı: eşleştirme ekranının hocaları (bölümün akademik personeli) ve 4. sınıf öğrencileri (sicili olan
/// bölüm başkanı) fakülte test API'sinden; konu, eşleşme ve diğer ekranlar örnek veriden.
/// </summary>
public sealed class MelezLisansProjeleriVeriKaynagi(
    MockLisansProjeleriVeriKaynagi ornek,
    FakulteApiIstemcisi api,
    FakulteApiAyarlari ayarlar,
    FakulteVeriBildirimi bildirim,
    IHttpContextAccessor httpContextAccessor) : ILisansProjeleriVeriKaynagi
{
    public Task<IReadOnlyList<ProjeKonusu>> KonularAsync(CancellationToken cancellationToken = default) =>
        ornek.KonularAsync(cancellationToken);

    public Task<IReadOnlyList<LisansProjesi>> ProjelerimAsync(CancellationToken cancellationToken = default) =>
        ornek.ProjelerimAsync(cancellationToken);

    public Task<IReadOnlyList<ProjeKonusu>> KonularimAsync(CancellationToken cancellationToken = default) =>
        ornek.KonularimAsync(cancellationToken);

    public Task<IReadOnlyList<LisansProjesi>> DanismanligimdakiProjelerAsync(CancellationToken cancellationToken = default) =>
        ornek.DanismanligimdakiProjelerAsync(cancellationToken);

    public Task<IReadOnlyList<LisansProjesi>> ProjelerAsync(CancellationToken cancellationToken = default) =>
        ornek.ProjelerAsync(cancellationToken);

    public async Task<FakulteEslestirme?> FakulteEslestirmeAsync(CancellationToken cancellationToken = default)
    {
        var k = KullaniciKapsami.Oku(
            httpContextAccessor.HttpContext?.User ?? throw new InvalidOperationException("İstek dışında veri okunamaz."));
        if (!ayarlar.Etkin || k.Sicil is null)
        {
            return null;
        }

        var hocalar = await api.GetBolumAkademikPersoneliAsync(k.Bolum, k.Fakulte, cancellationToken);
        var ogrenciler = hocalar.Durum == FakulteDurumu.Ulasilamiyor
            ? new FakulteSonucu<IReadOnlyList<FakulteOgrenci>>(FakulteDurumu.Ulasilamiyor, null)
            : await api.GetBolumOgrencileriAsync(k.Bolum, k.Fakulte, cancellationToken);
        if (ogrenciler.Durum == FakulteDurumu.Ulasilamiyor)
        {
            bildirim.Ulasilamiyor();
            return null;
        }

        bildirim.Fakulteden();
        var projeler = await ornek.ProjelerAsync(cancellationToken);
        return new FakulteEslestirme(
            [.. (hocalar.Veri ?? []).Select(h => $"{h.Unvan.Trim()} {h.AdSoyad.Trim()}")],
            [.. (ogrenciler.Veri ?? []).Where(o => o.Sinif == 4).Select(o => new ProjeOgrencisi(
                o.OgrenciNo, o.AdSoyad.Trim(), projeler.FirstOrDefault(p => p.OgrenciNo == o.OgrenciNo)))]);
    }
}
