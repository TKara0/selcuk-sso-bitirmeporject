using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace Selcuk.Identity.Pages.Uyum;

/// <summary>
/// TekSifre sözleşmesindeki girişin ikinci adımı adresi (<c>/giris/dogrulama</c>): kendi ekranı yoktur, mevcut ikinci
/// adım ekranına (<c>/Account/IkiAdim</c>, TOTP veya kurtarma kodu) yönlendirir. Şifre adımını geçen kullanıcı Identity'nin
/// kısa ömürlü çerezi ile tanınır; o ekran oturumu açar ve <c>returnUrl</c>'e döner.
/// </summary>
public class GirisDogrulamaModel : PageModel
{
    [BindProperty(SupportsGet = true)]
    public string? ReturnUrl { get; set; }

    public IActionResult OnGet() => RedirectToPage("/Account/IkiAdim", new { returnUrl = ReturnUrl });
}
