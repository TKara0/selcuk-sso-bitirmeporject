using System.Security.Claims;
using System.Text.Json;
using Microsoft.AspNetCore.Identity;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;
using OpenIddict.Abstractions;
using Selcuk.Identity.Data;
using Selcuk.Identity.TekSifre;
using static OpenIddict.Abstractions.OpenIddictConstants;

namespace Selcuk.Identity.Oidc;

/// <summary>
/// Authorize ve token uç noktalarının ortak kullandığı claim üretimi ve claim hedefleri.
/// </summary>
public static class OidcKimlik
{
    /// <summary>Kuruma özel claim'ler; profile kapsamıyla birlikte verilir.</summary>
    public const string FakulteClaim = "fakulte";
    public const string BolumClaim = "bolum";

    /// <summary>
    /// Kurumsal hesabın kimliği (kullanıcı claim'i; yerel hesaplarda yoktur): personelde küçük harfli e-posta
    /// (personel_eposta, fakülte API 2.1.0), öğrencide öğrenci numarası. "sicil" eski kurumsal hesaplarda kalmış olabilir
    /// (silinmez, artık yazılmaz). Profil bilgisidir: yalnızca profile kapsamıyla id_token ve userinfo'ya girer, access
    /// token'a girmez.
    /// </summary>
    public const string SicilClaim = "sicil";
    public const string OgrenciNoClaim = "ogrenci_no";
    public const string PersonelEpostaClaim = "personel_eposta";

    /// <summary>Kullanıcı claim'i olarak saklanan kurumsal kimlik türleri.</summary>
    public static readonly string[] KurumsalKimlikClaimleri = [SicilClaim, OgrenciNoClaim, PersonelEpostaClaim];

    /// <summary>Kimlik sunucusu oturum kimliği (OIDC Back-Channel Logout 1.0, "sid").</summary>
    public const string SidClaim = "sid";

    /// <summary>Kimlik doğrulama yöntemi değerleri (RFC 8176): şifre ve çok faktörlü doğrulama.</summary>
    public const string AmrSifre = "pwd";
    public const string AmrCokFaktorlu = "mfa";

    public static ClaimsIdentity YeniKimlik() =>
        new(TokenValidationParameters.DefaultAuthenticationType, Claims.Name, Claims.Role);

    /// <summary>
    /// Oturum çerezindeki Identity "amr" claim'inden id_token'a yazılacak değerler: yalnızca şifreyle ["pwd"], şifre ve
    /// ikinci adımla (TOTP veya kurtarma kodu) ["pwd", "mfa"]. Identity ikinci adımdan sonra çereze yalnızca "mfa"
    /// yazar; ilk faktör her zaman şifredir. "Bu cihazı hatırla" ile ikinci adım atlandıysa Identity "pwd" yazar.
    /// </summary>
    public static string[] AmrDegerleri(ClaimsPrincipal oturum) =>
        oturum.HasClaim(Claims.AuthenticationMethodReference, AmrCokFaktorlu) ? [AmrSifre, AmrCokFaktorlu] : [AmrSifre];

    /// <summary>
    /// amr tek değerli olsa da JSON dizisi olarak yazılır (OIDC Core 1.0 bölüm 2). Ayrı claim'ler tek değerde metne
    /// dönüşeceği için değer türü JSON_ARRAY olan tek bir claim eklenir; JWT'ye dizi olarak yazılır.
    /// </summary>
    public static void AmrAyarla(ClaimsIdentity identity, IEnumerable<string> degerler)
    {
        var dizi = degerler.Distinct(StringComparer.Ordinal).ToArray();
        identity.RemoveClaims(Claims.AuthenticationMethodReference);
        identity.AddClaim(new Claim(Claims.AuthenticationMethodReference, JsonSerializer.Serialize(dizi),
            JsonClaimValueTypes.JsonArray));
    }

    /// <summary>Yetkilendirme kodundan okunan amr değerleri (JSON dizisi veya ayrı claim'ler hâlinde gelebilir).</summary>
    public static IEnumerable<string> AmrOku(ClaimsIdentity identity) =>
        identity.FindAll(Claims.AuthenticationMethodReference).SelectMany(claim =>
            claim.ValueType == JsonClaimValueTypes.JsonArray
                ? JsonSerializer.Deserialize<string[]>(claim.Value) ?? []
                : [claim.Value]);

