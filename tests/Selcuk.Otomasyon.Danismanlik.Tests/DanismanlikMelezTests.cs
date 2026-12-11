using System.Net;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Selcuk.Otomasyon.Ortak;
using Selcuk.Otomasyon.TestOrtak;
using Selcuk.TestYardimcilari;

namespace Selcuk.Otomasyon.Danismanlik.Tests;

/// <summary>
/// "Melez" mod: kişi bilgisi sahte fakülte API'sinden, görüşme kayıtları örnek veriden; kapsam, kesinti davranışı ve
/// yerel hesapların aynen Mock gibi çalışması. Ağa çıkılmaz.
/// </summary>
public sealed class DanismanlikMelezTests : IDisposable
{
    private readonly SahteFakulteApi _api = new();
    private readonly List<MelezFabrika> _fabrikalar = [];

    public void Dispose() => _fabrikalar.ForEach(f => f.Dispose());

    private sealed class MelezFabrika(SahteFakulteApi api, Dictionary<string, string?> ayarlar)
        : OtomasyonFactory<Program>(ayarlar: ayarlar)
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            base.ConfigureWebHost(builder);
            builder.ConfigureTestServices(services => services.AddHttpClient(FakulteApiIstemcisi.HttpIstemciAdi)
                .ConfigurePrimaryHttpMessageHandler(() => api));
        }
    }

    private MelezFabrika Fabrika(params (string Anahtar, string Deger)[] degisiklikler)
    {
        var ayarlar = new Dictionary<string, string?>
        {
            ["VeriKaynagi:Mod"] = "Melez",
            ["FakulteApi:Adres"] = SahteFakulteApi.Kok,
            ["FakulteApi:ZamanAsimi"] = "00:00:00.3",
        };
        foreach (var (anahtar, deger) in degisiklikler)
        {
            ayarlar[anahtar] = deger;
        }

        var fabrika = new MelezFabrika(_api, ayarlar);
        _fabrikalar.Add(fabrika);
        return fabrika;
    }

    private static HttpClient Kurumsal(MelezFabrika fabrika, string kullaniciAdi, string rol, string? eposta = null,
        string? ogrenciNo = null, string bolum = OtomasyonFactory.Bilgisayar)
    {
        var client = fabrika.Istemci(kullaniciAdi, bolum, OtomasyonFactory.Teknoloji, rol.Split(','));
        if (eposta is not null)
        {
            client.DefaultRequestHeaders.Add(OtomasyonFactory.PersonelEpostaBasligi, eposta);
        }

        if (ogrenciNo is not null)
        {
            client.DefaultRequestHeaders.Add(OtomasyonFactory.OgrenciNoBasligi, ogrenciNo);
        }

        return client;
    }

    private static HttpClient Hoca(MelezFabrika f) => Kurumsal(f, "ekaraca", "akademisyen,danisman", eposta: SahteFakulteApi.Karaca);

    private static HttpClient Baskan(MelezFabrika f, string bolum = OtomasyonFactory.Bilgisayar) =>
        Kurumsal(f, "ekaraca", "akademisyen,bolum_baskani", eposta: SahteFakulteApi.Karaca, bolum: bolum);

    private static HttpClient Ogrenci(MelezFabrika f, string no) => Kurumsal(f, no, "ogrenci", ogrenciNo: no);

    private static async Task<string> Html(HttpClient client, string sayfa)
    {
        var yanit = await client.GetAsync(sayfa);
        Assert.Equal(HttpStatusCode.OK, yanit.StatusCode);
        return await OtomasyonFactory.MetinAsync(yanit);
    }

    private static IReadOnlyList<string> Kayitlar(string html) => OtomasyonFactory.Kayitlar(html, "danismanlik");

    private static string Satir(string html, string id) => Regex.Match(html, $"<tr data-danismanlik=\"{id}\">[\\s\\S]*?</tr>").Value;

    private static IReadOnlyList<string> DanismanSatirlari(string html) =>
        [.. Regex.Matches(html, "<th scope=\"row\">([^<]+)</th>\\s*<td class=\"sayi\">(\\d+) / 5</td>")
            .Select(m => $"{m.Groups[1].Value}={m.Groups[2].Value}")];

    [Fact]
    public async Task Danisman_APIdeki_ogrencilerini_ogrenim_durumu_ve_GNO_uyarisiyla_goruyor()
    {
        var html = await Html(Hoca(Fabrika()), "/Danisman/Ogrencilerim");

        Assert.Equal([SahteFakulteApi.Ogrenci1, SahteFakulteApi.DusukGnoOgrenci, SahteFakulteApi.BirinciSinif], Kayitlar(html));
        Assert.Contains("Öğrenim durumu", html);
        Assert.DoesNotContain(">AKTS<", html);
        Assert.Contains("OKUYOR", Satir(html, SahteFakulteApi.Ogrenci1));
        Assert.Contains("KAYIT DONDURMA", Satir(html, SahteFakulteApi.DusukGnoOgrenci));
        Assert.Contains("GNO uygun", Satir(html, SahteFakulteApi.Ogrenci1));
        Assert.Contains("GNO sınırın altında", Satir(html, SahteFakulteApi.DusukGnoOgrenci));
        Assert.Contains("GNO henüz yok", Satir(html, SahteFakulteApi.BirinciSinif));
        Assert.Contains("Öğrenci bilgileri: fakülte API'si", html);
        Assert.Contains("Veri: fakülte API + örnek veri", html);
        Assert.DoesNotContain(FakulteVeriBildirimi.UlasilamiyorMetni, html);
        Assert.Equal([$"danisman/{SahteFakulteApi.Karaca}"], _api.Yollar);
    }

    [Fact]
    public async Task Gorusme_notlari_ornek_veriden_APIdeki_ogrencilerle_eslesen_kayit_yoksa_Kayit_yok()
    {
        var html = await Html(Hoca(Fabrika()), "/Danisman/GorusmeNotlari");

        Assert.Empty(Kayitlar(html));
        Assert.Contains("Kayıt yok.", html);
        Assert.Contains($"<option value=\"{SahteFakulteApi.Ogrenci1}\">", html);
    }

    [Fact]
    public async Task Ogrenci_APIdeki_danismanini_goruyor_ve_yalnizca_kendi_numarasi_sorgulaniyor()
    {
        var fabrika = Fabrika();

        var html = await Html(Ogrenci(fabrika, SahteFakulteApi.Ogrenci1), "/Ogrenci/Danismanim");

        Assert.Equal([SahteFakulteApi.Ogrenci1], Kayitlar(html));
        Assert.Contains("Doç. Dr. Ecrin Karaca", html);
        Assert.Contains("Sınıf ve GNO", html);
        Assert.Contains("4. sınıf, GNO 3,40", html);
        Assert.Equal([$"ogrenci/{SahteFakulteApi.Ogrenci1}"], _api.Yollar);

        var yok = await Html(Ogrenci(fabrika, "999999999"), "/Ogrenci/Danismanim");
        Assert.Contains("Kayıt yok.", yok);
        Assert.Empty(Kayitlar(yok));
    }

    [Fact]
    public async Task Baskan_bolumun_danismanlarini_ve_ogrencilerini_goruyor_baska_bolum_gorunmuyor()
    {
        var fabrika = Fabrika();

        var html = await Html(Baskan(fabrika), "/Baskan/DanismanAtama");

        // Bölüm danışman listesinde yalnızca öğrencisi olan öğretim elemanları vardır (API 2.1.0).
        Assert.Equal(["Doç. Dr. Ecrin Karaca=3"], DanismanSatirlari(html));
        Assert.DoesNotContain("Uydurma Elektrikçi", html);
        Assert.Equal([SahteFakulteApi.Ogrenci1, SahteFakulteApi.DusukGnoOgrenci, SahteFakulteApi.BirinciSinif], Kayitlar(html));
        Assert.DoesNotContain(_api.Yollar, y => y.Contains(SahteFakulteApi.Elektrikci) || y.Contains("033002"));

        var istekSayisi = _api.Istekler.Count;
        Assert.Equal(["ayarlar", "birim/033001/danismanlar", $"danisman/{SahteFakulteApi.Karaca}"], _api.Yollar);
        await Html(Baskan(fabrika), "/Baskan/DanismanAtama");
        Assert.Equal(istekSayisi, _api.Istekler.Count); // önbellek

        var eem = await Html(Baskan(fabrika, OtomasyonFactory.ElektrikElektronik), "/Baskan/DanismanAtama");
        Assert.Equal(["Prof. Dr. Uydurma Elektrikçi=1"], DanismanSatirlari(eem));
        Assert.Equal([SahteFakulteApi.EemOgrenci], Kayitlar(eem));
        Assert.DoesNotContain("Ecrin Karaca</th>", eem);
    }

    [Theory]
    [InlineData("500", FakulteVeriBildirimi.UlasilamiyorMetni)]
    [InlineData("503", FakulteVeriBildirimi.UlasilamiyorMetni)]
    [InlineData("baglanti", FakulteVeriBildirimi.UlasilamiyorMetni)]
    [InlineData("zaman-asimi", FakulteVeriBildirimi.UlasilamiyorMetni)]
    [InlineData("bozuk", FakulteVeriBildirimi.KullanilamiyorMetni)]
    [InlineData("422", FakulteVeriBildirimi.KullanilamiyorMetni)]
    public async Task API_kapaliyken_bilgi_notu_ve_200_ornek_veri_davranisi(string tur, string metin)
    {
        var fabrika = Fabrika();
        _api.Kes(tur);
        var diger = metin == FakulteVeriBildirimi.UlasilamiyorMetni
            ? FakulteVeriBildirimi.KullanilamiyorMetni
            : FakulteVeriBildirimi.UlasilamiyorMetni;

        var baskan = await Html(Baskan(fabrika), "/Baskan/DanismanAtama");
        Assert.Contains(metin, baskan);
        Assert.DoesNotContain(diger, baskan);
        Assert.Contains("ORN-0111", Kayitlar(baskan));
        // İlk hatada durulur: yalnızca ayarlar denendi.
        Assert.Equal(["ayarlar"], _api.Yollar);

        var hoca = await Html(Hoca(fabrika), "/Danisman/Ogrencilerim");
        Assert.Contains(metin, hoca);
        Assert.Contains("Kayıt yok.", hoca); // örnek veride ekaraca'nın öğrencisi yok
        Assert.Contains("Görüşme aralığı hedefi", hoca);

        var ogrenci = await Html(Ogrenci(fabrika, SahteFakulteApi.Ogrenci1), "/Ogrenci/Danismanim");
        Assert.Contains(metin, ogrenci);
        Assert.Contains("Danışmanlık kaydın bulunamadı.", ogrenci);
    }

    [Fact]
    public async Task Danisman_olmayan_personelde_404_kayit_yok_sayilir_bilgi_notu_yok()
    {
        var html = await Html(Kurumsal(Fabrika(), "umemur", "akademisyen,danisman", eposta: SahteFakulteApi.Memur),
            "/Danisman/Ogrencilerim");

        Assert.Empty(Kayitlar(html));
        Assert.Contains("Kayıt yok.", html);
        Assert.DoesNotContain(FakulteVeriBildirimi.UlasilamiyorMetni, html);
        Assert.DoesNotContain(FakulteVeriBildirimi.KullanilamiyorMetni, html);
        Assert.Equal([$"danisman/{SahteFakulteApi.Memur}"], _api.Yollar);
    }

    [Fact]
    public async Task Yerel_test_hesaplari_Melez_modda_Mock_gibi_calisiyor_APIye_istek_yok()
    {
        var fabrika = Fabrika();
        var hoca = fabrika.Istemci("hoca.test", roller: ["akademisyen", "danisman"]);
        var ogrenci = fabrika.Istemci("203011002", roller: "ogrenci");
        var baskan = fabrika.Istemci("baskan.test", roller: ["akademisyen", "bolum_baskani"]);

        var ogrenciler = await Html(hoca, "/Danisman/Ogrencilerim");
        Assert.Equal(["203011001", "203011002", "ORN-0101", "ORN-0102", "ORN-0103"], Kayitlar(ogrenciler));
        Assert.Contains("Görüşme aralığı hedefi", ogrenciler);
        Assert.Contains(">AKTS<", ogrenciler);
        Assert.DoesNotContain("Öğrenim durumu", ogrenciler);
        Assert.Contains("Sınıf, AKTS ve GNO", await Html(ogrenci, "/Ogrenci/Danismanim"));
        var atama = await Html(baskan, "/Baskan/DanismanAtama");
        Assert.Equal(15, Kayitlar(atama).Count);
        Assert.Contains("Test Akademisyen=5", DanismanSatirlari(atama));
        Assert.DoesNotContain("data-kaynak=\"fakulte\"", ogrenciler + atama);
        Assert.Empty(_api.Istekler);
    }

    [Fact]
    public async Task Mock_modda_personel_epostasi_olsa_da_APIye_istek_yok_ve_rozet_ornek_veri()
    {
        var fabrika = Fabrika(("VeriKaynagi:Mod", "Mock"));

        var html = await Html(Hoca(fabrika), "/Danisman/Ogrencilerim");

        Assert.Contains("Veri: örnek veri", html);
        Assert.Empty(_api.Istekler);
    }

    [Fact]
    public void Gecersiz_GNO_siniri_acilista_duruyor()
    {
        var fabrika = Fabrika(("DanismanlikSartlari:GnoUyariSiniri", "5"));

        Assert.Contains("GnoUyariSiniri", Assert.Throws<OptionsValidationException>(() => fabrika.CreateClient()).Message);
    }
}
