using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Selcuk.Otomasyon.CapYandal.Pages.Koordinator;
using Selcuk.Otomasyon.CapYandal.Sozlesme;
using Selcuk.Otomasyon.Ortak;

namespace Selcuk.Otomasyon.CapYandal.Pages.Baskan;

/// <summary>Bölüm başkanı onayındaki başvurular, koordinatör sıralamasıyla; Onayla temsilidir (yetki: bolum_baskani).</summary>
public class BasvuruOnayiModel(ICapYandalVeriKaynagi veri) : PageModel
{
    public IReadOnlyList<CapBasvurusu> Basvurular { get; private set; } = [];

    /// <summary>Melez modda başvuranların fakülte bilgileri; null ise yalnızca örnek veri.</summary>
    public IReadOnlyDictionary<string, FakulteOgrenciBilgisi>? Fakulte { get; private set; }

    public async Task OnGetAsync()
    {
        var basvurular = await veri.BasvurularAsync(CapDurumu.BaskanOnayinda, HttpContext.RequestAborted);
        Fakulte = await veri.BasvuranBilgileriAsync([.. basvurular.Select(b => b.OgrenciNo)], HttpContext.RequestAborted);
        Basvurular = [.. basvurular.Select(b => GelenBasvurularModel.FakulteGnosuyla(b, Fakulte))
            .GroupBy(b => b.ProgramKodu).OrderBy(g => g.Key).SelectMany(GelenBasvurularModel.SiraliBasvurular)];
    }

    public IActionResult OnPost() => this.TemsiliIslemSonucu();
}
