using Microsoft.AspNetCore.Mvc.RazorPages;
using Selcuk.Otomasyon.Ortak;
using Selcuk.Otomasyon.SinavAnalizi.Sozlesme;

namespace Selcuk.Otomasyon.SinavAnalizi.Pages.Akademisyen;

/// <summary>Akademisyenin yalnızca hocası olduğu derslerin toplu sonuçları (şartlar ayardan; yetki: akademisyen).</summary>
public class DerslerimModel(ISinavAnaliziVeriKaynagi veri, BolumSartlari<SinavSartlari> sartlar) : PageModel
{
    public IReadOnlyList<DersSonucu> Dersler { get; private set; } = [];

    /// <summary>Kullanıcının bölümünün değerleri (sayfa başındaki not); her ders kendi bölümünün değeriyle değerlendirilir.</summary>
    public SinavSartlari Sartlar => sartlar.Sayfa;

    public BolumSartlari<SinavSartlari> Bolum => sartlar;

    public async Task OnGetAsync()
    {
        Dersler = [.. (await veri.DerslerimAsync(HttpContext.RequestAborted))
            .OrderBy(d => d.DersKodu, StringComparer.Ordinal).ThenByDescending(d => d.Donem, StringComparer.Ordinal)];
        await sartlar.YukleAsync([.. Dersler.Select(d => ((string?)d.Fakulte, (string?)d.Bolum))], HttpContext.RequestAborted);
    }
}
