namespace Selcuk.Istemci.Ortak;

/// <summary>
/// Alt uygulamaların "Uygulamalarım" bağlantısı için kimlik sunucusunun kök adresi. Adres yalnızca "Kimlik:Authority"
/// ayarından türetilir (kullanıcı girdisinden adres türetilmez); ayar https veya http://127.0.0.1 değilse
/// (veya kullanıcı bilgisi içeriyorsa) null olur ve bağlantı gösterilmez. Uygulamanın ortamı Development ise loopback
/// http de (TekSifre uyum modu, http://localhost:5000; <see cref="YerelHttpAdresi"/>) kabul edilir. AddSelcukSSO bunu
/// servis olarak kaydeder; Authority kullanım anında okunur.
/// </summary>
public sealed record KimlikSunucusuBilgisi(string? Adres)
{
    public static string? Koku(string? authority) => Koku(authority, ortamAdi: null);

    /// <summary>Ortam Development ise loopback http Authority de kabul edilir; diğer kurallar aynı.</summary>
    public static string? Koku(string? authority, string? ortamAdi) =>
        Uri.TryCreate(authority, UriKind.Absolute, out var adres) && string.IsNullOrEmpty(adres.UserInfo)
        && (adres.Scheme == Uri.UriSchemeHttps || (adres.Scheme == Uri.UriSchemeHttp && adres.Host == "127.0.0.1")
            || YerelHttpAdresi.GelistirmedeKabulMu(authority, ortamAdi))
            ? adres.GetLeftPart(UriPartial.Authority) + "/"
            : null;
}
