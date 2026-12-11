using Selcuk.Otomasyon.Ortak;
using Selcuk.TestYardimcilari;

namespace Selcuk.Otomasyon.BolumKurul.Tests;

/// <summary>"Melez" modda kurul üyeleri ve yeter sayı (sahte fakülte API'si) ve Melez "Temsili ekran" bandı.</summary>
public sealed class BolumKurulMelezTests : IDisposable
{
    private const string MelezBandi =
        "Temsili ekran: kişi bilgileri fakülte test API'sinden, diğer veriler örnektir; yapılan işlemler kaydedilmez.";
    private const string MockBandi = "Temsili ekran: gösterilen veriler örnektir, yapılan işlemler kaydedilmez.";

    private readonly SahteFakulteApi _api = new() { EkOgrenciler = true };
    private readonly MelezFabrika<Program> _fabrika;

    public BolumKurulMelezTests() => _fabrika = new MelezFabrika<Program>(_api);

    public void Dispose() => _fabrika.Dispose();

    private HttpClient Kurul() =>
        _fabrika.Kurumsal("ekaraca", "akademisyen,bolum_baskani,bolum_kurulu_uyesi", eposta: SahteFakulteApi.Karaca);

    private static Task<string> Html(HttpClient client, string sayfa) => MelezFabrika<Program>.HtmlAsync(client, sayfa);

    [Fact]
    public async Task Uye_sayisi_ve_yeter_sayi_bolumun_danismanlarindan()
    {
        var client = Kurul();

        var oylama = await Html(client, "/Uye/Oylama");
        // Bölüm danışman listesinde iki öğretim elemanı; örnek kayıtta 11 üye vardı.
        Assert.Contains("data-ozet=\"katilim-T26-03\">7 / 2<", oylama);
        Assert.Contains("data-ozet=\"gereken-T26-03\">2<", oylama);
        Assert.Contains("Kurul üyeleri ve üye sayısı: fakülte API'si", oylama);

        var gundem = await Html(client, "/Uye/Gundem");
        Assert.Contains("Kurul üye sayısı: <strong>2</strong>", gundem);
        Assert.Matches("yeter sayı için gereken:\\s*<strong>2</strong>", gundem);

        Assert.Equal(["ayarlar", "birim/033001/danismanlar"], _api.Yollar); // önbellek
    }

    [Fact]
    public async Task Toplanti_ekraninda_kurul_uyeleri_unvan_ad_soyad_ile_listeleniyor()
    {
        var html = await Html(Kurul(), "/Baskan/Toplantilar");

        Assert.Contains("Kurul üyeleri (2)", html);
        Assert.Contains("<li>Doç. Dr. Ecrin Karaca</li>", html);
        Assert.Contains("<li>Arş. Gör. Uydurma Araştırmacı</li>", html);
        Assert.DoesNotContain("Uydurma Elektrikçi", html);
        Assert.Contains("API öğrencisi olmayan öğretim elemanını vermez", html);
    }

    [Fact]
    public async Task API_kapaliyken_not_ve_200_yerel_hesapta_eski_davranis()
    {
        _api.Kes("500");
        var html = await Html(Kurul(), "/Uye/Oylama");
        Assert.Contains(FakulteVeriBildirimi.UlasilamiyorMetni, html);
        Assert.Contains("data-ozet=\"katilim-T26-03\">7 / 11<", html);

        var once = _api.Istekler.Count;
        var yerel = _fabrika.Istemci("baskan.test", roller: ["akademisyen", "bolum_baskani", "bolum_kurulu_uyesi"]);
        var eski = await Html(yerel, "/Uye/Oylama");
        Assert.Contains("data-ozet=\"katilim-T26-03\">7 / 11<", eski);
        Assert.DoesNotContain("data-kaynak=\"fakulte\"", eski);
        Assert.DoesNotContain("Kurul üye sayısı", await Html(yerel, "/Uye/Gundem"));
        Assert.DoesNotContain("Kurul üyeleri (", await Html(yerel, "/Baskan/Toplantilar"));
        Assert.Equal(once, _api.Istekler.Count);
    }

    [Theory]
    [InlineData("Melez", MelezBandi, MockBandi)]
    [InlineData("Mock", MockBandi, MelezBandi)]
    public async Task Temsili_ekran_bandi_moda_gore(string mod, string beklenen, string olmayan)
    {
        using var fabrika = new MelezFabrika<Program>(_api, mod);

        var html = await Html(fabrika.Istemci("baskan.test", roller: ["akademisyen", "bolum_baskani"]), "/Baskan/Toplantilar");

        Assert.Contains(beklenen, html);
        Assert.DoesNotContain(olmayan, html);
    }
}
