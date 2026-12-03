using Microsoft.AspNetCore.Mvc.RazorPages;
using Selcuk.Otomasyon.Mezuniyet.Sozlesme;

namespace Selcuk.Otomasyon.Mezuniyet.Pages.Fakulte;

/// <summary>Fakültenin bölümlerinden gelen mezuniyet listeleri ve diploma hazırlık durumu (yetki: fakulte_sekreteri).</summary>
public class GelenListelerModel(IMezuniyetVeriKaynagi veri) : PageModel
{
    public IReadOnlyList<MezuniyetAdayi> Adaylar { get; private set; } = [];

    /// <summary>Melez modda fakültenin bütün bölümlerinin mezun olabilir adayları; null ise örnek veri.</summary>
    public IReadOnlyList<FakulteAdayi>? FakulteAdaylari { get; private set; }

    public async Task OnGetAsync()
    {
        FakulteAdaylari = (await veri.FakulteAdaylariAsync(fakulteGeneli: true, HttpContext.RequestAborted))
            ?.Where(a => a.MezunOlabilir).ToList();
        if (FakulteAdaylari is null)
        {
            Adaylar = await veri.FakulteListeleriAsync(HttpContext.RequestAborted);
        }
    }
}
