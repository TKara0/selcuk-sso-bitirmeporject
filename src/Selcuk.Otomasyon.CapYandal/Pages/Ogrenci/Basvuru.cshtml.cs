using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Selcuk.Otomasyon.CapYandal.Sozlesme;
using Selcuk.Otomasyon.Ortak;

namespace Selcuk.Otomasyon.CapYandal.Pages.Ogrenci;

/// <summary>
/// ÇAP/yandal başvuru formu ve öğrencinin GNO'su ile başarı sırasına göre şart göstergesi (şartlar ayardan,
/// CapYandalSartlari). Gönderim temsilidir.
/// </summary>
public class BasvuruModel(ICapYandalVeriKaynagi veri, BolumSartlari<CapYandalSartlari> sartlar) : PageModel
{
    public AkademikBilgi? Bilgi { get; private set; }

    /// <summary>Melez modda fakülte API'sindeki GNO; başarı sırası API'de yoktur.</summary>
    public decimal? FakulteGno { get; private set; }

    public IReadOnlyList<CapProgrami> Programlar { get; private set; } = [];

    /// <summary>Tür bazlı genel gösterge (varsayılan değerler); programa özel değerler <see cref="Bolum"/> ile okunur.</summary>
    public CapYandalSartlari Sartlar => sartlar.Varsayilan;

    public BolumSartlari<CapYandalSartlari> Bolum => sartlar;

    public async Task OnGetAsync()
    {
        Bilgi = (await veri.AkademikBilgimAsync(HttpContext.RequestAborted)).FirstOrDefault();
        FakulteGno = await veri.FakulteGnomAsync(HttpContext.RequestAborted);
        var bolum = User.FindFirst("bolum")?.Value;
        Programlar = [.. (await veri.ProgramlarAsync(HttpContext.RequestAborted)).Where(p => p.Bolum != bolum)];
        await sartlar.YukleAsync([.. Programlar.Select(p => ((string?)p.Fakulte, (string?)p.Bolum))], HttpContext.RequestAborted);
    }

    public IActionResult OnPost() => this.TemsiliIslemSonucu();
}
