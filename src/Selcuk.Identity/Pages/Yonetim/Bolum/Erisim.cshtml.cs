using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Selcuk.Identity.Data;
using Selcuk.Identity.Hesap;
using Selcuk.Identity.Yonetim;

namespace Selcuk.Identity.Pages.Yonetim.Bolum;

/// <summary>
/// Bölüm yönetimi, Uygulama erişimi sekmesi: başkan kendi bölümündeki kullanıcılar için hangi rolün hangi bölüm
/// otomasyonuna girebileceğini kapatır veya yeniden açar. Yetki ve bölüm denetimi tabandadır (aynı "BolumBaskani"
/// politikası); fakülte ve bölüm istekten alınmaz, form yalnızca uygulama kimliği ve rol taşır, ikisi de sunucuda
/// doğrulanır (<see cref="BolumErisimYonetimi"/>). "Kapat" önce sayfa içi bir onay adımı gösterir (GET, hiçbir şey
/// değiştirmez); kapatma yalnızca onay formunun POST'uyla olur. "Aç" onaysızdır.
/// </summary>
[EnableRateLimiting(HizSiniri.HassasForm)]
public class ErisimModel(
    IAuthorizationService yetki,
    UserManager<ApplicationUser> userManager,
    BolumYonetimi yonetim,
    BolumErisimYonetimi erisimYonetimi) : BolumYonetimSayfasi(yetki, userManager, yonetim)
{
    private const string Adres = "/Yonetim/Bolum/Erisim";

    protected override string SayfaAdresi => Adres;

    public IReadOnlyList<ErisimKarti> Kartlar { get; private set; } = [];

    /// <summary>Onay adımı açık olan kart ve satır (yalnızca ekranda gerçekten bulunan, kapatılabilir bir satır).</summary>
    public ErisimKarti? OnayKarti { get; private set; }

    public ErisimRolSatiri? OnaySatiri { get; private set; }

    public async Task<IActionResult> OnGetAsync(string? onayUygulama, string? onayRol)
    {
        if (!BolumYok)
        {
            Kartlar = await erisimYonetimi.KartlarAsync(Baskan, HttpContext.RequestAborted);
            // İstekteki değerler yalnızca ekrandaki satırlarla eşleştirilir; metin sayfaya olduğu gibi yazılmaz.
            OnayKarti = Kartlar.FirstOrDefault(k => k.UygulamaKimligi == onayUygulama);
            OnaySatiri = OnayKarti?.Roller.FirstOrDefault(r => r.Rol == onayRol && !r.Kilitli && !r.Kapali);
            if (OnaySatiri is null)
            {
                OnayKarti = null;
            }
        }

        return Page();
    }

    public async Task<IActionResult> OnPostKapatAsync(string? uygulama, string? rol) =>
        Sonuclandir(await erisimYonetimi.KapatAsync(Baskan, uygulama, rol, HttpContext.RequestAborted), uygulama);

    public async Task<IActionResult> OnPostAcAsync(string? uygulama, string? rol) =>
        Sonuclandir(await erisimYonetimi.AcAsync(Baskan, uygulama, rol, HttpContext.RequestAborted), uygulama);

    private RedirectToPageResult Sonuclandir(IslemSonucu sonuc, string? uygulama)
    {
        if (sonuc.Basarili)
        {
            Mesaj = sonuc.Mesaj;
        }
        else
        {
            Hata = sonuc.Mesaj;
        }

        // Sayfa içinde ilgili karta dönülür; adres parçası yalnızca bilinen bir otomasyon kimliğidir.
        return RedirectToPage(null, null, null,
            BolumErisimi.OtomasyonKimlikleri.FirstOrDefault(k => k == uygulama));
    }
}
