using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Selcuk.Identity.Data;
using Selcuk.Identity.Hesap;
using Selcuk.Identity.Yonetim;
using Selcuk.Sartlar;

namespace Selcuk.Identity.Pages.Yonetim.Bolum;

/// <summary>
/// Bölüm yönetimi, Şart değerleri sekmesi: başkan otomasyonların şart değerlerini (GNO alt sınırı, AKTS, kontenjan gibi)
/// yalnızca kendi bölümü için değiştirir veya varsayılana döndürür. Yetki ve bölüm denetimi tabandadır (aynı
/// "BolumBaskani" politikası); bölüm istekten alınmaz, form yalnızca uygulama, anahtar ve değer taşır. Sunucu tür,
/// sınır ve adımı <see cref="SartKatalogu"/> ile doğrular; tarayıcı doğrulaması yalnızca yardımcıdır.
/// </summary>
[EnableRateLimiting(HizSiniri.HassasForm)]
public class SartlarModel(
    IAuthorizationService yetki,
    UserManager<ApplicationUser> userManager,
    BolumYonetimi yonetim,
    BolumSartYonetimi sartYonetimi) : BolumYonetimSayfasi(yetki, userManager, yonetim)
{
    private const string Adres = "/Yonetim/Bolum/Sartlar";

    protected override string SayfaAdresi => Adres;

    public IReadOnlyList<SartKarti> Kartlar { get; private set; } = [];

    public async Task<IActionResult> OnGetAsync()
    {
        if (!BolumYok)
        {
            Kartlar = await sartYonetimi.KartlarAsync(Baskan, HttpContext.RequestAborted);
        }

        return Page();
    }

    public async Task<IActionResult> OnPostKaydetAsync(string? uygulama, string? anahtar, string? deger) =>
        Sonuclandir(await sartYonetimi.KaydetAsync(Baskan, uygulama, anahtar, deger, HttpContext.RequestAborted), uygulama);

    public async Task<IActionResult> OnPostVarsayilanAsync(string? uygulama, string? anahtar) =>
        Sonuclandir(await sartYonetimi.VarsayilanaDonAsync(Baskan, uygulama, anahtar, HttpContext.RequestAborted), uygulama);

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

        // Sayfa içinde ilgili karta dönülür; adres parçası yalnızca katalogdaki uygulama kimliğidir.
        return RedirectToPage(null, null, null, SartKatalogu.Bul(uygulama)?.UygulamaKimligi);
    }
}
