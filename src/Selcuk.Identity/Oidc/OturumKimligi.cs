using System.Globalization;
using System.Security.Claims;
using System.Security.Cryptography;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Identity;
using Microsoft.IdentityModel.Tokens;
using static OpenIddict.Abstractions.OpenIddictConstants;

namespace Selcuk.Identity.Oidc;

/// <summary>
/// Kimlik sunucusundaki her oturum için bir oturum kimliği (sid) üretir ve oturum çerezinde taşır.
/// sid, id_token'a yazılır ve Back-Channel Logout'ta istemcilerin hangi oturumu kapatacağını belirtir.
/// </summary>
public static class OturumKimligi
{
    public static string Yeni() => Base64UrlEncoder.Encode(RandomNumberGenerator.GetBytes(16));

    private static readonly object DogrulamaIsareti = new();

    /// <summary>
    /// Bu istekte kullanıcı kimliğini yeniden kanıtlıyor (şifre, girişin ikinci adımı veya kurumsal doğrulama): açılacak
    /// oturumun auth_time'ı yenilenir. İşaretsiz yeniden imzalama (ör. RefreshSignInAsync) eski auth_time'ı korur.
    /// </summary>
    public static void KimlikDogrulaniyor(HttpContext context) => context.Items[DogrulamaIsareti] = true;

    /// <summary>Identity oturum çerezi yazılırken sid ve auth_time yoksa ekler.</summary>
    public static Task OturumAcilirkenAsync(CookieSigningInContext context)
    {
        if (context.Principal?.Identity is not ClaimsIdentity identity)
        {
            return Task.CompletedTask;
        }

        // Aynı kullanıcı yeniden imzalanıyorsa (ör. RefreshSignInAsync) oturum kimliği korunur;
        // yeni girişte veya farklı kullanıcıda yeni sid üretilir.
        var mevcut = context.HttpContext.User;
        var ayniKullanici = mevcut.FindFirst(Claims.Subject)?.Value is { } sub
            && sub == identity.FindFirst(Claims.Subject)?.Value;
        if (!identity.HasClaim(c => c.Type == OidcKimlik.SidClaim))
        {
            var sid = ayniKullanici ? mevcut.FindFirst(OidcKimlik.SidClaim)?.Value : null;
            identity.AddClaim(new Claim(OidcKimlik.SidClaim, sid ?? Yeni()));
        }

        // auth_time: gerçek doğrulamada şimdi; aynı oturumun yeniden imzalanmasında eski değer (yoksa hiç eklenmez).
        if (!identity.HasClaim(c => c.Type == Claims.AuthenticationTime))
        {
            var yeniDogrulama = !ayniKullanici || context.HttpContext.Items.ContainsKey(DogrulamaIsareti);
            var zaman = yeniDogrulama
                ? context.HttpContext.RequestServices.GetRequiredService<TimeProvider>().GetUtcNow().ToUnixTimeSeconds()
                    .ToString(CultureInfo.InvariantCulture)
                : mevcut.FindFirst(Claims.AuthenticationTime)?.Value;
            if (zaman is not null)
            {
                identity.AddClaim(new Claim(Claims.AuthenticationTime, zaman));
            }
        }

        return Task.CompletedTask;
    }

    /// <summary>
    /// Güvenlik damgası doğrulaması principal'ı yeniden oluşturduğunda sid, kimlik doğrulama yöntemi (amr) ve zamanı
    /// (auth_time) korunur; Identity bu yenilemede bunları kendiliğinden taşımaz.
    /// </summary>
    public static Task PrincipalYenilenirkenAsync(SecurityStampRefreshingPrincipalContext context)
    {
        if (context.NewPrincipal?.Identity is not ClaimsIdentity identity || context.CurrentPrincipal is null)
        {
            return Task.CompletedTask;
        }

        foreach (var tur in new[] { OidcKimlik.SidClaim, Claims.AuthenticationMethodReference, Claims.AuthenticationTime })
        {
            if (context.CurrentPrincipal.FindFirst(tur)?.Value is { } deger && !identity.HasClaim(c => c.Type == tur))
            {
                identity.AddClaim(new Claim(tur, deger));
            }
        }

        return Task.CompletedTask;
    }
}
