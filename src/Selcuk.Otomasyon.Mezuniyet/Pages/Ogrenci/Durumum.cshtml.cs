using Microsoft.AspNetCore.Mvc.RazorPages;
using Selcuk.Otomasyon.Mezuniyet.Sozlesme;
using Selcuk.Otomasyon.Ortak;

namespace Selcuk.Otomasyon.Mezuniyet.Pages.Ogrenci;

/// <summary>Öğrencinin mezuniyet durumu, ayardaki şartlara göre eksikleriyle (yetki: ogrenci).</summary>
public class DurumumModel(
    IMezuniyetVeriKaynagi veri, BolumSartlari<MezuniyetSartlari> sartlar, FakulteVeriBildirimi bildirim) : PageModel
{
    /// <summary>GNO, AKTS ve hesaplanan uygunluk fakülte API'sinden (yalnızca kurumsal öğrenci, Melez mod).</summary>
    public FakulteMezuniyetBilgisi? Fakulte { get; private set; }

    public bool FakulteVerisi => bildirim.FakulteVerisi;

    public MezuniyetAdayi? Aday { get; private set; }

    /// <summary>Öğrencinin kendi bölümünün şart değerleri (kaydın bölümü; kayıt yoksa kullanıcının bölümü).</summary>
    public MezuniyetSartlari Sartlar => sartlar.Icin(Aday?.Fakulte ?? KullaniciKapsami.Oku(User).Fakulte, Aday?.Bolum ?? KullaniciKapsami.Oku(User).Bolum);

    public bool BolumDegeri(params string[] anahtarlar) =>
        sartlar.Ozel(Aday?.Fakulte ?? KullaniciKapsami.Oku(User).Fakulte, Aday?.Bolum ?? KullaniciKapsami.Oku(User).Bolum, anahtarlar);

    public async Task OnGetAsync()
    {
        Fakulte = await veri.FakulteBilgisiAsync(HttpContext.RequestAborted);
        var aday = (await veri.DurumumAsync(HttpContext.RequestAborted)).FirstOrDefault();
        // Eksik hesabı da API'deki GNO ve AKTS ile yapılır; ders ayrıntısı API'de yoktur, örnek veriden kalır.
        Aday = aday is not null && Fakulte is not null
            ? aday with { Gno = Fakulte.Gno, ToplamAkts = (int)Math.Floor(Fakulte.Akts) }
            : aday;
        var kapsam = KullaniciKapsami.Oku(User);
        await sartlar.YukleAsync([(Aday?.Fakulte ?? kapsam.Fakulte, Aday?.Bolum ?? kapsam.Bolum)], HttpContext.RequestAborted);
    }
}
