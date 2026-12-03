using Selcuk.Otomasyon.BolumKurul.Sozlesme;
using Selcuk.Otomasyon.Ortak;

namespace Selcuk.Otomasyon.BolumKurul.Veri;

/// <summary>
/// "Melez" veri kaynağı: kurul üyeleri (kullanıcının bölümünün akademik personeli) fakülte test API'sinden; toplantı,
/// karar ve katılım kayıtları örnek veriden.
/// </summary>
public sealed class MelezBolumKurulVeriKaynagi(
    MockBolumKurulVeriKaynagi ornek,
    FakulteApiIstemcisi api,
    FakulteApiAyarlari ayarlar,
    FakulteVeriBildirimi bildirim,
    IHttpContextAccessor httpContextAccessor) : IBolumKurulVeriKaynagi
{
    public Task<IReadOnlyList<Toplanti>> ToplantilarAsync(CancellationToken cancellationToken = default) =>
        ornek.ToplantilarAsync(cancellationToken);

    public Task<IReadOnlyList<Toplanti>> FakulteKararlariAsync(CancellationToken cancellationToken = default) =>
        ornek.FakulteKararlariAsync(cancellationToken);

    public async Task<IReadOnlyList<KurulUyesi>?> KurulUyeleriAsync(CancellationToken cancellationToken = default)
    {
        var k = KullaniciKapsami.Oku(
            httpContextAccessor.HttpContext?.User ?? throw new InvalidOperationException("İstek dışında veri okunamaz."));
        if (!ayarlar.Etkin || k.Sicil is null)
        {
            return null;
        }

        var sonuc = await api.GetBolumAkademikPersoneliAsync(k.Bolum, k.Fakulte, cancellationToken);
        if (sonuc.Durum == FakulteDurumu.Ulasilamiyor)
        {
            bildirim.Ulasilamiyor();
            return null;
        }

        bildirim.Fakulteden();
        return [.. (sonuc.Veri ?? []).Select(p => new KurulUyesi(p.Sicil, $"{p.Unvan.Trim()} {p.AdSoyad.Trim()}"))];
    }
}
