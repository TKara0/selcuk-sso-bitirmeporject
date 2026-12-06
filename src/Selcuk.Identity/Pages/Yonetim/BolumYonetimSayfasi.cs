using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Selcuk.Identity.Data;
using Selcuk.Identity.Yonetim;

namespace Selcuk.Identity.Pages.Yonetim;

/// <summary>
/// Bölüm yönetimi sayfalarının ortak tabanı (Görevler, Şart değerleri). "BolumBaskani" politikası her istekte (GET ve
/// POST) çalışır: başkan değilse 403, kimlik doğrulama eskiyse yeniden giriş, bölümü boşsa işlem yapılamayan bilgi
/// ekranı. Bölüm hiçbir zaman istekten alınmaz; başkanın kendi kullanıcı kaydından gelir.
/// </summary>
[Authorize]
public abstract class BolumYonetimSayfasi(
    IAuthorizationService yetki,
    UserManager<ApplicationUser> userManager,
    BolumYonetimi yonetim) : PageModel
{
    [TempData]
    public string? Mesaj { get; set; }

    [TempData]
    public string? Hata { get; set; }

    public bool Yetkisiz { get; private set; }

    public bool BolumYok { get; private set; }

    public ApplicationUser Baskan { get; private set; } = null!;

    protected BolumYonetimi Yonetim => yonetim;

    /// <summary>Politika yeniden girişe yönlendirirse POST'tan sonra dönülecek sayfa.</summary>
    protected abstract string SayfaAdresi { get; }

    public override async Task OnPageHandlerExecutionAsync(PageHandlerExecutingContext context, PageHandlerExecutionDelegate next)
    {
        Baskan = await userManager.GetUserAsync(User)
            ?? throw new InvalidOperationException("Oturumdaki kullanıcı bulunamadı.");

        var sonuc = await yetki.AuthorizeAsync(User, BolumBaskaniPolitikasi.Ad);
        if (!sonuc.Succeeded)
        {
            var eksik = sonuc.Failure!.FailedRequirements.ToList();
            if (eksik.OfType<BaskanlikSarti>().Any())
            {
                yonetim.ErisimReddiniKaydet(Baskan, "baskan-degil");
                Yetkisiz = true;
                context.Result = Reddedildi();
                return;
            }

            if (eksik.OfType<TazeKimlikSarti>().Any())
            {
                // Girişten sonra aynı ekrana dönülür; gönderilmiş form tekrarlanmaz.
                var donus = HttpMethods.IsGet(Request.Method)
                    ? Request.PathBase + Request.Path + Request.QueryString
                    : Request.PathBase + SayfaAdresi;
                context.Result = Challenge(new AuthenticationProperties { RedirectUri = donus }, IdentityConstants.ApplicationScheme);
                return;
            }

            BolumYok = true;
            if (!HttpMethods.IsGet(Request.Method))
            {
                yonetim.ErisimReddiniKaydet(Baskan, "bolum-yok");
                context.Result = Reddedildi();
                return;
            }
        }

        await next();
    }

    protected PageResult Reddedildi()
    {
        Response.StatusCode = StatusCodes.Status403Forbidden;
        return Page();
    }
}
