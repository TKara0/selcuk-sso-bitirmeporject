using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Selcuk.Otomasyon.CapYandal.Sozlesme;
using Selcuk.Otomasyon.Ortak;
using Selcuk.Otomasyon.TestOrtak;

namespace Selcuk.Otomasyon.CapYandal.Tests;

/// <summary>
/// Bölüm başkanının değiştirdiği şart değerleri (R20): aynı ekrandaki iki bölümün kaydı her biri kendi bölümünün
/// değeriyle değerlendirilir; kimlik sunucusuna ulaşılamazsa varsayılan değerler ve not; Mock modunda ve secret'sız
/// ağa çıkılmaz. Kimlik sunucusu ve veri API'si sahtedir.
/// </summary>
public sealed class CapYandalBolumSartTests
{
    private const string Fakulte = OtomasyonFactory.Teknoloji;
    private const string Bilgisayar = OtomasyonFactory.Bilgisayar;
    private const string Elektrik = OtomasyonFactory.ElektrikElektronik;

    private static readonly CapProgrami[] Programlar =
    [
        new("CAP-BM", "Bilgisayar Mühendisliği ÇAP", ProgramTuru.Cap, Fakulte, Bilgisayar),
        new("CAP-EEM", "Elektrik-Elektronik Mühendisliği ÇAP", ProgramTuru.Cap, Fakulte, Elektrik),
    ];

    private static CapBasvurusu Basvuru(string id, string no, string program, string bolum) =>
        new(id, no, "Test " + no, "Makine Mühendisliği", program, program, ProgramTuru.Cap, Fakulte, bolum,
            "2026-2027 Güz", 3.40m, 5, 80, new DateOnly(2026, 8, 24), CapDurumu.KoordinatorDegerlendirmesinde);

    private static ProgramIlerlemesi Ilerleme(string id, string no, string program, string bolum, decimal gno) =>
        new(Basvuru(id, no, program, bolum) with { Durum = CapDurumu.KesinKayitYapildi }, [], [], [new DonemGnosu("2026 Güz", gno)]);

