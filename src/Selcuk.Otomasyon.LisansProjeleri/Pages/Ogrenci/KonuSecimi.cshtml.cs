using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Selcuk.Otomasyon.LisansProjeleri.Sozlesme;
using Selcuk.Otomasyon.LisansProjeleri.Veri;
using Selcuk.Otomasyon.Ortak;

namespace Selcuk.Otomasyon.LisansProjeleri.Pages.Ogrenci;

/// <summary>Açık konular ve öğrencinin tercih formu (tercih sayısı ayardan); gönderim temsilidir (yetki: ogrenci).</summary>
public class KonuSecimiModel(ILisansProjeleriVeriKaynagi veri, BolumSartlari<ProjeSartlari> sartlar) : PageModel
{
    public IReadOnlyList<ProjeKonusu> Konular { get; private set; } = [];

    /// <summary>Öğrencinin içinde bulunulan dönemdeki proje kaydı.</summary>
    public LisansProjesi? GuncelProje { get; private set; }

    public ProjeSartlari Sartlar => sartlar.Sayfa;

    public BolumSartlari<ProjeSartlari> Bolum => sartlar;

    public async Task OnGetAsync()
    {
        Konular = await veri.KonularAsync(HttpContext.RequestAborted);
        await sartlar.YukleAsync([.. Konular.Select(k => ((string?)k.Fakulte, (string?)k.Bolum))], HttpContext.RequestAborted);
        GuncelProje = (await veri.ProjelerimAsync(HttpContext.RequestAborted))
            .FirstOrDefault(p => p.Donem == OrnekLisansProjeleriVerisi.GuncelDonem);
    }

    public IActionResult OnPost() => this.TemsiliIslemSonucu();
}
