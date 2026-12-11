using Microsoft.Extensions.Caching.Memory;

namespace Selcuk.Identity.Kurumsal;

/// <summary>
/// Fakülte API'sinin GET /ayarlar yanıtı (bölümler ve başkanları), <see cref="OnbellekSuresi"/> boyunca bellekte. Yalnızca
/// başarılı yanıt saklanır; hata bir sonraki istekte yeniden denenir. Kurumsal giriş, Bölüm yönetimi ekranı ve her
/// istekteki başkanlık denetimi (<see cref="Yonetim.BolumBaskanligi"/>) aynı kaynağı kullanır.
/// </summary>
public sealed class KurumsalAyarKaynagi(
    KurumsalApiIstemcisi api,
    KurumsalHesapAyarlari ayarlar,
    IMemoryCache onbellek,
    ILogger<KurumsalAyarKaynagi> logger)
{
    public static readonly TimeSpan OnbellekSuresi = TimeSpan.FromMinutes(5);

    /// <summary>
    /// Başkanlık denetimi her sayfada (hesap menüsü) çalışır: API kullanılamadığında her istek zaman aşımını beklemesin
    /// diye hata bu kadar süre hatırlanır ve bu sürede API başkanlığı doğrudan verilmez (fail-closed).
    /// </summary>
    public static readonly TimeSpan HataSuresi = TimeSpan.FromSeconds(30);

    /// <summary>Bölümler. API kullanılamazsa <see cref="KurumsalServisException"/>.</summary>
    public async Task<IReadOnlyList<KurumsalBolumAyari>> BolumlerAsync(CancellationToken cancellationToken)
    {
        var anahtar = $"kurumsal-ayarlar:{ayarlar.ApiAdresi}";
        if (onbellek.TryGetValue(anahtar, out IReadOnlyList<KurumsalBolumAyari>? bolumler) && bolumler is not null)
        {
            return bolumler;
        }

        bolumler = await api.AyarlarAsync(cancellationToken);
        onbellek.Set(anahtar, bolumler, OnbellekSuresi);
        return bolumler;
    }

    /// <summary>
    /// API'ye göre bu e-posta verilen bölümün başkanı mı (bölüm adı <see cref="FakulteKurallari.BolumAdi"/> ile). API
    /// kullanılamazsa false (fail-closed): API'den gelen başkanlık verilmez; yapılandırmadaki başkanlık bundan etkilenmez.
    /// </summary>
    public async Task<bool> BaskanMiAsync(string eposta, string? fakulte, string? bolum, CancellationToken cancellationToken)
    {
        if (!ayarlar.Etkin || string.IsNullOrWhiteSpace(fakulte) || string.IsNullOrWhiteSpace(bolum))
        {
            return false;
        }

        var hataAnahtari = $"kurumsal-ayarlar-hata:{ayarlar.ApiAdresi}";
        if (onbellek.TryGetValue(hataAnahtari, out _))
        {
            return false;
        }

        try
        {
            return (await BolumlerAsync(cancellationToken))
                .Any(b => BaskaniMi(b, eposta) && b.Fakulte!.Trim() == fakulte && BolumAdi(b) == bolum);
        }
        catch (KurumsalServisException ex)
        {
            logger.LogWarning("Başkanlık denetimi: fakülte verisi kullanılamadı, API başkanlığı verilmedi: {Neden}", ex.Neden);
            onbellek.Set(hataAnahtari, true, HataSuresi);
            return false;
        }
    }

    public static bool BaskaniMi(KurumsalBolumAyari bolum, string eposta) =>
        string.Equals(bolum.BolumBaskaniEposta?.Trim(), eposta, StringComparison.OrdinalIgnoreCase);

    public static string BolumAdi(KurumsalBolumAyari bolum) => FakulteKurallari.BolumAdi(bolum.Bolum!);
}
