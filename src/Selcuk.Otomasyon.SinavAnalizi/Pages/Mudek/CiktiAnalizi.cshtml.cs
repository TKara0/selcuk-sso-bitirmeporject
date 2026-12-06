using Microsoft.AspNetCore.Mvc.RazorPages;
using Selcuk.Otomasyon.Ortak;
using Selcuk.Otomasyon.SinavAnalizi.Sozlesme;

namespace Selcuk.Otomasyon.SinavAnalizi.Pages.Mudek;

/// <summary>Program çıktısına bağlı derslerin ortalama başarısı (bölüm; yetki: mudek_komisyonu).</summary>
public class CiktiAnaliziModel(ISinavAnaliziVeriKaynagi veri, BolumSartlari<SinavSartlari> sartlar) : PageModel
{
    public sealed record CiktiOzeti(string Kod, int DersSayisi, decimal Ortalama, decimal GecmeOrani);

    public IReadOnlyList<CiktiOzeti> Ozetler { get; private set; } = [];

    /// <summary>Kullanıcının bölümünün değerleri (sayfa başındaki not); her ders kendi bölümünün değeriyle değerlendirilir.</summary>
    public SinavSartlari Sartlar => sartlar.Sayfa;

    public BolumSartlari<SinavSartlari> Bolum => sartlar;

    public async Task OnGetAsync()
    {
        var dersler = await veri.BolumDersleriAsync(HttpContext.RequestAborted);
        await sartlar.YukleAsync([.. dersler.Select(d => ((string?)d.Fakulte, (string?)d.Bolum))], HttpContext.RequestAborted);
        Ozetler = [.. dersler.SelectMany(d => d.ProgramCiktilari.Select(pc => (Pc: pc, Ders: d)))
            .GroupBy(x => x.Pc)
            .OrderBy(g => int.Parse(g.Key.AsSpan(3)))
            .Select(g => new CiktiOzeti(g.Key, g.Count(),
                g.Average(x => SinavAnaliziOtomasyonu.Ortalama(x.Ders)),
                g.Average(x => sartlar.Icin(x.Ders.Fakulte, x.Ders.Bolum).GecmeOrani(x.Ders))))];
    }
}
