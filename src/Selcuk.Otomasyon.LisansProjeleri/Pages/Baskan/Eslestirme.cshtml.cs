using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Selcuk.Otomasyon.LisansProjeleri.Sozlesme;
using Selcuk.Otomasyon.Ortak;

namespace Selcuk.Otomasyon.LisansProjeleri.Pages.Baskan;

/// <summary>
/// Bölümün içinde bulunulan dönemdeki öğrenci-hoca eşleştirmesi ve hoca başına kontenjan göstergesi (en fazla proje
/// ayardan); Eşleştir temsilidir (yetki: bolum_baskani).
/// </summary>
public class EslestirmeModel(ILisansProjeleriVeriKaynagi veri, BolumSartlari<ProjeSartlari> sartlar) : PageModel
{
    public IReadOnlyList<LisansProjesi> Projeler { get; private set; } = [];

    public IReadOnlyList<ProjeKonusu> Konular { get; private set; } = [];

    /// <summary>Başkanın bölümünün değerleri (sayfa başındaki not ve fakülte listesi); proje hocaları kendi bölümlerinin değeriyle değerlendirilir.</summary>
    public ProjeSartlari Sartlar => sartlar.Sayfa;

    public BolumSartlari<ProjeSartlari> Bolum => sartlar;

    /// <summary>Melez modda hoca ve öğrenci listesi (fakülte API'si); null ise örnek veri.</summary>
    public FakulteEslestirme? Fakulte { get; private set; }

    public async Task OnGetAsync()
    {
        Fakulte = await veri.FakulteEslestirmeAsync(HttpContext.RequestAborted);
        Projeler = await veri.ProjelerAsync(HttpContext.RequestAborted);
        Konular = await veri.KonularAsync(HttpContext.RequestAborted);
        await sartlar.YukleAsync([.. Projeler.Select(p => ((string?)p.Fakulte, (string?)p.Bolum))], HttpContext.RequestAborted);
    }

    public IActionResult OnPost() => this.TemsiliIslemSonucu();
}
