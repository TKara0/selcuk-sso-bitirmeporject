using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Selcuk.Identity.Data;

namespace Selcuk.Identity.Pages.Uyum;

/// <summary>
/// TekSifre sözleşmesindeki oturum sayfası (<c>/hesabim</c>): kimlik sunucusu oturumu açıkken 200 döner ve
/// <c>/cikis</c>'a POST eden bir çıkış formu içerir; oturum yoksa girişe yönlendirir (200 değil). Uyum modu
/// kapalıyken 404'tür.
/// </summary>
[Authorize]
public class HesabimModel(UserManager<ApplicationUser> userManager) : PageModel
{
    public string Ad { get; private set; } = string.Empty;

    public async Task OnGetAsync()
    {
        var kullanici = await userManager.GetUserAsync(User)
            ?? throw new InvalidOperationException("Oturumdaki kullanıcı bulunamadı.");
        Ad = string.IsNullOrWhiteSpace(kullanici.AdSoyad) ? kullanici.UserName ?? string.Empty : kullanici.AdSoyad;
    }
}
