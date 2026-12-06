using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Selcuk.Otomasyon.Mudek.Sozlesme;
using Selcuk.Otomasyon.Ortak;

namespace Selcuk.Otomasyon.Mudek.Pages.Rapor;

/// <summary>Bölümün dönem raporu özeti; Yazdır temsilidir (yetki: mudek_komisyonu, bolum_baskani).</summary>
public class DonemModel(IMudekVeriKaynagi veri, BolumSartlari<MudekSartlari> sartlar) : PageModel
{
    public IReadOnlyList<ProgramCiktisi> ProgramCiktilari { get; private set; } = [];

    public IReadOnlyList<DersCiktisi> DersCiktilari { get; private set; } = [];

    /// <summary>Kullanıcının bölümünün değerleri (sayfa başındaki not); her kayıt kendi bölümünün değeriyle değerlendirilir.</summary>
    public MudekSartlari Sartlar => sartlar.Sayfa;

    public BolumSartlari<MudekSartlari> Bolum => sartlar;

    public async Task OnGetAsync()
    {
        ProgramCiktilari = await veri.ProgramCiktilariAsync(HttpContext.RequestAborted);
        DersCiktilari = await veri.DersCiktilariAsync(HttpContext.RequestAborted);
        await sartlar.YukleAsync([.. DersCiktilari.Select(d => ((string?)d.Fakulte, (string?)d.Bolum)),
            .. ProgramCiktilari.Select(p => ((string?)p.Fakulte, (string?)p.Bolum))], HttpContext.RequestAborted);
    }

    public IActionResult OnPost() => this.TemsiliIslemSonucu();
}