    /// <summary>Kullanıcının güncel bilgilerini kimliğe yazar (mevcut değerlerin üzerine yazar).</summary>
    public static async Task KullaniciClaimleriniEkleAsync(
        ClaimsIdentity identity, ApplicationUser user, UserManager<ApplicationUser> userManager)
    {
        var kullaniciClaimleri = await userManager.GetClaimsAsync(user);
        foreach (var tur in KurumsalKimlikClaimleri)
        {
            // Değer yoksa SetClaim önceki token'dan kalan claim'i de siler.
            identity.SetClaim(tur, kullaniciClaimleri.FirstOrDefault(c => c.Type == tur)?.Value);
        }

        identity.SetClaim(Claims.Subject, await userManager.GetUserIdAsync(user))
                .SetClaim(Claims.Name, user.AdSoyad)
                .SetClaim(Claims.PreferredUsername, await userManager.GetUserNameAsync(user))
                .SetClaim(FakulteClaim, user.Fakulte)
                .SetClaim(BolumClaim, user.Bolum)
                .SetClaim(Claims.Email, await userManager.GetEmailAsync(user))
                .SetClaims(Claims.Role, [.. await userManager.GetRolesAsync(user)]);
    }

    /// <summary>
    /// Bir claim'in hangi tokena gireceğini belirler. Profil, e-posta ve rol bilgileri yalnızca kullanıcının onay
    /// verdiği kapsam varsa tokenlara yazılır. Veri minimizasyonu (KVKK): access token'da yalnızca kaynak sunucusunun
    /// yetkilendirme için ihtiyaç duyduğu bilgiler kalır (sub, role, sid; OpenIddict'in iss, aud, exp, iat, jti,
    /// client_id, scope'u). Ad, kullanıcı adı, e-posta, fakülte ve bölüm yalnızca id_token'da ve userinfo'dadır.
    /// </summary>
    public static IEnumerable<string> Hedefler(Claim claim)
    {
        switch (claim.Type)
        {
            case Claims.Subject:
                yield return Destinations.AccessToken;
                yield return Destinations.IdentityToken;
                yield break;

            // TekSifre istemcilerine özgü claim'ler (TekSifreRolleri): diğer istemcilerin kimliğine hiç eklenmez.
            case TekSifreRolleri.GivenName or TekSifreRolleri.FamilyName:
                if (claim.Subject!.HasScope(Scopes.Profile))
                {
                    yield return Destinations.IdentityToken;
                }
                yield break;

            case TekSifreRolleri.EmailVerified:
                if (claim.Subject!.HasScope(Scopes.Email))
                {
                    yield return Destinations.IdentityToken;
                }
                yield break;

            case TekSifreRolleri.UserType or TekSifreRolleri.Title or TekSifreRolleri.StudentNo
                or TekSifreRolleri.PersonnelNo or TekSifreRolleri.Department:
                if (claim.Subject!.HasScope(TekSifreRolleri.KurumKapsami))
                {
                    yield return Destinations.IdentityToken;
                }
                yield break;

            case Claims.Name or Claims.PreferredUsername or FakulteClaim or BolumClaim or SicilClaim or OgrenciNoClaim
                or PersonelEpostaClaim:
                if (claim.Subject!.HasScope(Scopes.Profile))
                {
                    yield return Destinations.IdentityToken;
                }
                yield break;

            case Claims.Email:
                if (claim.Subject!.HasScope(Scopes.Email))
                {
                    yield return Destinations.IdentityToken;
                }
                yield break;

            case Claims.Role:
                if (claim.Subject!.HasScope(Scopes.Roles))
                {
                    yield return Destinations.AccessToken;
                    yield return Destinations.IdentityToken;
                }
                yield break;

            // sid: id_token'da istemci Back-Channel Logout bildirimini oturumuyla eşler; access token'da kaynak
            // sunucusu token'ın hangi oturumdan geldiğini bilir.
            case SidClaim:
                yield return Destinations.AccessToken;
                yield return Destinations.IdentityToken;
                yield break;

            // amr (kimlik doğrulama yöntemleri) bir id_token claim'idir.
            case Claims.AuthenticationMethodReference:
                yield return Destinations.IdentityToken;
                yield break;

            // Identity'nin güvenlik damgası hiçbir tokena yazılmaz.
            case "AspNet.Identity.SecurityStamp":
                yield break;

            default:
                yield return Destinations.AccessToken;
                yield break;
        }
    }
}