    /// <summary>Veri API'si yerine: iki bölümün programları, başvuruları ve programdaki öğrencileri.</summary>
    private sealed class SahteVeriApi : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            object govde = request.RequestUri!.AbsolutePath switch
            {
                "/api/cap-yandal/programlar" => Programlar,
                "/api/cap-yandal/basvurular" =>
                    new[] { Basvuru("A-1", "203011101", "CAP-BM", Bilgisayar), Basvuru("A-2", "203011102", "CAP-EEM", Elektrik) },
                "/api/cap-yandal/programdaki-ogrenciler" =>
                    new[] { Ilerleme("P-1", "203011101", "CAP-BM", Bilgisayar, 2.60m), Ilerleme("P-2", "203011102", "CAP-EEM", Elektrik, 2.60m) },
                _ => throw new InvalidOperationException("Beklenmeyen API yolu: " + request.RequestUri),
            };
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(JsonSerializer.Serialize(govde, govde.GetType(), OtomasyonApiIstemcisi.JsonAyarlari),
                    Encoding.UTF8, "application/json"),
            });
        }
    }

    private static OtomasyonFactory<Program> Fabrika(SahteBolumSartlari kimlik, string mod = "Api", string? secret = "test-secret") =>
        new(ayarlar: new Dictionary<string, string?>
        {
            ["VeriKaynagi:Mod"] = mod,
            ["VeriKaynagi:ApiAdresi"] = "https://api.test.local/",
            ["Kimlik:ClientSecret"] = secret,
        }, api: new SahteVeriApi(), bolumSartlari: kimlik);

    private static HttpClient Koordinator(OtomasyonFactory<Program> fabrika) =>
        fabrika.Istemci("koordinator.test", Bilgisayar, Fakulte, Roller.Akademisyen, Roller.CapYandalKoordinatoru);

    private static async Task<string> Html(HttpClient client, string sayfa)
    {
        var yanit = await client.GetAsync(sayfa);
        Assert.Equal(HttpStatusCode.OK, yanit.StatusCode);
        return await OtomasyonFactory.MetinAsync(yanit);
    }

    [Fact]
    public async Task Iki_bolumun_basvurusu_ayni_ekranda_her_biri_kendi_bolumunun_kontenjaniyla_gosterilir()
    {
        var kimlik = new SahteBolumSartlari();
        kimlik.Ayarla(Fakulte, Bilgisayar, ("Cap:Kontenjan", "2"));
        using var fabrika = Fabrika(kimlik);

        var html = await Html(Koordinator(fabrika), "/Koordinator/GelenBasvurular");

        Assert.Contains("data-ozet=\"kontenjan-CAP-BM\">2<", html);   // Bilgisayar: bölüm değeri
        Assert.Contains("data-ozet=\"kontenjan-CAP-EEM\">4<", html);  // Elektrik-Elektronik: varsayılan
        Assert.Single(Regex.Matches(html, "data-bolum-degeri"));
        Assert.DoesNotContain("data-sart-varsayilan", html);
        Assert.Equal(1, kimlik.TokenSayisi);
        Assert.Equal(2, kimlik.OkumaSayisi); // iki bölüm, bir kez
        Assert.All(kimlik.Istekler.Where(i => i.Yontem == HttpMethod.Get), i => Assert.Equal("Bearer makine-tokeni", i.Yetki));
    }

    [Fact]
    public async Task Ogrenci_takibinde_devam_sarti_kayitin_kendi_bolumunun_degeriyle_degerlendirilir()
    {
        var kimlik = new SahteBolumSartlari();
        kimlik.Ayarla(Fakulte, Bilgisayar, ("Cap:DevamGnoAltSiniri", "3.00"));
        using var fabrika = Fabrika(kimlik);

        var html = await Html(Koordinator(fabrika), "/Koordinator/OgrenciTakibi");

        // İki öğrencinin GNO'su 2,60: Bilgisayar'da bölüm şartı 3,00 (uyarı), Elektrik-Elektronik'te varsayılan 2,50 (uyarı yok).
        Assert.Contains("data-ozet=\"uyari\">1<", html);
        Assert.Contains("data-ozet=\"ogrenci\">2<", html);
    }

    [Fact]
    public async Task Gecersiz_veya_sinir_disi_deger_yok_sayilir_varsayilan_kalir()
    {
        var kimlik = new SahteBolumSartlari();
        kimlik.Ayarla(Fakulte, Bilgisayar, ("Cap:Kontenjan", "9999"), ("Cap:Bilinmeyen", "1"));
        using var fabrika = Fabrika(kimlik);

        var html = await Html(Koordinator(fabrika), "/Koordinator/GelenBasvurular");

        Assert.Contains("data-ozet=\"kontenjan-CAP-BM\">4<", html);
        Assert.DoesNotContain("data-bolum-degeri", html);
    }

    [Fact]
    public async Task Kimlik_sunucusuna_ulasilamazsa_varsayilan_degerler_ve_not_gorunur_sayfa_cokmez()
    {
        var kimlik = new SahteBolumSartlari { Ulasilamaz = true };
        using var fabrika = Fabrika(kimlik);

        var html = await Html(Koordinator(fabrika), "/Koordinator/GelenBasvurular");

        Assert.Contains("data-ozet=\"kontenjan-CAP-BM\">4<", html);
        Assert.Contains("data-sart-varsayilan", html);
        Assert.Contains(BolumSartDurumu.Mesaj, html);
        Assert.DoesNotContain("data-bolum-degeri", html);
    }

    [Fact]
    public async Task Onbellek_ikinci_istekte_kimlik_sunucusuna_gitmez()
    {
        var kimlik = new SahteBolumSartlari();
        kimlik.Ayarla(Fakulte, Bilgisayar, ("Cap:Kontenjan", "2"));
        using var fabrika = Fabrika(kimlik);
        var istemci = Koordinator(fabrika);

        await Html(istemci, "/Koordinator/GelenBasvurular");
        var ilkOkuma = kimlik.OkumaSayisi;
        var html = await Html(istemci, "/Koordinator/GelenBasvurular");

        Assert.Equal(ilkOkuma, kimlik.OkumaSayisi);
        Assert.Contains("data-ozet=\"kontenjan-CAP-BM\">2<", html);
    }

    [Fact]
    public async Task Onbellek_bolum_bazinda_hemen_gecersiz_kilinabilir()
    {
        var kimlik = new SahteBolumSartlari();
        kimlik.Ayarla(Fakulte, Bilgisayar, ("Cap:Kontenjan", "2"));
        using var fabrika = Fabrika(kimlik);
        var istemci = Koordinator(fabrika);
        await Html(istemci, "/Koordinator/GelenBasvurular");

        kimlik.Ayarla(Fakulte, Bilgisayar, ("Cap:Kontenjan", "3"));
        fabrika.Services.GetRequiredService<BolumSartDeposu>().Gecersiz(Fakulte, Bilgisayar);
        var html = await Html(istemci, "/Koordinator/GelenBasvurular");

        Assert.Contains("data-ozet=\"kontenjan-CAP-BM\">3<", html);
    }

    [Theory]
    [InlineData("Mock", null)]
    [InlineData("Mock", "")]
    [InlineData("Api", null)]
    [InlineData("Api", "")]
    public async Task Mock_modunda_veya_secret_yoksa_kimlik_sunucusuna_hic_istek_atilmaz(string mod, string? secret)
    {
        var kimlik = new SahteBolumSartlari();
        kimlik.Ayarla(Fakulte, Bilgisayar, ("Cap:Kontenjan", "2"));
        using var fabrika = Fabrika(kimlik, mod, secret);

        // Mock'ta örnek veri, Api'de sahte veri API'si; secret yoksa her iki durumda sayfa açılır, değerler varsayılandır.
        var yanit = await Koordinator(fabrika).GetAsync("/Koordinator/GelenBasvurular");

        Assert.Equal(HttpStatusCode.OK, yanit.StatusCode);
        Assert.Empty(kimlik.Istekler);
        Assert.DoesNotContain("data-bolum-degeri", await yanit.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Mock_modunda_secret_varsa_sart_okunur_ve_kayit_bazinda_uygulanir()
    {
        var kimlik = new SahteBolumSartlari();
        kimlik.Ayarla(Fakulte, Bilgisayar, ("Cap:Kontenjan", "2"));
        using var fabrika = new OtomasyonFactory<Program>(ayarlar: new Dictionary<string, string?>
        {
            ["VeriKaynagi:Mod"] = "Mock",
            ["Kimlik:ClientSecret"] = "test-secret",
        }, bolumSartlari: kimlik);

        var bilgisayar = await Html(Koordinator(fabrika), "/Koordinator/GelenBasvurular");
        var elektrik = await Html(
            fabrika.Istemci("koordinator.eem", Elektrik, Fakulte, Roller.Akademisyen, Roller.CapYandalKoordinatoru),
            "/Koordinator/GelenBasvurular");

        // Örnek (Mock) kayıtlar da programı açan bölümün değeriyle değerlendirilir (Icin(fakulte, bolum)):
        // yalnızca Bilgisayar'ın değeri değişti; Elektrik-Elektronik'in programı varsayılanı (4) kullanır.
        Assert.Contains("data-ozet=\"kontenjan-CAP-BM\">2<", bilgisayar);
        Assert.Contains("data-bolum-degeri", bilgisayar);
        Assert.Contains("data-ozet=\"kontenjan-CAP-EEM\">4<", elektrik);
        Assert.DoesNotContain("data-bolum-degeri", elektrik);
        Assert.DoesNotContain("data-sart-varsayilan", bilgisayar + elektrik);
        Assert.NotEmpty(kimlik.Istekler);
        Assert.All(kimlik.Istekler.Where(i => i.Yontem == HttpMethod.Get), i => Assert.Equal("Bearer makine-tokeni", i.Yetki));
    }

    [Fact]
    public async Task Mock_modunda_kimlik_sunucusuna_ulasilamazsa_varsayilan_degerler_ve_not_gorunur()
    {
        using var fabrika = new OtomasyonFactory<Program>(ayarlar: new Dictionary<string, string?>
        {
            ["VeriKaynagi:Mod"] = "Mock",
            ["Kimlik:ClientSecret"] = "test-secret",
        }, bolumSartlari: new SahteBolumSartlari { Ulasilamaz = true });

        var html = await Html(Koordinator(fabrika), "/Koordinator/GelenBasvurular");

        Assert.Contains("data-ozet=\"kontenjan-CAP-BM\">4<", html);
        Assert.Contains(BolumSartDurumu.Mesaj, html);
        Assert.DoesNotContain("data-bolum-degeri", html);
    }

    [Theory]
    [InlineData("0")]
    [InlineData("00:00:00")]
    [InlineData("-00:00:05")]
    [InlineData("on beş saniye")]
    public void Gecersiz_onbellek_suresi_acilista_reddedilir(string deger)
    {
        using var fabrika = new OtomasyonFactory<Program>(ayarlar: new Dictionary<string, string?>
        {
            ["VeriKaynagi:Mod"] = "Mock",
            [BolumSartAyarlari.OnbellekAyari] = deger,
        });

        var hata = Assert.ThrowsAny<Exception>(() => fabrika.CreateClient());
        Assert.Contains(BolumSartAyarlari.OnbellekAyari, hata.ToString());
    }

    [Fact]
    public void Onbellek_suresi_ayardan_okunur_ayar_yoksa_bes_dakikadir()
    {
        using var ayarsiz = new OtomasyonFactory<Program>(ayarlar: new Dictionary<string, string?> { ["VeriKaynagi:Mod"] = "Mock" });
        using var ayarli = new OtomasyonFactory<Program>(ayarlar: new Dictionary<string, string?>
        {
            ["VeriKaynagi:Mod"] = "Mock", [BolumSartAyarlari.OnbellekAyari] = "00:00:15",
        });

        Assert.Equal(TimeSpan.FromMinutes(5), ayarsiz.Services.GetRequiredService<BolumSartDeposu>().OnbellekSuresi);
        Assert.Equal(TimeSpan.FromSeconds(15), ayarli.Services.GetRequiredService<BolumSartDeposu>().OnbellekSuresi);
    }

    [Theory]
    [InlineData("CapYandal")]
    [InlineData("Danismanlik")]
    [InlineData("EtikKurul")]
    [InlineData("Intibak")]
    [InlineData("Iskur")]
    [InlineData("LisansProjeleri")]
    [InlineData("Mezuniyet")]
    [InlineData("Mudek")]
    [InlineData("SinavAnalizi")]
    public void Development_ayarinda_onbellek_suresi_on_bes_saniyedir(string otomasyon)
    {
        var kok = new DirectoryInfo(AppContext.BaseDirectory);
        while (!File.Exists(Path.Combine(kok.FullName, "SelcukSSO.sln")))
        {
            kok = kok.Parent!;
        }

        var dosya = Path.Combine(kok.FullName, "src", "Selcuk.Otomasyon." + otomasyon, "appsettings.Development.json");
        using var json = JsonDocument.Parse(File.ReadAllText(dosya));
        var deger = json.RootElement.GetProperty("BolumSartlari").GetProperty("OnbellekSuresi").GetString();
        var yapilandirma = new Microsoft.Extensions.Configuration.ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { [BolumSartAyarlari.OnbellekAyari] = deger }).Build();

        Assert.Equal(TimeSpan.FromSeconds(15), BolumSartAyarlari.Oku(yapilandirma).OnbellekSuresi);
    }
}
