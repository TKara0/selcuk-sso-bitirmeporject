namespace Selcuk.Istemci.Ortak;

/// <summary>
/// Kimlik sunucusu adresi için tek "yerel http" kuralı (R24, R25). Kimlik sunucusu yalnızca TekSifre uyum modunda
/// http çalışır (http://localhost:5000); alt uygulamalar bu adresi yalnızca loopback olduğunda kabul eder. Loopback
/// olmayan http her yerde reddedilir. Demo.Api bu dosyayı bağlantıyla derler (proje referansı yok).
/// </summary>
public static class YerelHttpAdresi
{
    /// <summary>Adres http, loopback (localhost, 127.0.0.1, [::1]) ve kullanıcı bilgisi içermiyor mu.</summary>
    public static bool LoopbackMi(string? adres) =>
        Uri.TryCreate(adres, UriKind.Absolute, out var uri) && LoopbackMi(uri);

    /// <inheritdoc cref="LoopbackMi(string?)"/>
    public static bool LoopbackMi(Uri adres) =>
        adres.IsAbsoluteUri && adres.Scheme == Uri.UriSchemeHttp && adres.IsLoopback && string.IsNullOrEmpty(adres.UserInfo);

    /// <summary>
    /// Adres loopback http ve uygulamanın kendi ortamı Development mı: yalnızca o zaman "Uygulamalarım" bağlantısı ve
    /// bölüm şartı okuması http kimlik sunucusunu kullanır.
    /// </summary>
    public static bool GelistirmedeKabulMu(string? adres, string? ortamAdi) =>
        LoopbackMi(adres) && string.Equals(ortamAdi, "Development", StringComparison.OrdinalIgnoreCase);
}
