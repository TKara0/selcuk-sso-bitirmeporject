using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Selcuk.Otomasyon.Mezuniyet.Sozlesme;
using Selcuk.Otomasyon.Ortak;

namespace Selcuk.Otomasyon.Mezuniyet.Pages.Komisyon;

/// <summary>
/// Bölümün komisyon kontrolündeki ve eksik bildirilmiş adayları, şartlara göre kontrol sonuçlarıyla. Onayla ve Eksik
/// bildir temsilidir (yetki: mezuniyet_komisyonu).
/// </summary>
public class AdaylarModel(IMezuniyetVeriKaynagi veri, BolumSartlari<MezuniyetSartlari> sartlar) : PageModel
{
    public IReadOnlyList<MezuniyetAdayi> Adaylar { get; private set; } = [];

    /// <summary>Kullanıcının kendi bölümünün şart değerleri (sayfa başındaki not).</summary>
    public MezuniyetSartlari Sartlar => sartlar.Sayfa;

    /// <summary>Her adayın kendi bölümünün şart değeri (<see cref="BolumSartlari{T}.Icin"/>).</summary>
    public BolumSartlari<MezuniyetSartlari> Bolum => sartlar;

    /// <summary>Melez modda fakülte API'sinden seçilen adaylar; null ise örnek veri gösterilir.</summary>
    public IReadOnlyList<FakulteAdayi>? FakulteAdaylari { get; private set; }

    public async Task OnGetAsync()
    {
        FakulteAdaylari = await veri.FakulteAdaylariAsync(fakulteGeneli: false, HttpContext.RequestAborted);
        if (FakulteAdaylari is null)
        {
            Adaylar = [.. (await veri.AdaylarAsync(null, HttpContext.RequestAborted))
                .Where(a => a.Durum is MezuniyetDurumu.KomisyonKontrolunde or MezuniyetDurumu.EksikBildirildi)];
        }

        var fakulte = KullaniciKapsami.Oku(User).Fakulte;
        await sartlar.YukleAsync(
            (FakulteAdaylari ?? []).Select(a => (fakulte, (string?)a.Bolum))
                .Concat(Adaylar.Select(a => ((string?)a.Fakulte, (string?)a.Bolum))), HttpContext.RequestAborted);
    }

    public IActionResult OnPostOnayla() => this.TemsiliIslemSonucu();

    public IActionResult OnPostEksikBildir() => this.TemsiliIslemSonucu();
}
