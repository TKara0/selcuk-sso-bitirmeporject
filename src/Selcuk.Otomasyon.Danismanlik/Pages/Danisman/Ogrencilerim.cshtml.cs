using Microsoft.AspNetCore.Mvc.RazorPages;
using Selcuk.Otomasyon.Danismanlik.Sozlesme;
using Selcuk.Otomasyon.Ortak;

namespace Selcuk.Otomasyon.Danismanlik.Pages.Danisman;

/// <summary>Danışmanın öğrencileri ve görüşme uyarısı (hedef ayardan; yetki: danisman).</summary>
public class OgrencilerimModel(
    IDanismanlikVeriKaynagi veri, BolumSartlari<DanismanlikSartlari> sartlar, TimeProvider zaman, FakulteVeriBildirimi fakulte) : PageModel
{
    public bool FakulteVerisi => fakulte.FakulteVerisi;

    public IReadOnlyList<DanismanlikOgrencisi> Ogrenciler { get; private set; } = [];

    /// <summary>Danışmanın kendi bölümünün değerleri (sayfa başındaki not); her öğrenci kendi bölümünün değeriyle değerlendirilir.</summary>
    public DanismanlikSartlari Sartlar => sartlar.Sayfa;

    public BolumSartlari<DanismanlikSartlari> Bolum => sartlar;

    /// <summary>Öğrencilerden veya danışmanın bölümünden en az biri bu anahtarlardan birinde bölüm değeri kullanıyor mu.</summary>
    public bool BolumDegeriVar(params string[] anahtarlar) =>
        sartlar.SayfaOzel(anahtarlar) || Ogrenciler.Any(o => sartlar.Ozel(o.Fakulte, o.Bolum, anahtarlar));

    public DateOnly Bugun => DanismanlikOtomasyonu.Bugun(zaman);

    public async Task OnGetAsync()
    {
        Ogrenciler = await veri.OgrencilerimAsync(HttpContext.RequestAborted);
        await sartlar.YukleAsync([.. Ogrenciler.Select(o => ((string?)o.Fakulte, (string?)o.Bolum))], HttpContext.RequestAborted);
    }
}
