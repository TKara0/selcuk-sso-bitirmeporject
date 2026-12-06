using Microsoft.AspNetCore.Mvc.RazorPages;
using Selcuk.Otomasyon.CapYandal.Sozlesme;
using Selcuk.Otomasyon.Ortak;

namespace Selcuk.Otomasyon.CapYandal.Pages.Koordinator;

/// <summary>Bölümün programlarındaki öğrenciler; GNO'su devam şartının altına düşenler uyarılı (yetki: cap_yandal_koordinatoru).</summary>
public class OgrenciTakibiModel(ICapYandalVeriKaynagi veri, BolumSartlari<CapYandalSartlari> sartlar) : PageModel
{
    public IReadOnlyList<ProgramIlerlemesi> Ogrenciler { get; private set; } = [];

    public CapYandalSartlari Sartlar => sartlar.Sayfa;

    public BolumSartlari<CapYandalSartlari> Bolum => sartlar;

    /// <summary>Melez modda öğrencilerin fakülte bilgileri; null ise yalnızca örnek veri.</summary>
    public IReadOnlyDictionary<string, FakulteOgrenciBilgisi>? Fakulte { get; private set; }

    public async Task OnGetAsync()
    {
        Ogrenciler = await veri.ProgramdakiOgrencilerAsync(HttpContext.RequestAborted);
        await sartlar.YukleAsync([.. Ogrenciler.Select(i => ((string?)i.Basvuru.Fakulte, (string?)i.Basvuru.Bolum))], HttpContext.RequestAborted);
        Fakulte = await veri.BasvuranBilgileriAsync(
            [.. Ogrenciler.Select(i => i.Basvuru.OgrenciNo)], HttpContext.RequestAborted);
    }
}
