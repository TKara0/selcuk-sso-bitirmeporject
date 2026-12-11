using System.Text.RegularExpressions;
using Selcuk.Otomasyon.Ortak;
using Selcuk.Otomasyon.TestOrtak;
using Selcuk.TestYardimcilari;

namespace Selcuk.Otomasyon.LisansProjeleri.Tests;

/// <summary>"Melez" modda eşleştirme: hocalar ve 4. sınıf öğrencileri sahte fakülte API'sinden.</summary>
public sealed class LisansProjeleriMelezTests : IDisposable
{
    private const string Sayfa = "/Baskan/Eslestirme";
    private readonly SahteFakulteApi _api = new() { EkOgrenciler = true };
    private readonly MelezFabrika<Program> _fabrika;

    public LisansProjeleriMelezTests() => _fabrika = new MelezFabrika<Program>(_api);

    public void Dispose() => _fabrika.Dispose();

    private HttpClient Baskan(string bolum = OtomasyonFactory.Bilgisayar) =>
        _fabrika.Kurumsal("ekaraca", "akademisyen,bolum_baskani", eposta: SahteFakulteApi.Karaca, bolum: bolum);

    private static Task<string> Html(HttpClient client, string sayfa) => MelezFabrika<Program>.HtmlAsync(client, sayfa);

    private static IReadOnlyList<string> Hocalar(string html) =>
        [.. Regex.Matches(html, "<th scope=\"row\">([^<]+)</th>\\s*<td class=\"sayi\">\\d+ / 3</td>").Select(m => m.Groups[1].Value)];

    private static string Satir(string html, string id) => Regex.Match(html, $"<tr data-proje=\"{id}\">[\\s\\S]*?</tr>").Value;

    [Fact]
    public async Task Hocalar_bolumun_danismanlari_ogrenciler_dorduncu_sinif()
    {
        var html = await Html(Baskan(), Sayfa);

        Assert.Equal(["Arş. Gör. Uydurma Araştırmacı", "Doç. Dr. Ecrin Karaca"], Hocalar(html));
        Assert.Equal(["ayarlar", "birim/033001/danismanlar", $"danisman/{SahteFakulteApi.Karaca}",
            $"danisman/{SahteFakulteApi.Arastirmaci}"], _api.Yollar);
        // 3. ve 1. sınıf öğrenciler listede yok.
        Assert.Equal(["240000001", "240000011", "240000012", "203011001"], OtomasyonFactory.Kayitlar(html, "proje"));
        Assert.Contains("eşleşmedi", Satir(html, "240000001"));
        Assert.Contains("Test Akademisyen", Satir(html, "203011001")); // eşleşme örnek veriden
        Assert.Contains("fakülte API'si", html);

        var eem = await Html(Baskan(OtomasyonFactory.ElektrikElektronik), Sayfa);
        Assert.Equal(["Prof. Dr. Uydurma Elektrikçi"], Hocalar(eem));
        Assert.DoesNotContain("240000001", eem);
    }

    [Fact]
    public async Task API_kapaliyken_not_ve_200_yerel_hesapta_istek_yok()
    {
        _api.Kes("zaman-asimi");
        var html = await Html(Baskan(), Sayfa);
        Assert.Contains(FakulteVeriBildirimi.UlasilamiyorMetni, html);
        Assert.Contains("P26-02", OtomasyonFactory.Kayitlar(html, "proje"));

        var once = _api.Istekler.Count;
        var yerel = await Html(_fabrika.Istemci("baskan.test", roller: ["akademisyen", "bolum_baskani"]), Sayfa);
        Assert.Contains("P26-02", OtomasyonFactory.Kayitlar(yerel, "proje"));
        Assert.DoesNotContain("data-kaynak=\"fakulte\"", yerel);
        Assert.Equal(once, _api.Istekler.Count);
    }
}
