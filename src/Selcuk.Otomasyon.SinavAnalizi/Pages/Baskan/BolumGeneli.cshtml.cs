using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Selcuk.Otomasyon.Ortak;
using Selcuk.Otomasyon.SinavAnalizi.Sozlesme;

namespace Selcuk.Otomasyon.SinavAnalizi.Pages.Baskan;

/// <summary>Bölümdeki derslerin karşılaştırması ve hedef altında kalanlar; Yazdır temsilidir (yetki: bolum_baskani).</summary>
public class BolumGeneliModel(ISinavAnaliziVeriKaynagi veri, BolumSartlari<SinavSartlari> sartlar) : PageModel
{
    public IReadOnlyList<DersSonucu> Dersler { get; private set; } = [];

    /// <summary>Kullanıcının bölümünün değerleri (sayfa başındaki not); her ders kendi bölümünün değeriyle değerlendirilir.</summary>
    public SinavSartlari Sartlar => sartlar.Sayfa;

    public BolumSartlari<SinavSartlari> Bolum => sartlar;

    public async Task OnGetAsync()
    {
        Dersler = [.. (await veri.BolumDersleriAsync(HttpContext.RequestAborted))
            .OrderBy(d => d.DersKodu, StringComparer.Ordinal).ThenByDescending(d => d.Donem, StringComparer.Ordinal)];
        await sartlar.YukleAsync([.. Dersler.Select(d => ((string?)d.Fakulte, (string?)d.Bolum))], HttpContext.RequestAborted);
    }

    public IActionResult OnPost() => this.TemsiliIslemSonucu();
}
