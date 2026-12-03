using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.Extensions.Options;
using Selcuk.Otomasyon.Mezuniyet.Sozlesme;
using Selcuk.Otomasyon.Ortak;

namespace Selcuk.Otomasyon.Mezuniyet.Pages.Ogrenci;

/// <summary>Öğrencinin mezuniyet durumu, ayardaki şartlara göre eksikleriyle (yetki: ogrenci).</summary>
public class DurumumModel(
    IMezuniyetVeriKaynagi veri, IOptions<MezuniyetSartlari> sartlar, FakulteVeriBildirimi bildirim) : PageModel
{
    /// <summary>GNO ve mezuniyet uygunluğu fakülte API'sinden (yalnızca kurumsal öğrenci, Melez mod).</summary>
    public FakulteMezuniyetBilgisi? Fakulte { get; private set; }

    public bool FakulteVerisi => bildirim.FakulteVerisi;

    public MezuniyetAdayi? Aday { get; private set; }

    public MezuniyetSartlari Sartlar => sartlar.Value;

    public async Task OnGetAsync()
    {
        Fakulte = await veri.FakulteBilgisiAsync(HttpContext.RequestAborted);
        var aday = (await veri.DurumumAsync(HttpContext.RequestAborted)).FirstOrDefault();
        // Eksik hesabı da API'deki GNO ile yapılır; AKTS ve ders ayrıntısı API'de yoktur, örnek veriden kalır.
        Aday = aday is not null && Fakulte is not null ? aday with { Gno = Fakulte.Gno } : aday;
    }
}
