using System.Net;
using Selcuk.TestYardimcilari;

namespace Selcuk.Demo.Obis.Tests;

/// <summary>Anasayfa'daki öğrenci bilgi tablosu "Melez" modda; sahte fakülte API'si, ağa çıkılmaz.</summary>
public sealed class ObisFakulteTests : IDisposable
{
    private const string Rozet = "Veri: fakülte API + örnek veri";
    private readonly SahteFakulteApi _api = new();
    private readonly List<ObisFactory> _fabrikalar = [];

    public void Dispose() => _fabrikalar.ForEach(f => f.Dispose());

    private ObisFactory Fabrika(string mod = "Melez")
    {
        var fabrika = new ObisFactory(sahteKimlik: true, fakulteApi: _api, ayarlar: new Dictionary<string, string?>
        {
            ["VeriKaynagi:Mod"] = mod,
            ["FakulteApi:Adres"] = SahteFakulteApi.Kok,
        });
        _fabrikalar.Add(fabrika);
        return fabrika;
    }

    private static HttpClient Ogrenci(ObisFactory fabrika, string kullaniciAdi, bool kurumsal)
    {
        var client = fabrika.HttpsIstemcisi("ogrenci");
        client.DefaultRequestHeaders.Add(ObisFactory.KullaniciBasligi, kullaniciAdi);
        if (kurumsal)
        {
            client.DefaultRequestHeaders.Add(ObisFactory.OgrenciNoBasligi, kullaniciAdi);
        }

        return client;
    }

    private static async Task<string> Html(HttpClient client, string sayfa = "/")
    {
        var yanit = await client.GetAsync(sayfa);
        Assert.Equal(HttpStatusCode.OK, yanit.StatusCode);
        return WebUtility.HtmlDecode(await yanit.Content.ReadAsStringAsync());
    }

    private static string Satir(string baslik, string deger) => $"<tr><th scope=\"row\">{baslik}</th><td>{deger}</td></tr>";

    [Fact]
    public async Task Kurumsal_ogrencide_numara_sinif_danisman_ve_GANO_APIden()
    {
        var html = await Html(Ogrenci(Fabrika(), SahteFakulteApi.Ogrenci1, kurumsal: true));

        Assert.Contains($"<td class=\"mono\">{SahteFakulteApi.Ogrenci1}</td>", html);
        Assert.Contains(Satir("Danışman", "Doç. Dr. Ecrin Karaca"), html);
        Assert.Contains(Satir("Sınıf", "4"), html);
        Assert.Contains(Satir("GANO", "3,40"), html);
        Assert.Contains(Rozet, html);
        Assert.DoesNotContain("data-fakulte=\"not\"", html);
        Assert.Equal([$"ogrenci/{SahteFakulteApi.Ogrenci1}"], _api.Yollar);
    }

    [Fact]
    public async Task Ogrenci_no_yoksa_ornek_veri_ve_APIye_istek_yok()
    {
        var html = await Html(Ogrenci(Fabrika(), "203011001", kurumsal: false));

        Assert.Contains(Satir("Danışman", "Örnek Akademisyen"), html);
        Assert.Contains(Satir("Sınıf", "3"), html);
        Assert.DoesNotContain(">GANO<", html);
        Assert.Empty(_api.Istekler);
    }

    [Fact]
    public async Task API_kapaliyken_not_ve_ornek_veri_kayit_yoksa_Kayit_yok()
    {
        var yok = await Html(Ogrenci(Fabrika(), "999999999", kurumsal: true));
        Assert.Contains("<p>Kayıt yok.</p>", yok);

        _api.Kes("baglanti");
        var kesik = await Html(Ogrenci(Fabrika(), SahteFakulteApi.Ogrenci1, kurumsal: true));
        Assert.Contains("Fakülte verisine şu an ulaşılamıyor; örnek veri gösteriliyor.", kesik);
        Assert.Contains(Satir("Danışman", "Örnek Akademisyen"), kesik);
        Assert.DoesNotContain(">GANO<", kesik);
    }

    [Theory]
    [InlineData("422")]
    [InlineData("bozuk")]
    public async Task Beklenmeyen_yanitta_genel_not_ve_ornek_veri_ayrinti_yok(string tur)
    {
        _api.Kes(tur);
        var html = await Html(Ogrenci(Fabrika(), SahteFakulteApi.Ogrenci1, kurumsal: true));

        Assert.Contains("Fakülte verisi şu an kullanılamıyor; örnek veri gösteriliyor.", html);
        Assert.DoesNotContain("ulaşılamıyor", html);
        Assert.DoesNotContain("422", html);
        Assert.DoesNotContain("value_error", html);
        Assert.Contains(Satir("Danışman", "Örnek Akademisyen"), html);
        Assert.Equal([$"ogrenci/{SahteFakulteApi.Ogrenci1}"], _api.Yollar);
    }

    [Fact]
    public async Task Mock_modda_APIye_istek_ve_rozet_yok()
    {
        var html = await Html(Ogrenci(Fabrika("Mock"), SahteFakulteApi.Ogrenci1, kurumsal: true));

        Assert.DoesNotContain(Rozet, html);
        Assert.DoesNotContain(">GANO<", html);
        Assert.Empty(_api.Istekler);
    }

    [Fact]
    public async Task Diger_sekmeler_APIye_gitmiyor()
    {
        var client = Ogrenci(Fabrika(), SahteFakulteApi.Ogrenci1, kurumsal: true);

        foreach (var sayfa in new[] { "/Transkript", "/HarcDurumu", "/SinavTarihleri" })
        {
            Assert.DoesNotContain(Rozet, await Html(client, sayfa));
        }

        Assert.Empty(_api.Istekler);
    }

    [Fact]
    public void Gecersiz_mod_acilista_duruyor()
    {
        var hata = Record.Exception(() => Fabrika("Karisik").CreateClient());

        Assert.Contains("'VeriKaynagi:Mod' ayarı geçersiz", hata?.ToString());
    }
}
