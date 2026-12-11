using System.Net;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using Selcuk.Identity.Data;
using Selcuk.Identity.Kurumsal;
using Selcuk.Identity.Pages.Account;

namespace Selcuk.Identity.Tests;

/// <summary>
/// R27: öğrenci e-postası → öğrenci numarası kuralı ("KurumsalHesap:OgrenciNoKurali", varsayılan "Yok"). Kural yalnızca
/// OgrenciGirisi=true VE OgrenciNoKurali=EpostaYerelKismi iken çalışır: yerel kısım tamamen rakam ve 5-15 hane ise
/// numaradır; önce POST /hesap/dogrula true dönmeli, sonra GET /ogrenci/{no} 200 (404 → ret), engelli öğrenim durumu
/// reddedilir. Varsayım (Selçuk'ta öğrenci e-postası numara@ogr.selcuk.edu.tr) gerçek test hesabıyla doğrulanmadı.
/// Sahte API (<see cref="SahteKurumsalApi"/>); ağa çıkılmaz, şifre her örnekte çalışma anında üretilir.
/// </summary>
public sealed class OgrenciNoKuraliTests : IDisposable
{
    private static readonly string OgrenciNo = (string)SahteKurumsalApi.OrnekDugumu("ogrenci.json")["ogrenci_no"]!;
    private static readonly string Ogrenci = OgrenciNo + "@ogr.selcuk.edu.tr";

    private readonly SahteKurumsalApi _api = new();
    private readonly List<SelcukIdentityFactory> _fabrikalar = [];

    public void Dispose() => _fabrikalar.ForEach(f => f.Dispose());

    private SelcukIdentityFactory Fabrika(string? ogrenciGirisi, string? kural)
    {
        var ayarlar = new Dictionary<string, string?>
        {
            ["KurumsalHesap:Mod"] = "TestApi",
            ["KurumsalHesap:ApiAdresi"] = SahteKurumsalApi.Kok,
        };
        if (ogrenciGirisi is not null)
        {
            ayarlar["KurumsalHesap:OgrenciGirisi"] = ogrenciGirisi;
        }

        if (kural is not null)
        {
            ayarlar["KurumsalHesap:OgrenciNoKurali"] = kural;
        }

        var factory = new SelcukIdentityFactory(services => services.AddHttpClient(KurumsalApiIstemcisi.HttpIstemciAdi)
            .ConfigurePrimaryHttpMessageHandler(() => _api), ayarlar);
        _fabrikalar.Add(factory);
        return factory;
    }

    private SelcukIdentityFactory KuralAcik() => Fabrika("true", KurumsalHesapAyarlari.KuralEpostaYerelKismi);

    private string[] Yollar => [.. _api.Istekler.Select(i => $"{i.Yontem} {i.Adres.AbsolutePath["/testapi/".Length..]}")];

    private async Task<string> SayfaAsync(SelcukIdentityFactory factory, string girilen, string? sifre = null)
    {
        var yanit = await SelcukIdentityFactory.GirisYapAsync(factory.HttpsIstemcisi(), girilen, sifre ?? _api.Sifre);
        Assert.Equal(HttpStatusCode.OK, yanit.StatusCode);
        return WebUtility.HtmlDecode(await yanit.Content.ReadAsStringAsync());
    }

