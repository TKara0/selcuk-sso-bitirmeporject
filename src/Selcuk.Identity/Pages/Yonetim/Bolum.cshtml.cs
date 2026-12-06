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
/// Bölüm yönetimi, Görevler sekmesi: başkanın bölümündeki akademisyen ve personele görev ve komisyon verme/kaldırma.
/// Yetki ve bölüm denetimi <see cref="BolumYonetimSayfasi"/> tabanındadır; istekten bölüm alınmaz.
/// </summary>
[EnableRateLimiting(HizSiniri.HassasForm)]
public class BolumModel(
    IAuthorizationService yetki,
    UserManager<ApplicationUser> userManager,
    BolumYonetimi yonetim) : BolumYonetimSayfasi(yetki, userManager, yonetim)
{
    public const string BolumYokMesaji = "Bölüm bilgin bulunamadı.";

    private const string Adres = "/Yonetim/Bolum";

    protected override string SayfaAdresi => Adres;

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

    public async Task<IActionResult> OnGetAsync(string? kisi, string? kaldir)
    {
        if (BolumYok)
        {
            return Page();
        }

        var iptal = HttpContext.RequestAborted;
        if (!string.IsNullOrEmpty(kisi))
        {
            var (secili, ret) = await Yonetim.KisiAsync(Baskan, kisi, null, iptal);
            if (ret is not null)
            {
                Hata = ret.Mesaj;
                return RedirectToPage();
            }

            Secili = secili;
            Kaldirilacak = secili!.Kendisi ? null : secili.Gorevler.FirstOrDefault(g => g.Rol == kaldir && g.Kaldirilabilir);
        }

        Liste = await Yonetim.ListeAsync(Baskan, iptal);
        Degisiklikler = await Yonetim.SonDegisikliklerAsync(Baskan, Liste.Kisiler, iptal);
        return Page();
    }

    public async Task<IActionResult> OnPostEkleAsync(string? kisi, string? rol) =>
        Sonuclandir(await Yonetim.EkleAsync(Baskan, kisi, rol, HttpContext.RequestAborted), kisi);

    public async Task<IActionResult> OnPostKaldirAsync(string? kisi, string? rol) =>
        Sonuclandir(await Yonetim.KaldirAsync(Baskan, kisi, rol, HttpContext.RequestAborted), kisi);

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
}
