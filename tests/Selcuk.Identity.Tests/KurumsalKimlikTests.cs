using System.Net;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using Selcuk.Identity.Data;
using Selcuk.Identity.Kurumsal;
using Selcuk.Identity.Pages.Account;

namespace Selcuk.Identity.Tests;

/// <summary>
/// "personel_eposta" / "ogrenci_no" claim'leri (eski "sicil" claim'i silinmez) ve öğrenim durumuna göre giriş kuralı.
/// Sahte API, ağa çıkılmaz; öğrenci yolu sınanabilsin diye öğrenci girişi açık.
/// </summary>
public sealed class KurumsalKimlikTests : IDisposable
{
    private const string Personel = "ekaraca@selcuk.edu.tr";
    private static readonly string OgrenciNo = (string)SahteKurumsalApi.OrnekDugumu("ogrenci.json")["ogrenci_no"]!;
    private static readonly string Ogrenci = OgrenciNo + "@ogr.selcuk.edu.tr";

    private readonly SahteKurumsalApi _api = new();
    private readonly SelcukIdentityFactory _factory;

    public KurumsalKimlikTests() => _factory = new SelcukIdentityFactory(
        services => services.AddHttpClient(KurumsalApiIstemcisi.HttpIstemciAdi).ConfigurePrimaryHttpMessageHandler(() => _api),
        new Dictionary<string, string?>
        {
            ["KurumsalHesap:Mod"] = "TestApi",
            ["KurumsalHesap:ApiAdresi"] = SahteKurumsalApi.Kok,
            ["KurumsalHesap:OgrenciGirisi"] = "true",
            // R27: öğrenci girişi yalnızca numara kuralıyla birlikte açılır.
            ["KurumsalHesap:OgrenciNoKurali"] = KurumsalHesapAyarlari.KuralEpostaYerelKismi,
        });

    public void Dispose() => _factory.Dispose();

    private async Task<HttpClient> GirisliAsync(string girilen, string? sifre = null)
    {
        var client = _factory.HttpsIstemcisi();
        var yanit = await SelcukIdentityFactory.GirisYapAsync(client, girilen, sifre ?? _api.Sifre);
        Assert.Equal(HttpStatusCode.Redirect, yanit.StatusCode);
        return client;
    }

    /// <summary>demo-obis ile verilen kapsamlarda kod + token; id_token, access_token ve userinfo gövdeleri.</summary>
    private async Task<(JsonElement IdToken, JsonElement AccessToken, JsonElement UserInfo)> TokenlarAsync(
        HttpClient client, string secret, string kapsam = "openid profile email roles")
    {
        var pkce = OidcYardimcisi.Pkce.Yeni();
        var kod = await OidcYardimcisi.KodAlAsync(client, pkce, Istemciler.DemoObisClientId, Istemciler.DemoObisRedirectUri, kapsam);
        var yanit = await OidcYardimcisi.TokenIsteAsync(client, kod, pkce.Verifier, secret);
        Assert.Equal(HttpStatusCode.OK, yanit.StatusCode);
        var token = JsonDocument.Parse(await yanit.Content.ReadAsStringAsync()).RootElement;
        var access = token.GetProperty("access_token").GetString()!;

        var istek = new HttpRequestMessage(HttpMethod.Get, "/connect/userinfo");
        istek.Headers.Authorization = new AuthenticationHeaderValue("Bearer", access);
        var bilgi = await client.SendAsync(istek);
        Assert.Equal(HttpStatusCode.OK, bilgi.StatusCode);

        return (OidcYardimcisi.JwtGovdesi(token.GetProperty("id_token").GetString()!), OidcYardimcisi.JwtGovdesi(access),
            JsonDocument.Parse(await bilgi.Content.ReadAsStringAsync()).RootElement.Clone());
    }

    private static string? Deger(JsonElement govde, string ad) =>
        govde.TryGetProperty(ad, out var d) ? d.GetString() : null;

