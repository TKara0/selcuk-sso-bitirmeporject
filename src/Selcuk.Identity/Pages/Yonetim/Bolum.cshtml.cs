using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.AspNetCore.RateLimiting;
using Selcuk.Identity.Data;
using Selcuk.Identity.Hesap;
using Selcuk.Identity.Yonetim;

namespace Selcuk.Identity.Pages.Yonetim;

/// <summary>
/// Bölüm yönetimi: başkanın bölümündeki akademisyen ve personele görev ve komisyon verme/kaldırma. "BolumBaskani"
/// politikası her istekte (GET ve POST) çalışır: başkan değilse 403, kimlik doğrulama eskiyse yeniden giriş, bölümü
/// boşsa işlem yapılamayan bilgi ekranı. İstekten bölüm alınmaz.
/// </summary>
[Authorize]
[EnableRateLimiting(HizSiniri.HassasForm)]
public class BolumModel(
    IAuthorizationService yetki,
    UserManager<ApplicationUser> userManager,
    BolumYonetimi yonetim) : PageModel
{
    public const string BolumYokMesaji = "Bölüm bilgin bulunamadı.";

    private const string SayfaAdresi = "/Yonetim/Bolum";

    [TempData]
    public string? Mesaj { get; set; }

    [TempData]
    public string? Hata { get; set; }

    public bool Yetkisiz { get; private set; }

    public bool BolumYok { get; private set; }

    public ApplicationUser Baskan { get; private set; } = null!;

    public BolumListesi Liste { get; private set; } = new([], false);

    public BolumKisisi? Secili { get; private set; }

    /// <summary>Onay adımında gösterilen, kaldırılacak görev.</summary>
    public Gorev? Kaldirilacak { get; private set; }

    public IReadOnlyList<GorevDegisikligi> Degisiklikler { get; private set; } = [];

    /// <summary>Seçili kişiye kurallara göre verilebilecek, henüz olmayan görevler.</summary>
    public IEnumerable<RolTanimi> Eklenebilir => Secili is null
        ? []
        : Roller.BolumBaskaniAtayabilir
            .Where(rol => !Secili.TumRoller.Contains(rol)
                && RolDogrulayici.Hatalar([.. Secili.TumRoller, rol], Baskan.Fakulte, Baskan.Bolum).Count == 0)
            .Select(rol => Roller.Bul(rol)!);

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

    public async Task<IActionResult> OnGetAsync(string? kisi, string? kaldir)
    {
        if (BolumYok)
        {
            return Page();
        }

        var iptal = HttpContext.RequestAborted;
        if (!string.IsNullOrEmpty(kisi))
        {
            var (secili, ret) = await yonetim.KisiAsync(Baskan, kisi, null, iptal);
            if (ret is not null)
            {
                Hata = ret.Mesaj;
                return RedirectToPage();
            }

            Secili = secili;
            Kaldirilacak = secili!.Kendisi ? null : secili.Gorevler.FirstOrDefault(g => g.Rol == kaldir && g.Kaldirilabilir);
        }

        Liste = await yonetim.ListeAsync(Baskan, iptal);
        Degisiklikler = await yonetim.SonDegisikliklerAsync(Baskan, Liste.Kisiler, iptal);
        return Page();
    }

    public async Task<IActionResult> OnPostEkleAsync(string? kisi, string? rol) =>
        Sonuclandir(await yonetim.EkleAsync(Baskan, kisi, rol, HttpContext.RequestAborted), kisi);

    public async Task<IActionResult> OnPostKaldirAsync(string? kisi, string? rol) =>
        Sonuclandir(await yonetim.KaldirAsync(Baskan, kisi, rol, HttpContext.RequestAborted), kisi);

    private RedirectToPageResult Sonuclandir(IslemSonucu sonuc, string? kisi)
    {
        if (sonuc.Basarili)
        {
            Mesaj = sonuc.Mesaj;
            return RedirectToPage(new { kisi });
        }

        Hata = sonuc.Mesaj;
        return RedirectToPage();
    }

    private PageResult Reddedildi()
    {
        Response.StatusCode = StatusCodes.Status403Forbidden;
        return Page();
    }
}
