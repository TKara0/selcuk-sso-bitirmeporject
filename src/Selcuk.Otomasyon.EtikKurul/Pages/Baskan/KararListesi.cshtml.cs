using Microsoft.AspNetCore.Mvc.RazorPages;
using Selcuk.Otomasyon.EtikKurul.Sozlesme;
using Selcuk.Otomasyon.Ortak;

namespace Selcuk.Otomasyon.EtikKurul.Pages.Baskan;

/// <summary>Bölümün etik kurul kararları, karar süresi ve süre hedefiyle (hedef ayardan; yetki: bolum_baskani).</summary>
public class KararListesiModel(IEtikKurulVeriKaynagi veri, BolumSartlari<EtikKurulSartlari> sartlar) : PageModel
{
    public IReadOnlyList<EtikBasvurusu> Kararlar { get; private set; } = [];

    /// <summary>Başkanın bölümünün değerleri (sayfa başındaki not); her karar kendi bölümünün hedefiyle değerlendirilir.</summary>
    public EtikKurulSartlari Sartlar => sartlar.Sayfa;

    public BolumSartlari<EtikKurulSartlari> Bolum => sartlar;

    public async Task OnGetAsync()
    {
        Kararlar = await veri.KararlarAsync(HttpContext.RequestAborted);
        await sartlar.YukleAsync([.. Kararlar.Select(b => ((string?)b.Fakulte, (string?)b.Bolum))], HttpContext.RequestAborted);
    }
}
