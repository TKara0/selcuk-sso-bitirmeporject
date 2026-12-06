using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Selcuk.Otomasyon.Danismanlik.Sozlesme;
using Selcuk.Otomasyon.Ortak;

namespace Selcuk.Otomasyon.Danismanlik.Pages.Baskan;

/// <summary>
/// Bölümün öğrenci-danışman eşleşmeleri ve danışman başına öğrenci göstergesi (en fazla öğrenci ayardan); Ata temsilidir
/// (yetki: bolum_baskani).
/// </summary>
public class DanismanAtamaModel(
    IDanismanlikVeriKaynagi veri, BolumSartlari<DanismanlikSartlari> sartlar, FakulteVeriBildirimi fakulte) : PageModel
{
    /// <summary>Yalnızca fakülte verisinde dolu: bölümün akademik personeli.</summary>
    public IReadOnlyList<DanismanAdayi>? Adaylar { get; private set; }

    public bool FakulteVerisi => fakulte.FakulteVerisi;

    public IReadOnlyList<DanismanlikOgrencisi> Ogrenciler { get; private set; } = [];

    /// <summary>Başkanın bölümünün değerleri (danışman ve öğrencileri başkanın bölümündedir).</summary>
    public DanismanlikSartlari Sartlar => sartlar.Sayfa;

    public BolumSartlari<DanismanlikSartlari> Bolum => sartlar;

    public async Task OnGetAsync()
    {
        Ogrenciler = await veri.BolumOgrencileriAsync(HttpContext.RequestAborted);
        Adaylar = await veri.DanismanAdaylariAsync(HttpContext.RequestAborted);
        await sartlar.YukleAsync([.. Ogrenciler.Select(o => ((string?)o.Fakulte, (string?)o.Bolum))], HttpContext.RequestAborted);
    }

    public IActionResult OnPost() => this.TemsiliIslemSonucu();
}
