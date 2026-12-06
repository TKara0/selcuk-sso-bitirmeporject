using Microsoft.AspNetCore;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using OpenIddict.Server.AspNetCore;
using Selcuk.Identity.Data;
using Selcuk.Identity.Denetim;
using Selcuk.Identity.Oidc;
using Selcuk.Identity.TekSifre;
using Microsoft.IdentityModel.JsonWebTokens;
using OpenIddict.Abstractions;
using static OpenIddict.Abstractions.OpenIddictConstants;

namespace Selcuk.Identity.Pages.Connect;

/// <summary>
/// OIDC end-session uç noktası ve çıkış sayfası. TekSifre uyum modunda, TekSifre istemcisinin geçerli bir
/// id_token_hint'li isteği (OIDC RP-Initiated Logout 1.0, 2) onay sorulmadan çıkış yapar ve kayıtlı
/// post_logout_redirect_uri'ye döner; diğer her istek onay sayfasını gösterir.
/// </summary>
public class LogoutModel(
    OturumKapatici oturumKapatici,
    TekSifreYapilandirmasi tekSifre,
    IOpenIddictApplicationManager applicationManager) : PageModel
{
    public async Task<IActionResult> OnGetAsync()
    {
        if (tekSifre.Etkin && await TekSifreHintliMiAsync())
        {
            return await CikisAsync();
        }

        return Page();
    }

    public Task<IActionResult> OnPostAsync() => CikisAsync();

    /// <summary>
    /// OpenIddict id_token_hint'i (imza, yayıncı) çoktan doğruladı. Hint'in hedef istemcisi TekSifre istemcisiyse ve
    /// açık bir oturum varsa o oturumun kullanıcısıyla aynı kullanıcıya aitse onay sorulmaz.
    /// </summary>
    private async Task<bool> TekSifreHintliMiAsync()
    {
        var hint = HttpContext.GetOpenIddictServerRequest()?.IdTokenHint;
        if (string.IsNullOrEmpty(hint))
        {
            return false;
        }

        var handler = new JsonWebTokenHandler();
        if (!handler.CanReadToken(hint))
        {
            return false;
        }

        var jwt = handler.ReadJsonWebToken(hint);
        var istemciKimligi = jwt.Audiences.FirstOrDefault();
        if (istemciKimligi is null || await applicationManager.FindByClientIdAsync(istemciKimligi) is not { } uygulama
            || !TekSifreBaslangici.TekSifreIstemcisi(await applicationManager.GetPropertiesAsync(uygulama)))
        {
            return false;
        }

        var oturumKullanicisi = User.FindFirst(Claims.Subject)?.Value;
        return oturumKullanicisi is null || oturumKullanicisi == jwt.Subject;
    }

    private async Task<IActionResult> CikisAsync()
    {
        await oturumKapatici.KapatAsync(User);

        // Geçerli bir post_logout_redirect_uri varsa OpenIddict istemciye yönlendirir, yoksa ana sayfaya.
        return SignOut(new AuthenticationProperties { RedirectUri = "/" },
            OpenIddictServerAspNetCoreDefaults.AuthenticationScheme);
    }
}