    [Theory]
    [InlineData("personel", "personel_eposta", "ogrenci_no")]
    [InlineData("ogrenci", "ogrenci_no", "personel_eposta")]
    public async Task Claim_id_token_ve_userinfoda_var_access_tokenda_yok(string tur, string beklenen, string olmayan)
    {
        var secret = await OidcYardimcisi.DemoObisKaydetAsync(_factory);
        var client = await GirisliAsync(tur == "personel" ? Personel : Ogrenci);
        var deger = tur == "personel" ? Personel : OgrenciNo;

        var (idToken, accessToken, userInfo) = await TokenlarAsync(client, secret);

        Assert.Equal(deger, Deger(idToken, beklenen));
        Assert.Equal(deger, Deger(userInfo, beklenen));
        Assert.Null(Deger(idToken, olmayan));
        Assert.Null(Deger(userInfo, olmayan));
        // Sicil artık yazılmaz.
        Assert.Null(Deger(idToken, "sicil"));
        Assert.Null(Deger(userInfo, "sicil"));
        Assert.False(accessToken.TryGetProperty("sicil", out _));
        Assert.False(accessToken.TryGetProperty("personel_eposta", out _));
        Assert.False(accessToken.TryGetProperty("ogrenci_no", out _));
        Assert.DoesNotContain($"\"{deger}\"", accessToken.EnumerateObject()
            .Where(o => o.Name != "sub").Select(o => o.Value.GetRawText()));
    }

    [Fact]
    public async Task Profile_kapsami_olmadan_claim_verilmez()
    {
        var secret = await OidcYardimcisi.DemoObisKaydetAsync(_factory);
        var client = await GirisliAsync(Personel);

        var (idToken, accessToken, userInfo) = await TokenlarAsync(client, secret, "openid roles");

        foreach (var govde in new[] { idToken, accessToken, userInfo })
        {
            Assert.Null(Deger(govde, "sicil"));
            Assert.Null(Deger(govde, "personel_eposta"));
        }
    }

    [Fact]
    public async Task Yerel_hesapta_claim_yok()
    {
        var secret = await OidcYardimcisi.DemoObisKaydetAsync(_factory);
        var (kullaniciAdi, sifre) = await _factory.KullaniciOlusturAsync(Roller.Ogrenci);
        var client = await GirisliAsync(kullaniciAdi, sifre);

        var (idToken, accessToken, userInfo) = await TokenlarAsync(client, secret);

        foreach (var govde in new[] { idToken, accessToken, userInfo })
        {
            Assert.Null(Deger(govde, "sicil"));
            Assert.Null(Deger(govde, "personel_eposta"));
            Assert.Null(Deger(govde, "ogrenci_no"));
        }

        Assert.Empty(await _factory.TabloAsync("AspNetUserClaims"));
    }

    [Fact]
    public async Task Her_kurumsal_giriste_kimlik_claimi_tek_kayit_kaliyor_eski_sicil_claimi_silinmiyor()
    {
        await GirisliAsync(Personel);
        // API 2.1.0 öncesinden kalan sicil claim'i (silinmez, artık yenilenmez).
        await using (var scope = _factory.Services.CreateAsyncScope())
        {
            var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            var kullanici = (await userManager.FindByNameAsync("ekaraca"))!;
            Assert.True((await userManager.AddClaimAsync(kullanici, new("sicil", "7121"))).Succeeded);
        }

        await GirisliAsync(Personel);
        await GirisliAsync(Personel);

        var satirlar = await _factory.TabloAsync("AspNetUserClaims");
        Assert.Equal(2, satirlar.Count);
        Assert.Single(satirlar, s => s.Contains("personel_eposta") && s.Contains(Personel));
        Assert.Single(satirlar, s => s.Contains("sicil") && s.Contains("7121"));
    }

    private void OgrenimDurumu(string durum)
    {
        var ogrenci = SahteKurumsalApi.OrnekDugumu("ogrenci.json");
        ogrenci["ogrenim_durumu"] = durum;
        _api.Veri[$"ogrenci/{OgrenciNo}"] = ogrenci.ToJsonString();
    }

    private async Task<ApplicationUser?> KullaniciAsync()
    {
        await using var scope = _factory.Services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>().FindByNameAsync(OgrenciNo);
    }

    [Theory]
    [InlineData("Pasif")]
    [InlineData("PASİF")]
    [InlineData("Mezun")]
    [InlineData("İlişiği Kesilmiş")]
    public async Task Engelli_ogrenim_durumunda_giris_reddedilir_genel_mesaj_ve_ayri_denetim_olayi(string durum)
    {
        OgrenimDurumu(durum);
        var client = _factory.HttpsIstemcisi();

        var yanit = await SelcukIdentityFactory.GirisYapAsync(client, Ogrenci, _api.Sifre);

        Assert.Equal(HttpStatusCode.OK, yanit.StatusCode);
        var html = WebUtility.HtmlDecode(await yanit.Content.ReadAsStringAsync());
        Assert.Contains(LoginModel.GenelHataMesaji, html);
        Assert.DoesNotContain("öğrenim", html, StringComparison.OrdinalIgnoreCase);
        Assert.Null(await KullaniciAsync());
        Assert.Equal(HttpStatusCode.Redirect, (await client.GetAsync("/Account/Hesabim")).StatusCode);
        var kayitlar = await _factory.DenetimKayitlariAsync(k => k.Any(x => x.OlayTuru == DenetimOlayi.KurumsalGirisEngellendi));
        var kayit = Assert.Single(kayitlar);
        Assert.Matches("^neden=ogrenim-durumu-engelli; kullanici_adi_ozeti=h1:[0-9a-f]{64}$", kayit.Ayrinti!);
    }

