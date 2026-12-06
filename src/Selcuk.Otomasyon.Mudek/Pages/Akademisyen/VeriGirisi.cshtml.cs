using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Selcuk.Otomasyon.Mudek.Sozlesme;
using Selcuk.Otomasyon.Ortak;

namespace Selcuk.Otomasyon.Mudek.Pages.Akademisyen;

/// <summary>
/// Akademisyenin yalnızca hocası olduğu derslerin ders çıktıları için ölçülen oran formu; kaydet temsilidir (yetki:
/// akademisyen).
/// </summary>
public class VeriGirisiModel(IMudekVeriKaynagi veri, BolumSartlari<MudekSartlari> sartlar) : PageModel
{
    public IReadOnlyList<DersCiktisi> DersCiktilari { get; private set; } = [];

    /// <summary>Kullanıcının bölümünün değerleri (sayfa başındaki not); her kayıt kendi bölümünün değeriyle değerlendirilir.</summary>
    public MudekSartlari Sartlar => sartlar.Sayfa;

    public BolumSartlari<MudekSartlari> Bolum => sartlar;

    public async Task OnGetAsync()
    {
        DersCiktilari = await veri.DersCiktilarimAsync(HttpContext.RequestAborted);
        await sartlar.YukleAsync([.. DersCiktilari.Select(d => ((string?)d.Fakulte, (string?)d.Bolum))], HttpContext.RequestAborted);
    }

    public IActionResult OnPost() => this.TemsiliIslemSonucu();
}
