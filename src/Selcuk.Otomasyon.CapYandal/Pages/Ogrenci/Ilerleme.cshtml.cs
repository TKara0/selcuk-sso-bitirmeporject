using Microsoft.AspNetCore.Mvc.RazorPages;
using Selcuk.Otomasyon.CapYandal.Sozlesme;
using Selcuk.Otomasyon.Ortak;

namespace Selcuk.Otomasyon.CapYandal.Pages.Ogrenci;

/// <summary>Öğrencinin kesin kaydı yapılmış programlarındaki ilerlemesi (yetki: ogrenci).</summary>
public class IlerlemeModel(ICapYandalVeriKaynagi veri, BolumSartlari<CapYandalSartlari> sartlar) : PageModel
{
    public IReadOnlyList<ProgramIlerlemesi> Ilerlemeler { get; private set; } = [];

    public BolumSartlari<CapYandalSartlari> Bolum => sartlar;

    public async Task OnGetAsync()
    {
        Ilerlemeler = await veri.IlerlememAsync(HttpContext.RequestAborted);
        await sartlar.YukleAsync([.. Ilerlemeler.Select(i => ((string?)i.Basvuru.Fakulte, (string?)i.Basvuru.Bolum))], HttpContext.RequestAborted);
    }
}
