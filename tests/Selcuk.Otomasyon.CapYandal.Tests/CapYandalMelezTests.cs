using System.Text.RegularExpressions;
using Selcuk.Otomasyon.Ortak;
using Selcuk.Otomasyon.TestOrtak;
using Selcuk.TestYardimcilari;

namespace Selcuk.Otomasyon.CapYandal.Tests;

/// <summary>"Melez" modda başvuranların ve öğrencinin GNO/sınıf bilgisi (sahte fakülte API'si).</summary>
public sealed class CapYandalMelezTests : IDisposable
{
    private readonly SahteFakulteApi _api = new() { EkOgrenciler = true };
    private readonly MelezFabrika<Program> _fabrika;

    public CapYandalMelezTests() => _fabrika = new MelezFabrika<Program>(_api);

    public void Dispose() => _fabrika.Dispose();

    private HttpClient Personel(string rol) =>
        _fabrika.Kurumsal("uelektrikci", "akademisyen," + rol, eposta: SahteFakulteApi.Elektrikci, bolum: OtomasyonFactory.ElektrikElektronik);

    private HttpClient Ogrenci(string no) => _fabrika.Kurumsal(no, "ogrenci", ogrenciNo: no);

    private static Task<string> Html(HttpClient client, string sayfa) => MelezFabrika<Program>.HtmlAsync(client, sayfa);

    private static string Satir(string html, string id) => Regex.Match(html, $"<tr data-cap=\"{id}\">[\\s\\S]*?</tr>").Value;

    private static string Sart(string html, string tur) =>
        Regex.Match(html, $"<div data-cap-sart=\"{tur}\">[\\s\\S]*?</div>").Value;

    [Fact]
    public async Task Ogrencinin_sart_gostergesi_APIdeki_GNO_ile_hesaplaniyor()
    {
        // Örnek veride 203011001'in GNO'su 3,25; sahte API 1,50 veriyor.
        var html = await Html(Ogrenci("203011001"), "/Ogrenci/Basvuru");

        Assert.Contains("data-ozet=\"gno\">1,50<", html);
        Assert.Contains("data-ozet=\"sira\">12 / 80<", html);
        Assert.Contains("Şartları karşılamıyorsun", Sart(html, "cap"));
        Assert.Contains("Genel not ortalaman: fakülte API'si", html);
        Assert.Equal(["ogrenci/203011001"], _api.Yollar);

        var yeni = await Html(Ogrenci(SahteFakulteApi.Ogrenci1), "/Ogrenci/Basvuru");
        Assert.Contains("data-ozet=\"sira\">bilgi yok<", yeni);
        Assert.Contains("Başarı sırası bilinmiyor", Sart(yeni, "cap"));
        Assert.Contains("Başvurabilirsin", Sart(yeni, "yandal"));
    }

    [Theory]
    [InlineData("cap_yandal_koordinatoru", "/Koordinator/GelenBasvurular")]
    [InlineData("bolum_baskani", "/Baskan/BasvuruOnayi")]
    public async Task Basvuranin_GNO_ve_sinifi_APIde_varsa_oradan_yoksa_ornek_veri(string rol, string sayfa)
    {
        var html = await Html(Personel(rol), sayfa);

        var bulunan = Satir(html, "C26-10"); // 203011002
        Assert.Contains("3,90", bulunan);
        Assert.Contains("fakülte API'si", bulunan);
        Assert.DoesNotContain("2,80", bulunan);
        Assert.Contains("GNO ve sınıf: fakülte API'si", html);
        // API'ye uymayan örnek numaralar hiç sorulmaz.
        Assert.DoesNotContain(_api.Yollar, y => y.Contains("ORN"));
        if (sayfa.Contains("Gelen"))
        {
            var ornek = Satir(html, "C26-13"); // ORN-0101
            Assert.Contains("3,15", ornek);
            Assert.Contains("örnek veri", ornek);
        }
    }

    [Fact]
    public async Task Ogrenci_takibinde_genel_GNO_ve_sinif_APIden()
    {
        var html = await Html(Personel("cap_yandal_koordinatoru"), "/Koordinator/OgrenciTakibi");

        var satir = Satir(html, "C25-04"); // 203011001
        Assert.Contains("1,50", satir);
        Assert.Contains("fakülte API'si", satir);
        Assert.Contains("Genel GNO", html);
    }

    [Fact]
    public async Task API_kapaliyken_not_ve_200_yerel_hesapta_istek_yok()
    {
        _api.Kes("baglanti");
        var html = await Html(Personel("cap_yandal_koordinatoru"), "/Koordinator/GelenBasvurular");
        Assert.Contains(FakulteVeriBildirimi.UlasilamiyorMetni, html);
        Assert.Contains("2,80", Satir(html, "C26-10"));
        var ogrenci = await Html(Ogrenci("203011001"), "/Ogrenci/Basvuru");
        Assert.Contains(FakulteVeriBildirimi.UlasilamiyorMetni, ogrenci);
        Assert.Contains("data-ozet=\"gno\">3,25<", ogrenci);

        var once = _api.Istekler.Count;
        var yerel = _fabrika.Istemci("koordinator.test", roller: ["akademisyen", "cap_yandal_koordinatoru"]);
        var eski = await Html(yerel, "/Koordinator/GelenBasvurular");
        Assert.DoesNotContain("data-kaynak=\"fakulte\"", eski);
        Assert.DoesNotContain(">Kaynak<", eski);
        await Html(_fabrika.Istemci("203011001", roller: "ogrenci"), "/Ogrenci/Basvuru");
        Assert.Equal(once, _api.Istekler.Count);
    }
}
