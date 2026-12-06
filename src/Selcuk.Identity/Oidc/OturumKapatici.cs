using System.Security.Claims;
using Microsoft.AspNetCore.Identity;
using Selcuk.Identity.Data;
using Selcuk.Identity.Denetim;
using static OpenIddict.Abstractions.OpenIddictConstants;

namespace Selcuk.Identity.Oidc;

/// <summary>
/// Kimlik sunucusu oturumunu kapatır: denetim kaydı, çerezin silinmesi, bu oturumdan alınmış token'ların iptali ve
/// oturumdaki her istemciye Back-Channel Logout. Çıkış sayfası (<c>/connect/logout</c>) ve TekSifre uyum modunun
/// <c>/cikis</c> ucu aynı işi yapar; yönlendirme çağıranındır.
/// </summary>
public sealed class OturumKapatici(
    SignInManager<ApplicationUser> signInManager,
    BackChannelLogoutGonderici backChannelLogout,
    TokenIptali tokenIptali,
    DenetimKaydedici denetim)
{
    public async Task KapatAsync(ClaimsPrincipal oturum)
    {
        var sid = oturum.FindFirst(OidcKimlik.SidClaim)?.Value;
        var kullaniciId = oturum.FindFirst(Claims.Subject)?.Value;
        if (kullaniciId is not null)
        {
            denetim.Ekle(DenetimOlayi.Cikis, DenetimSonucu.Basarili, kullaniciId);
        }

        await signInManager.SignOutAsync();

        // Bu oturumdan alınmış tüm token'lar (refresh token'lar dahil) iptal edilir.
        if (sid is not null && kullaniciId is not null)
        {
            await tokenIptali.OturumuIptalEtAsync(kullaniciId, sid, CancellationToken.None);
        }

        // Tek çıkış: bu oturumda giriş yapılmış tüm istemcilere Back-Channel Logout bildirimi.
        // Tarayıcı bağlantıyı kapatsa da bildirimler tamamlansın (süre sınırı HttpClient'ta).
        if (sid is not null)
        {
            await backChannelLogout.OturumuKapatAsync(sid, CancellationToken.None);
        }
    }
}