    private static async Task<ApplicationUser?> BulAsync(SelcukIdentityFactory factory, string kullaniciAdi)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>().FindByNameAsync(kullaniciAdi);
    }

    private void OgrenimDurumu(string durum)
    {
        var ogrenci = SahteKurumsalApi.OrnekDugumu("ogrenci.json");
        ogrenci["ogrenim_durumu"] = durum;
        _api.Veri[$"ogrenci/{OgrenciNo}"] = ogrenci.ToJsonString();
    }

    // ---- Kapalıyken eskisi gibi ----

    [Theory]
    [InlineData(null, null)] // varsayılan
    [InlineData("false", null)]
    [InlineData("true", null)] // yalnızca öğrenci girişi: kural yok
    [InlineData("true", "Yok")]
    [InlineData("false", "EpostaYerelKismi")] // yalnızca kural
    [InlineData(null, "EpostaYerelKismi")]
    public async Task Iki_ayar_birlikte_acik_degilse_ogrenci_girisi_kapali_APIye_istek_gitmez(string? ogrenciGirisi, string? kural)
    {
        var factory = Fabrika(ogrenciGirisi, kural);

        var html = await SayfaAsync(factory, Ogrenci);

        Assert.Contains(KurumsalGiris.OgrenciGirisiKapaliMesaji, html);
        Assert.Empty(_api.Istekler);
        Assert.Null(await BulAsync(factory, OgrenciNo));
        await factory.DenetimKayitlariAsync(k => k.Any(x => x.OlayTuru == DenetimOlayi.KurumsalGirisBasarisiz
            && x.Ayrinti!.StartsWith("neden=ogrenci-girisi-kapali; ", StringComparison.Ordinal)));
    }

    [Fact]
    public void Varsayilan_kural_Yok_ve_depodaki_ayar_dosyalarinda_ogrenci_girisi_kapali()
    {
        var kok = new DirectoryInfo(AppContext.BaseDirectory);
        while (!File.Exists(Path.Combine(kok.FullName, "SelcukSSO.sln")))
        {
            kok = kok.Parent!;
        }

        var proje = Path.Combine(kok.FullName, "src", "Selcuk.Identity");
        var gelistirme = new ConfigurationBuilder().AddJsonFile(Path.Combine(proje, "appsettings.json"))
            .AddJsonFile(Path.Combine(proje, "appsettings.Development.json")).Build();
        var ayarlar = KurumsalHesapAyarlari.Oku(gelistirme, new Ortam());

        Assert.Equal(KurumsalHesapAyarlari.KuralYok, ayarlar.OgrenciNoKurali);
        Assert.False(ayarlar.OgrenciGirisi);
        Assert.False(ayarlar.OgrenciGirisiEtkin);
        // Mod Kapali (ayar yok) iken de kural "Yok".
        Assert.Equal(KurumsalHesapAyarlari.KuralYok,
            KurumsalHesapAyarlari.Oku(new ConfigurationBuilder().Build(), new Ortam()).OgrenciNoKurali);
    }

    // ---- Açıkken ----

    [Theory]
    [InlineData("harfli")]
    [InlineData("2026a3001")]
    [InlineData("o202633001")]
    [InlineData("202633.001")]
    [InlineData("1234")] // 5 haneden kısa
    [InlineData("1234567890123456")] // 15 haneden uzun
    public async Task Numaraya_cevrilemeyen_yerel_kisim_reddedilir_sifre_APIye_gonderilmez(string yerel)
    {
        var factory = KuralAcik();

        var html = await SayfaAsync(factory, yerel + "@ogr.selcuk.edu.tr");

        Assert.Contains(LoginModel.GenelHataMesaji, html);
        Assert.DoesNotContain(KurumsalGiris.OgrenciGirisiKapaliMesaji, html);
        Assert.Empty(_api.Istekler);
        Assert.Null(await BulAsync(factory, yerel));
        var kayitlar = await factory.DenetimKayitlariAsync(k => k.Any(x => x.OlayTuru == DenetimOlayi.KurumsalGirisBasarisiz));
        Assert.Matches("^neden=kisi-bulunamadi; kullanici_adi_ozeti=h1:[0-9a-f]{64}$", Assert.Single(kayitlar).Ayrinti!);
    }

    [Fact]
    public async Task Sifre_dogrulanmazsa_ogrenci_sorgulanmaz()
    {
        var factory = KuralAcik();

        var html = await SayfaAsync(factory, Ogrenci, "YanlisSifre123");

        Assert.Contains(LoginModel.GenelHataMesaji, html);
        Assert.Equal(["POST hesap/dogrula"], Yollar);
        Assert.Null(await BulAsync(factory, OgrenciNo));
    }

    [Fact]
    public async Task Ogrenci_sorgusu_404_donerse_reddedilir()
    {
        var factory = KuralAcik();

        var html = await SayfaAsync(factory, "999999999@ogr.selcuk.edu.tr");

        Assert.Contains(LoginModel.GenelHataMesaji, html);
        Assert.Equal(["POST hesap/dogrula", "GET ogrenci/999999999"], Yollar);
        Assert.Null(await BulAsync(factory, "999999999"));
        var kayitlar = await factory.DenetimKayitlariAsync(k => k.Any(x => x.OlayTuru == DenetimOlayi.KurumsalGirisBasarisiz));
        Assert.StartsWith("neden=kisi-bulunamadi; ", Assert.Single(kayitlar).Ayrinti!, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("Pasif")]
    [InlineData("Mezun")]
    [InlineData("İlişiği Kesilmiş")]
    public async Task Engelli_ogrenim_durumu_reddedilir(string durum)
    {
        OgrenimDurumu(durum);
        var factory = KuralAcik();

        var html = await SayfaAsync(factory, Ogrenci);

        Assert.Contains(LoginModel.GenelHataMesaji, html);
        Assert.Equal(["POST hesap/dogrula", $"GET ogrenci/{OgrenciNo}"], Yollar);
        Assert.Null(await BulAsync(factory, OgrenciNo));
        await factory.DenetimKayitlariAsync(k => k.Any(x => x.OlayTuru == DenetimOlayi.KurumsalGirisEngellendi));
    }

    [Theory]
    [InlineData("OKUYOR")]
    [InlineData("KAYIT DONDURMA")]
    public async Task Gecerli_durumdaki_ogrenci_dogrulama_ve_sorgu_sirasiyla_kabul_edilir(string durum)
    {
        OgrenimDurumu(durum);
        var factory = KuralAcik();

        var yanit = await SelcukIdentityFactory.GirisYapAsync(factory.HttpsIstemcisi(), Ogrenci, _api.Sifre);

        Assert.Equal(HttpStatusCode.Redirect, yanit.StatusCode);
        Assert.Equal(["POST hesap/dogrula", $"GET ogrenci/{OgrenciNo}"], Yollar);
        var kullanici = Assert.IsType<ApplicationUser>(await BulAsync(factory, OgrenciNo));
        Assert.Equal(Ogrenci, kullanici.Email);
        Assert.Null(kullanici.PasswordHash);
    }

    [Theory]
    [InlineData("12345", "12345")]
    [InlineData("202633001", "202633001")]
    [InlineData("123456789012345", "123456789012345")]
    [InlineData("1234", null)]
    [InlineData("1234567890123456", null)]
    [InlineData("20263300l", null)]
    [InlineData("２０２６３３００１", null)] // ASCII olmayan rakamlar
    [InlineData("", null)]
    public void Yerel_kisim_yalnizca_5_15_ASCII_rakamsa_numaradir(string yerel, string? beklenen) =>
        Assert.Equal(beklenen, KurumsalGiris.OgrenciNumarasi(yerel));

    private sealed class Ortam : IHostEnvironment
    {
        public string EnvironmentName { get; set; } = "Development";
        public string ApplicationName { get; set; } = "test";
        public string ContentRootPath { get; set; } = AppContext.BaseDirectory;
        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }
}
