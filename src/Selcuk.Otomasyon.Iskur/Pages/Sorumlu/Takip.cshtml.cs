using Microsoft.AspNetCore.Mvc.RazorPages;
using Selcuk.Otomasyon.Iskur.Sozlesme;
using Selcuk.Otomasyon.Ortak;

namespace Selcuk.Otomasyon.Iskur.Pages.Sorumlu;

/// <summary>Öğrenci başına aylık devam özeti ve eşik uyarıları (eşikler ayardan; yetki: iskur_sorumlusu).</summary>
public class TakipModel(IIskurVeriKaynagi veri, BolumSartlari<IskurSartlari> sartlar) : PageModel
{
    public IReadOnlyList<AylikDevam> Kayitlar { get; private set; } = [];

    /// <summary>Sorumlunun bölümünün değerleri (sayfa başındaki not); her kayıt kendi bölümünün değeriyle değerlendirilir.</summary>
    public IskurSartlari Sartlar => sartlar.Sayfa;

    public BolumSartlari<IskurSartlari> Bolum => sartlar;

    public async Task OnGetAsync()
    {
        Kayitlar = await veri.DevamKayitlariAsync(HttpContext.RequestAborted);
        await sartlar.YukleAsync([.. Kayitlar.Select(d => ((string?)d.Fakulte, (string?)d.Bolum))], HttpContext.RequestAborted);
    }
}
