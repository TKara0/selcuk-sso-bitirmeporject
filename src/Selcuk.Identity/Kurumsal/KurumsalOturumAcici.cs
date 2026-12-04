using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Options;
using Selcuk.Identity.Data;
using Selcuk.Identity.Oidc;

namespace Selcuk.Identity.Kurumsal;

/// <summary>
/// Şifresi dışarıda doğrulanmış kullanıcıya, yerel şifre girişinin kullandığı Identity yoluyla oturum açar:
/// iki aşamalı doğrulama açıksa (ve cihaz hatırlanmıyorsa) ikinci adım istenir, değilse oturum "amr=pwd" ile açılır.
/// </summary>
public sealed class KurumsalOturumAcici(
    UserManager<ApplicationUser> userManager,
    IHttpContextAccessor contextAccessor,
    IUserClaimsPrincipalFactory<ApplicationUser> claimsFactory,
    IOptions<IdentityOptions> options,
    ILogger<SignInManager<ApplicationUser>> logger,
    IAuthenticationSchemeProvider schemes,
    IUserConfirmation<ApplicationUser> confirmation)
    : SignInManager<ApplicationUser>(userManager, contextAccessor, claimsFactory, options, logger, schemes, confirmation)
{
    public Task<SignInResult> DogrulanmisGirisAsync(ApplicationUser user)
    {
        OturumKimligi.KimlikDogrulaniyor(Context);
        return SignInOrTwoFactorAsync(user, isPersistent: false);
    }
}
