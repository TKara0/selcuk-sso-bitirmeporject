using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Selcuk.Identity.Oidc;

namespace Selcuk.Identity.Pages.Uyum;

/// <summary>
/// TekSifre sözleşmesindeki çıkış (<c>POST /cikis</c>): kimlik sunucusu oturumunu kapatır, oturumdaki tüm istemcilere
/// Back-Channel Logout gönderir ve giriş sayfasına yönlendirir (3xx). Antiforgery doğrulaması Razor Pages'in
/// varsayılanıdır. Yalnızca POST; GET isteği oturumu kapatmaz, hesap sayfasına yönlendirir. Uyum modu kapalıyken 404'tür.
/// </summary>
public class CikisModel(OturumKapatici oturumKapatici) : PageModel
{
    public IActionResult OnGet() => RedirectToPage("/Uyum/Hesabim");

    public async Task<IActionResult> OnPostAsync()
    {
        await oturumKapatici.KapatAsync(User);
        return RedirectToPage("/Uyum/Giris");
    }
}