    [Theory]
    [InlineData("OKUYOR")]
    [InlineData("KAYIT DONDURMA")]
    [InlineData("AKTİF-BEKLEMELİ")]
    [InlineData("ERASMUS(GİDEN)")]
    public async Task Devam_eden_ogrenim_durumunda_giris_serbest(string durum)
    {
        OgrenimDurumu(durum);

        await GirisliAsync(Ogrenci);

        Assert.NotNull(await KullaniciAsync());
    }

    [Fact]
    public async Task Sonradan_pasif_olan_ogrenci_giremez_sayac_artmaz()
    {
        await GirisliAsync(Ogrenci);
        OgrenimDurumu("Pasif");

        var yanit = await SelcukIdentityFactory.GirisYapAsync(_factory.HttpsIstemcisi(), Ogrenci, _api.Sifre);

        Assert.Equal(HttpStatusCode.OK, yanit.StatusCode);
        var kullanici = (await KullaniciAsync())!;
        Assert.Equal(0, kullanici.AccessFailedCount);
        await _factory.DenetimKayitlariAsync(k => k.Any(x =>
            x.OlayTuru == DenetimOlayi.KurumsalGirisEngellendi && x.KullaniciId == kullanici.Id));
    }

    private sealed class Ortam : IHostEnvironment
    {
        public string EnvironmentName { get; set; } = "Development";
        public string ApplicationName { get; set; } = "test";
        public string ContentRootPath { get; set; } = AppContext.BaseDirectory;
        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }

    private static KurumsalHesapAyarlari Oku(params (string, string?)[] ek) => KurumsalHesapAyarlari.Oku(
        new ConfigurationBuilder().AddInMemoryCollection(new (string, string?)[]
            { ("KurumsalHesap:Mod", "TestApi"), ("KurumsalHesap:ApiAdresi", SahteKurumsalApi.Kok) }
            .Concat(ek).Select(d => KeyValuePair.Create(d.Item1, d.Item2))).Build(), new Ortam());

    [Fact]
    public void Engelli_durum_listesi_ayardan_gelir_ayar_yoksa_varsayilan()
    {
        Assert.Contains("Pasif", Oku().EngelliOgrenimDurumlari);
        Assert.DoesNotContain("Kayıt Dondurmuş", Oku().EngelliOgrenimDurumlari);

        var ozel = Oku(("KurumsalHesap:EngelliOgrenimDurumlari:0", "Kayıt Dondurmuş")).EngelliOgrenimDurumlari;
        Assert.Equal(["Kayıt Dondurmuş"], ozel);

        var kok = new DirectoryInfo(AppContext.BaseDirectory);
        while (!File.Exists(Path.Combine(kok.FullName, "SelcukSSO.sln")))
        {
            kok = kok.Parent!;
        }

        var ayar = new ConfigurationBuilder()
            .AddJsonFile(Path.Combine(kok.FullName, "src", "Selcuk.Identity", "appsettings.json")).Build();
        Assert.Equal(KurumsalHesapAyarlari.VarsayilanEngelliDurumlar,
            ayar.GetSection("KurumsalHesap:EngelliOgrenimDurumlari").GetChildren().Select(c => c.Value));
    }

    [Theory]
    [InlineData("KurumsalHesap:EngelliOgrenimDurumlari", "Pasif")]
    [InlineData("KurumsalHesap:EngelliOgrenimDurumlari:0", " ")]
    [InlineData("KurumsalHesap:EngelliOgrenimDurumlari:0", "Aktif")]
    [InlineData("KurumsalHesap:EngelliOgrenimDurumlari:0", "aktif")]
    public void Gecersiz_engelli_durum_listesi_reddedilir(string anahtar, string deger)
    {
        var hata = Assert.Throws<InvalidOperationException>(() => Oku((anahtar, deger)));

        Assert.Contains("EngelliOgrenimDurumlari", hata.Message);
    }
}
