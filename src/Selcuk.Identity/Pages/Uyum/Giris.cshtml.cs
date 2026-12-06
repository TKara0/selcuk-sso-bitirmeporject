using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Selcuk.Identity.Data;
using Selcuk.Identity.Denetim;
using Selcuk.Identity.Hesap;
using Selcuk.Identity.Kurumsal;
using Selcuk.Identity.Pages.Account;

namespace Selcuk.Identity.Pages.Uyum;

/// <summary>
/// TekSifre uyum modunun giriş sayfası (<c>/giris</c>). Mevcut giriş sayfasıyla (<see cref="LoginModel"/>) aynı
/// tasarım ve aynı iş akışı: kurumsal hesapla giriş, hesap kilidi, istek sınırı (<c>[EnableRateLimiting]</c> kalıtılır;
/// bu sayfanın sayacı ayrıdır), sahte şifre doğrulaması ve denetim kaydı. Tek fark TekSifre sözleşmesindeki form:
/// <c>id="girisFormu"</c>, alanlar <c>UserName</c> ve <c>Password</c>. İki aşamalı doğrulama gerekirse
/// <c>/giris/dogrulama</c>'ya yönlendirir (o da mevcut ikinci adım ekranına gider). Uyum modu kapalıyken bu sayfa 404'tür.
/// </summary>
public class GirisModel(
    SignInManager<ApplicationUser> signInManager,
    UserManager<ApplicationUser> userManager,
    SahteSifreDogrulayici sahteSifre,
    IkiAdimIslemleri ikiAdim,
    DenetimKaydedici denetim,
    KurumsalGiris kurumsalGiris)
    : LoginModel(signInManager, userManager, sahteSifre, ikiAdim, denetim, kurumsalGiris)
{
    [BindProperty]
    [Display(Name = "Kullanıcı adı veya üniversite e-postası")]
    public string UserName { get; set; } = string.Empty;

    [BindProperty]
    [DataType(DataType.Password)]
    [Display(Name = "Şifre")]
    public string Password { get; set; } = string.Empty;

    public override async Task<IActionResult> OnPostAsync()
    {
        // Mevcut giriş modelinin Input alanları bu formda yok; doğrulama bu sayfanın alanlarıyla yapılır.
        ModelState.Clear();
        if (string.IsNullOrWhiteSpace(UserName))
        {
            ModelState.AddModelError(nameof(UserName), "Kullanıcı adını veya öğrenci numaranı yaz.");
        }

        if (string.IsNullOrEmpty(Password))
        {
            ModelState.AddModelError(nameof(Password), "Şifreni yaz.");
        }

        if (!ModelState.IsValid)
        {
            return Page();
        }

        Input.KullaniciAdi = UserName;
        Input.Sifre = Password;
        var sonuc = await base.OnPostAsync();

        // Girişin ikinci adımı TekSifre sözleşmesindeki adreste (/giris/dogrulama) başlar.
        if (sonuc is RedirectToPageResult { PageName: "/Account/IkiAdim" } ikinciAdim)
        {
            return RedirectToPage("/Uyum/GirisDogrulama", ikinciAdim.RouteValues);
        }

        return sonuc;
    }
}
