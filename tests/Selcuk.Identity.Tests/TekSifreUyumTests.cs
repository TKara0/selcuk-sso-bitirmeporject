using System.Net;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;
using OpenIddict.Abstractions;
using Selcuk.Identity.Data;
using Selcuk.Identity.TekSifre;
using static OpenIddict.Abstractions.OpenIddictConstants;

namespace Selcuk.Identity.Tests;

/// <summary>
/// TekSifre uyum modu (R21): kitle yazılmış bir istemcinin bu kimlik sunucusuna yalnızca Authority'yi değiştirerek
/// bağlanabilmesi. Kapalıyken hiçbir şeyin değişmediği, istemci dosyasının doğrulanması, idempotent kayıt, rol eşlemesi,
/// token/userinfo claim'leri, sayfa sözleşmesi (/giris, /hesabim, /cikis), çıkış ve Back-Channel Logout, 403 ve tanı
/// metinleri. Ağ yoktur: Back-Channel POST'ları sahte alıcıya gider. Dosyalar geçici klasörde, parolalar ve sırlar
/// çalışma anında üretilir.
/// </summary>
public sealed partial class TekSifreUyumTests : IDisposable
{
    private const string IstemciKimligi = "ornek-uygulama";
    private const string Adres = "http://localhost:5555";
    private const string Donus = Adres + "/signin-oidc";
    private const string CikisDonus = Adres + "/signout-callback-oidc";
    private const string BackChannelAdresi = Adres + "/api/auth/backchannel-logout";
    private const string Kapsam = "openid profile email roles kurum";

    private readonly string _klasor = Path.Combine(Path.GetTempPath(), "teksifre-test-" + Guid.NewGuid().ToString("N"));
    private readonly string _istemciSirri = Base64UrlEncoder.Encode(RandomNumberGenerator.GetBytes(32));
    private readonly string _demoParola = $"Aa1{Guid.NewGuid():N}";
    private readonly List<SelcukIdentityFactory> _fabrikalar = [];

    public TekSifreUyumTests() => Directory.CreateDirectory(_klasor);

    public void Dispose()
    {
        foreach (var fabrika in _fabrikalar)
        {
            fabrika.Dispose();
        }

        Directory.Delete(_klasor, recursive: true);
    }

    // ---------------------------------------------------------------------------------------------------------
    // Yardımcılar
    // ---------------------------------------------------------------------------------------------------------

    private sealed class SahteOrtam(string ad) : IHostEnvironment
    {
        public string EnvironmentName { get; set; } = ad;
        public string ApplicationName { get; set; } = "test";
        public string ContentRootPath { get; set; } = ".";
        public Microsoft.Extensions.FileProviders.IFileProvider ContentRootFileProvider { get; set; } = null!;
    }

    private Dictionary<string, object?> IstemciNesnesi(string clientId = IstemciKimligi, string tur = "gizli",
        string[]? izinliRoller = null) => new()
    {
        ["clientId"] = clientId,
        ["ad"] = "Örnek Uygulama",
        ["aciklama"] = "Deneme uygulaması.",
        ["ikon"] = "clipboard-check",
        ["tur"] = tur,
        ["sir"] = tur == "gizli" ? _istemciSirri : null,
        ["anaSayfa"] = Adres,
        ["girisDonusAdresleri"] = new[] { Donus },
        ["cikisDonusAdresleri"] = new[] { CikisDonus },
        ["backchannelAdresi"] = BackChannelAdresi,
        ["kapsamlar"] = Kapsam,
        ["izinliRoller"] = izinliRoller ?? ["AkademikPersonel", "OrnekYoneticisi"],
    };

    private object[] YeniRoller() => [new { kod = "OrnekYoneticisi", ad = "Örnek Yöneticisi" }];

    private object[] DemoKullanicilar() =>
    [
        new
        {
            kullaniciAdi = "ornek.yonetici", ad = "Ela", soyad = "Toprak", unvan = "Dr. Öğr. Üyesi", tur = "AkademikPersonel",
            roller = new[] { "AkademikPersonel", "OrnekYoneticisi" }, bolum = "BM", personelNo = "9101",
        },
    ];

    private string Yaz(object icerik, string ad = "teksifre-istemci.json")
    {
        var yol = Path.Combine(_klasor, Guid.NewGuid().ToString("N") + "-" + ad);
        File.WriteAllText(yol, JsonSerializer.Serialize(icerik));
        return yol;
    }

    private string VarsayilanDosya(string clientId = IstemciKimligi, string[]? izinli = null) => Yaz(new
    {
        istemci = IstemciNesnesi(clientId, izinliRoller: izinli),
        yeniRoller = YeniRoller(),
        demoKullanicilar = DemoKullanicilar(),
    });

    private SelcukIdentityFactory Fabrika(string[]? dosyalar = null, bool uyum = true, bool demoParola = true)
    {
        var ayarlar = new Dictionary<string, string?>();
        if (uyum)
        {
            ayarlar["TekSifreUyum:Etkin"] = "true";
            for (var i = 0; i < (dosyalar?.Length ?? 0); i++)
            {
                ayarlar[$"TekSifreUyum:IstemciDosyalari:{i}"] = dosyalar![i];
            }
        }

        if (demoParola)
        {
            ayarlar[TekSifreAyarlari.DemoParolaAyari] = _demoParola;
        }

        var fabrika = new SelcukIdentityFactory(ayarlar: ayarlar);
        _fabrikalar.Add(fabrika);
        return fabrika;
    }

    private SelcukIdentityFactory UyumFabrikasi(string? clientId = null, string[]? izinli = null) =>
        Fabrika([VarsayilanDosya(clientId ?? IstemciKimligi, izinli)]);

    private async Task<HttpResponseMessage> UyumGirisAsync(HttpClient client, string kullaniciAdi, string? sifre = null) =>
        await SelcukIdentityFactory.FormGonderAsync(client, "/giris", new()
        {
            ["UserName"] = kullaniciAdi,
            ["Password"] = sifre ?? _demoParola,
        });

    private async Task<HttpClient> GirisYapmisAsync(SelcukIdentityFactory fabrika, string kullaniciAdi)
    {
        var client = fabrika.HttpsIstemcisi();
        var yanit = await UyumGirisAsync(client, kullaniciAdi);
        Assert.Equal(HttpStatusCode.Redirect, yanit.StatusCode);
        return client;
    }

    private async Task<JsonElement> TokenAlAsync(HttpClient client, string kapsam = Kapsam)
    {
        var pkce = OidcYardimcisi.Pkce.Yeni();
        var code = await OidcYardimcisi.KodAlAsync(client, pkce, IstemciKimligi, Donus, kapsam);
        var yanit = await client.PostAsync("/connect/token", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            [Parameters.GrantType] = GrantTypes.AuthorizationCode,
            [Parameters.Code] = code,
            [Parameters.RedirectUri] = Donus,
            [Parameters.ClientId] = IstemciKimligi,
            [Parameters.ClientSecret] = _istemciSirri,
            [Parameters.CodeVerifier] = pkce.Verifier,
        }));
        Assert.Equal(HttpStatusCode.OK, yanit.StatusCode);
        return JsonDocument.Parse(await yanit.Content.ReadAsStringAsync()).RootElement.Clone();
    }

    private static async Task<JsonElement> UserInfoAsync(HttpClient client, string accessToken)
    {
        using var istek = new HttpRequestMessage(HttpMethod.Get, "/connect/userinfo");
        istek.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        var yanit = await client.SendAsync(istek);
        Assert.Equal(HttpStatusCode.OK, yanit.StatusCode);
        return JsonDocument.Parse(await yanit.Content.ReadAsStringAsync()).RootElement.Clone();
    }

    private static string[] Dizi(JsonElement eleman)
    {
        Assert.Equal(JsonValueKind.Array, eleman.ValueKind);
        return [.. eleman.EnumerateArray().Select(e => e.GetString()!)];
    }

    private static async Task<long> IstemciSayisiAsync(SelcukIdentityFactory fabrika, string clientId)
    {
        await using var scope = fabrika.Services.CreateAsyncScope();
        var manager = scope.ServiceProvider.GetRequiredService<IOpenIddictApplicationManager>();
        return await manager.FindByClientIdAsync(clientId) is null ? 0 : 1;
    }

    // ---------------------------------------------------------------------------------------------------------
    // Mod kapalı: bugünkü davranış
    // ---------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task Kapaliyken_giris_hesabim_cikis_ve_dogrulama_adresleri_404()
    {
        var fabrika = Fabrika(uyum: false);
        var client = fabrika.HttpsIstemcisi();

        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync("/giris")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync("/giris/dogrulama")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync("/hesabim")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.PostAsync("/cikis", new FormUrlEncodedContent([]))).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync("/cikis")).StatusCode);
    }

    [Fact]
    public async Task Kapaliyken_oturumsuz_authorize_mevcut_giris_sayfasina_yonlenir()
    {
        var fabrika = Fabrika(uyum: false);
        await OidcYardimcisi.DemoObisKaydetAsync(fabrika);
        var client = fabrika.HttpsIstemcisi();

        var yanit = await client.GetAsync(OidcYardimcisi.AuthorizeAdresi(OidcYardimcisi.Pkce.Yeni()));

        Assert.Equal(HttpStatusCode.Redirect, yanit.StatusCode);
        Assert.Equal("/Account/Login", YolKismi(yanit.Headers.Location!));
    }

    /// <summary>Yönlendirme adresinin yalnızca yolu (göreli veya mutlak olması fark etmez).</summary>
    private static string YolVeSorgu(Uri adres) => adres.IsAbsoluteUri ? adres.PathAndQuery : adres.OriginalString;

    private static string YolKismi(Uri adres) =>
        adres.IsAbsoluteUri ? adres.AbsolutePath : adres.OriginalString.Split('?')[0];


    [Fact]
    public async Task Kapaliyken_mevcut_istemcinin_token_icerigi_ve_discovery_degismez()
    {
        var fabrika = Fabrika(uyum: false);
        var secret = await OidcYardimcisi.DemoObisKaydetAsync(fabrika);
        var (kullanici, sifre) = await fabrika.KullaniciOlusturAsync("ogrenci", "Teknoloji Fakültesi", "Bilgisayar Mühendisliği");
        var client = fabrika.HttpsIstemcisi();
        Assert.Equal(HttpStatusCode.Redirect, (await SelcukIdentityFactory.GirisYapAsync(client, kullanici, sifre)).StatusCode);

        var token = await OidcYardimcisi.TokenAlAsync(client, secret);
        var idToken = OidcYardimcisi.JwtGovdesi(token.GetProperty("id_token").GetString()!);

        Assert.Equal("ogrenci", idToken.GetProperty("role").GetString());
        foreach (var ad in new[] { "given_name", "family_name", "user_type", "title", "student_no", "personnel_no", "department", "email_verified" })
        {
            Assert.False(idToken.TryGetProperty(ad, out _), $"'{ad}' kapalı modda id_token'da olmamalı.");
        }

        Assert.Equal("Teknoloji Fakültesi", idToken.GetProperty("fakulte").GetString());
        Assert.Equal("Bilgisayar Mühendisliği", idToken.GetProperty("bolum").GetString());

        var kesif = JsonDocument.Parse(await client.GetStringAsync("/.well-known/openid-configuration")).RootElement;
        Assert.DoesNotContain("kurum", kesif.GetProperty("scopes_supported").EnumerateArray().Select(e => e.GetString()));
        Assert.Contains("form_post", kesif.GetProperty("response_modes_supported").EnumerateArray().Select(e => e.GetString()));
    }

    [Fact]
    public async Task Kapaliyken_tanı_metinleri_ve_kurum_kapsami_yok()
    {
        var fabrika = Fabrika(uyum: false);
        await OidcYardimcisi.DemoObisKaydetAsync(fabrika);
        var client = fabrika.HttpsIstemcisi();

        var yanit = await client.GetAsync(OidcYardimcisi.AuthorizeAdresi(OidcYardimcisi.Pkce.Yeni(), "yok-boyle", Donus, "openid"));
        Assert.Equal(HttpStatusCode.BadRequest, yanit.StatusCode);
        Assert.DoesNotContain("client_id gecersiz", await yanit.Content.ReadAsStringAsync());
    }

    // ---------------------------------------------------------------------------------------------------------
    // Ayarlar ve açılış koruması
    // ---------------------------------------------------------------------------------------------------------

    [Theory]
    [InlineData("Development", true)]
    [InlineData("Testing", true)]
    [InlineData("Production", false)]
    [InlineData("Staging", false)]
    public void Etkin_yalnizca_Development_ve_Testing_ortaminda_kabul_edilir(string ortam, bool kabul)
    {
        var ayar = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["TekSifreUyum:Etkin"] = "true",
        }).Build();

        if (kabul)
        {
            Assert.True(TekSifreAyarlari.Oku(ayar, new SahteOrtam(ortam), []).Etkin);
        }
        else
        {
            var hata = Assert.Throws<InvalidOperationException>(() => TekSifreAyarlari.Oku(ayar, new SahteOrtam(ortam), []));
            Assert.Contains("TekSifreUyum:Etkin", hata.Message);
            Assert.Contains("Development", hata.Message);
        }
    }

    [Fact]
    public void Komut_satirindaki_istemci_secenegi_modu_acar_tekrarlanabilir_ve_uretimde_reddedilir()
    {
        var bos = new ConfigurationBuilder().Build();
        var a = Path.Combine(_klasor, "a.json");
        var b = Path.Combine(_klasor, "b.json");

        var ayar = TekSifreAyarlari.Oku(bos, new SahteOrtam("Development"), ["--istemci", a, "--istemci=" + b, "--urls", "x"]);

        Assert.True(ayar.Etkin);
        Assert.Equal([a, b], ayar.IstemciDosyalari);
        Assert.False(TekSifreAyarlari.Oku(bos, new SahteOrtam("Development"), []).Etkin);
        Assert.Throws<InvalidOperationException>(() => TekSifreAyarlari.Oku(bos, new SahteOrtam("Production"), ["--istemci", a]));
        Assert.Throws<InvalidOperationException>(() => TekSifreAyarlari.Oku(bos, new SahteOrtam("Development"), ["--istemci"]));
    }

    [Fact]
    public void Hatali_istemci_dosyasi_uygulamanin_acilisini_dosya_ve_alan_adiyla_durdurur()
    {
        var dosya = Yaz(new { istemci = IstemciNesnesi(izinliRoller: ["SistemYoneticisi"]) });
        var fabrika = Fabrika([dosya]);

        var hata = Assert.ThrowsAny<Exception>(() => fabrika.Services);

        var mesaj = string.Join(" | ", Zincir(hata).Select(e => e.Message));
        Assert.Contains(dosya, mesaj);
        Assert.Contains("istemci.izinliRoller", mesaj);
    }

    private static IEnumerable<Exception> Zincir(Exception e)
    {
        for (var x = e; x is not null; x = x.InnerException!)
        {
            yield return x;
        }
    }

    // ---------------------------------------------------------------------------------------------------------
    // İstemci dosyası doğrulaması
    // ---------------------------------------------------------------------------------------------------------

    private string HataIleOku(Action<Dictionary<string, object?>> bozucu, Func<object[]>? yeniRoller = null)
    {
        var ist = IstemciNesnesi();
        bozucu(ist);
        var dosya = Yaz(new { istemci = ist, yeniRoller = yeniRoller?.Invoke() });
        var hata = Assert.Throws<InvalidOperationException>(() => TekSifreIstemciOkuyucu.Oku(dosya));
        Assert.Contains(dosya, hata.Message);
        return hata.Message;
    }

    [Fact]
    public void Gecerli_dosya_okunur()
    {
        var dosya = Yaz(new { istemci = IstemciNesnesi(), yeniRoller = YeniRoller(), demoKullanicilar = DemoKullanicilar() });

        var okunan = TekSifreIstemciOkuyucu.Oku(dosya);

        Assert.Equal(IstemciKimligi, okunan.Istemci.ClientId);
        Assert.True(okunan.Istemci.Gizli);
        Assert.Equal(_istemciSirri, okunan.Istemci.Sir);
        Assert.Equal(new Uri(Donus), Assert.Single(okunan.Istemci.GirisDonusAdresleri));
        Assert.Equal(new Uri(BackChannelAdresi), okunan.Istemci.BackChannelAdresi);
        Assert.Equal(["openid", "profile", "email", "roles", "kurum"], okunan.Istemci.Kapsamlar);
        Assert.Equal(["AkademikPersonel", "OrnekYoneticisi"], okunan.Istemci.IzinliRoller);
        Assert.Equal("OrnekYoneticisi", Assert.Single(okunan.YeniRoller).Kod);
        var demo = Assert.Single(okunan.DemoKullanicilar);
        Assert.Equal("ornek.yonetici", demo.KullaniciAdi);
        Assert.Equal("AkademikPersonel", demo.Tur);
    }

    [Fact]
    public void Kapsamlar_yoksa_varsayilan_kume_kullanilir()
    {
        var dosya = Yaz(new { istemci = IstemciNesnesi().Where(k => k.Key != "kapsamlar").ToDictionary(k => k.Key, k => k.Value) });

        Assert.Equal(["openid", "profile", "email", "roles", "kurum"], TekSifreIstemciOkuyucu.Oku(dosya).Istemci.Kapsamlar);
    }

    [Fact]
    public void Zorunlu_alan_eksikse_hata_alan_adini_soyler()
    {
        var mesaj = HataIleOku(i => i.Remove("girisDonusAdresleri"));

        Assert.Contains("istemci.girisDonusAdresleri", mesaj);
    }

    [Fact]
    public void Istemci_bolumu_yoksa_hata()
    {
        var dosya = Yaz(new { yeniRoller = YeniRoller() });

        var hata = Assert.Throws<InvalidOperationException>(() => TekSifreIstemciOkuyucu.Oku(dosya));

        Assert.Contains("'istemci'", hata.Message);
    }

    [Theory]
    [InlineData("Buyuk-Harf")]
    [InlineData("ab")]
    [InlineData("-baslangic")]
    [InlineData("alt_cizgi")]
    [InlineData("türkçe-ad")]
    public void Gecersiz_clientId_reddedilir(string clientId)
    {
        var mesaj = HataIleOku(i => i["clientId"] = clientId);

        Assert.Contains("istemci.clientId", mesaj);
    }

    [Theory]
    [InlineData("https://ornek.edu.tr/signin-oidc")]
    [InlineData("http://192.168.1.5:5000/signin-oidc")]
    [InlineData("http://localhost.evil.test/signin-oidc")]
    [InlineData("ftp://localhost/x")]
    public void Localhost_disi_giris_donus_adresi_reddedilir(string adres)
    {
        var mesaj = HataIleOku(i => i["girisDonusAdresleri"] = new[] { adres });

        Assert.Contains("istemci.girisDonusAdresleri", mesaj);
    }

    [Fact]
    public void Localhost_disi_cikis_ve_backchannel_adresleri_reddedilir()
    {
        Assert.Contains("istemci.cikisDonusAdresleri", HataIleOku(i => i["cikisDonusAdresleri"] = new[] { "https://ornek.edu.tr/" }));
        Assert.Contains("istemci.backchannelAdresi", HataIleOku(i => i["backchannelAdresi"] = "https://ornek.edu.tr/bc"));
    }

    [Theory]
    [InlineData("kucuk")]
    [InlineData("Ab")]
    [InlineData("Türkçe")]
    [InlineData("Rol-Adi")]
    public void Gecersiz_rol_kodu_reddedilir(string kod)
    {
        Assert.Contains("istemci.izinliRoller", HataIleOku(i => i["izinliRoller"] = new[] { kod }));
        Assert.Contains("yeniRoller[0].kod", HataIleOku(_ => { }, () => [new { kod, ad = "x" }]));
    }

    [Fact]
    public void SistemYoneticisi_izinli_rol_olamaz_ve_demo_kullaniciya_verilemez()
    {
        var mesaj = HataIleOku(i => i["izinliRoller"] = new[] { "AkademikPersonel", "SistemYoneticisi" });
        Assert.Contains("SistemYoneticisi", mesaj);

        var dosya = Yaz(new
        {
            istemci = IstemciNesnesi(),
            demoKullanicilar = new[]
            {
                new { kullaniciAdi = "bir.kisi", ad = "A", soyad = "B", unvan = (string?)null, tur = "AkademikPersonel",
                      roller = new[] { "SistemYoneticisi" }, bolum = (string?)null, personelNo = (string?)null },
            },
        });
        Assert.Contains("demoKullanicilar[0].roller", Assert.Throws<InvalidOperationException>(() => TekSifreIstemciOkuyucu.Oku(dosya)).Message);
    }

    [Fact]
    public void Gizli_istemcide_sir_zorunlu_acik_istemcide_yasak()
    {
        Assert.Contains("istemci.sir", HataIleOku(i => i["sir"] = null));
        Assert.Contains("istemci.sir", HataIleOku(i => i["sir"] = "kisa"));
        Assert.Contains("istemci.sir", HataIleOku(i => i["tur"] = "acik"));
    }

    [Fact]
    public void Bilinmeyen_tur_ve_kapsam_reddedilir()
    {
        Assert.Contains("istemci.tur", HataIleOku(i => i["tur"] = "baska"));
        Assert.Contains("istemci.kapsamlar", HataIleOku(i => i["kapsamlar"] = "openid notlar.oku"));
        Assert.Contains("istemci.kapsamlar", HataIleOku(i => i["kapsamlar"] = "profile"));
    }

    [Fact]
    public void Gecersiz_JSON_ve_olmayan_dosya_dosya_adiyla_bildirilir()
    {
        var bozuk = Path.Combine(_klasor, "bozuk.json");
        File.WriteAllText(bozuk, "{ bu json degil");
        Assert.Contains(bozuk, Assert.Throws<InvalidOperationException>(() => TekSifreIstemciOkuyucu.Oku(bozuk)).Message);

        var yok = Path.Combine(_klasor, "yok.json");
        Assert.Contains(yok, Assert.Throws<InvalidOperationException>(() => TekSifreIstemciOkuyucu.Oku(yok)).Message);
    }

    [Fact]
    public void Demo_kullanicinin_bilinmeyen_rolu_acilista_reddedilir()
    {
        var dosya = Yaz(new { istemci = IstemciNesnesi(), demoKullanicilar = DemoKullanicilar() });   // yeniRoller yok

        var hata = Assert.Throws<InvalidOperationException>(() =>
            TekSifreYapilandirmasi.Oku(new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["TekSifreUyum:Etkin"] = "true",
                ["TekSifreUyum:IstemciDosyalari:0"] = dosya,
            }).Build(), new SahteOrtam("Development"), []));

        Assert.Contains("OrnekYoneticisi", hata.Message);
    }

    [Fact]
    public void Ayni_clientId_iki_dosyada_reddedilir()
    {
        var bir = VarsayilanDosya();
        var iki = VarsayilanDosya();

        var hata = Assert.Throws<InvalidOperationException>(() =>
            TekSifreYapilandirmasi.Oku(new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["TekSifreUyum:Etkin"] = "true",
                ["TekSifreUyum:IstemciDosyalari:0"] = bir,
                ["TekSifreUyum:IstemciDosyalari:1"] = iki,
            }).Build(), new SahteOrtam("Development"), []));

        Assert.Contains(IstemciKimligi, hata.Message);
    }

    // ---------------------------------------------------------------------------------------------------------
    // İstemci kaydı
    // ---------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task Kayit_gizli_istemci_PKCE_zorunlu_onaysiz_ve_kaynak_isaretli()
    {
        var fabrika = UyumFabrikasi();
        await using var scope = fabrika.Services.CreateAsyncScope();
        var manager = scope.ServiceProvider.GetRequiredService<IOpenIddictApplicationManager>();
        var uygulama = (await manager.FindByClientIdAsync(IstemciKimligi))!;

        Assert.Equal(ClientTypes.Confidential, await manager.GetClientTypeAsync(uygulama));
        Assert.Equal(ConsentTypes.Implicit, await manager.GetConsentTypeAsync(uygulama));
        Assert.True(await manager.HasRequirementAsync(uygulama, Requirements.Features.ProofKeyForCodeExchange));
        Assert.Equal(Donus, Assert.Single(await manager.GetRedirectUrisAsync(uygulama)));
        Assert.Equal(CikisDonus, Assert.Single(await manager.GetPostLogoutRedirectUrisAsync(uygulama)));
        Assert.True(await manager.HasPermissionAsync(uygulama, Permissions.Prefixes.Scope + "kurum"));
        Assert.True(await manager.HasPermissionAsync(uygulama, Permissions.Scopes.Roles));
        Assert.False(await manager.HasPermissionAsync(uygulama, Permissions.GrantTypes.ClientCredentials));
        Assert.False(await manager.HasPermissionAsync(uygulama, Permissions.GrantTypes.Implicit));

        var ozellikler = await manager.GetPropertiesAsync(uygulama);
        Assert.Equal("teksifre-istemci", ozellikler["kaynak"].GetString());
        Assert.Equal("Fakülte otomasyonları", ozellikler[Istemciler.GrupOzelligi].GetString());
        Assert.Equal(BackChannelAdresi, ozellikler[Istemciler.BackChannelLogoutUriOzelligi].GetString());
        Assert.Equal(["AkademikPersonel", "OrnekYoneticisi"], ozellikler[Istemciler.IzinliRollerOzelligi].EnumerateArray().Select(e => e.GetString()));

        // Sır düz metin saklanmaz.
        var hepsi = string.Join("|", (await fabrika.TabloAsync("OpenIddictApplications")).SelectMany(s => s));
        Assert.DoesNotContain(_istemciSirri, hepsi);
    }

    [Fact]
    public async Task Acik_istemci_sirsiz_public_ve_PKCE_zorunlu_kaydedilir()
    {
        var dosya = Yaz(new { istemci = IstemciNesnesi("acik-uygulama", "acik") });
        var fabrika = Fabrika([dosya]);
        await using var scope = fabrika.Services.CreateAsyncScope();
        var manager = scope.ServiceProvider.GetRequiredService<IOpenIddictApplicationManager>();
        var uygulama = (await manager.FindByClientIdAsync("acik-uygulama"))!;

        Assert.Equal(ClientTypes.Public, await manager.GetClientTypeAsync(uygulama));
        Assert.True(await manager.HasRequirementAsync(uygulama, Requirements.Features.ProofKeyForCodeExchange));
        Assert.False(await manager.ValidateClientSecretAsync(uygulama, _istemciSirri));
    }

    [Fact]
    public async Task Ayni_dosya_iki_kez_okunsa_tek_istemci_kalir_ve_sir_degismeden_calisir()
    {
        var dosya = VarsayilanDosya();
        var fabrika = Fabrika([dosya]);
        Assert.Equal(1, await IstemciSayisiAsync(fabrika, IstemciKimligi));

        var yapilandirma = TekSifreYapilandirmasi.Oku(
            new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["TekSifreUyum:Etkin"] = "true",
                ["TekSifreUyum:IstemciDosyalari:0"] = dosya,
            }).Build(), new SahteOrtam("Testing"), []);
        var baslatici = new TekSifreBaslangici(yapilandirma, fabrika.Services,
            fabrika.Services.GetRequiredService<IConfiguration>(), NullLogger<TekSifreBaslangici>.Instance);
        await baslatici.StartAsync(CancellationToken.None);
        await baslatici.StartAsync(CancellationToken.None);

        Assert.Equal(1, await IstemciSayisiAsync(fabrika, IstemciKimligi));
        var client = await GirisYapmisAsync(fabrika, "akademik1");
        Assert.Equal(JsonValueKind.String, (await TokenAlAsync(client)).GetProperty("id_token").ValueKind);
    }

    [Fact]
    public async Task Dosyadan_cikarilan_istemci_silinmez()
    {
        var fabrika = UyumFabrikasi();
        var ikinci = VarsayilanDosya("ikinci-uygulama");
        var yapilandirma = TekSifreYapilandirmasi.Oku(
            new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["TekSifreUyum:Etkin"] = "true",
                ["TekSifreUyum:IstemciDosyalari:0"] = ikinci,
            }).Build(), new SahteOrtam("Testing"), []);

        await new TekSifreBaslangici(yapilandirma, fabrika.Services, fabrika.Services.GetRequiredService<IConfiguration>(),
            NullLogger<TekSifreBaslangici>.Instance).StartAsync(CancellationToken.None);

        Assert.Equal(1, await IstemciSayisiAsync(fabrika, IstemciKimligi));
        Assert.Equal(1, await IstemciSayisiAsync(fabrika, "ikinci-uygulama"));
    }

    [Fact]
    public async Task Baska_kaynaktan_gelen_istemcinin_ustune_yazilmaz()
    {
        var dosya = VarsayilanDosya("demo-obis");
        var fabrika = Fabrika(uyum: false);
        await OidcYardimcisi.DemoObisKaydetAsync(fabrika);
        var yapilandirma = TekSifreYapilandirmasi.Oku(
            new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["TekSifreUyum:Etkin"] = "true",
                ["TekSifreUyum:IstemciDosyalari:0"] = dosya,
            }).Build(), new SahteOrtam("Testing"), []);

        var hata = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            new TekSifreBaslangici(yapilandirma, fabrika.Services, fabrika.Services.GetRequiredService<IConfiguration>(),
                NullLogger<TekSifreBaslangici>.Instance).StartAsync(CancellationToken.None));

        Assert.Contains("demo-obis", hata.Message);
    }

    // ---------------------------------------------------------------------------------------------------------
    // Roller
    // ---------------------------------------------------------------------------------------------------------

    [Theory]
    [InlineData(new[] { "ogrenci" }, new[] { "Ogrenci" })]
    [InlineData(new[] { "akademisyen" }, new[] { "AkademikPersonel" })]
    [InlineData(new[] { "personel" }, new[] { "IdariPersonel" })]
    [InlineData(new[] { "akademisyen", "bolum_baskani" }, new[] { "AkademikPersonel", "BolumBaskani" })]
    [InlineData(new[] { "personel", "bolum_sekreteri" }, new[] { "IdariPersonel" })]
    [InlineData(new[] { "personel", "fakulte_sekreteri" }, new[] { "IdariPersonel" })]
    [InlineData(new[] { "akademisyen", "danisman", "cap_yandal_koordinatoru" }, new[] { "AkademikPersonel" })]
    [InlineData(new[] { "akademisyen", "intibak_komisyonu", "staj_komisyonu", "mezuniyet_komisyonu", "bolum_kurulu_uyesi", "mudek_komisyonu", "etik_kurul_uyesi" },
        new[] { "AkademikPersonel" })]
    [InlineData(new[] { "personel", "iskur_sorumlusu" }, new[] { "IdariPersonel" })]
    public void Rol_eslemesi_yalnizca_tur_ve_BolumBaskani_verir_komisyon_ve_kurul_rolleri_sizmaz(string[] katalog, string[] beklenen)
    {
        Assert.Equal(beklenen, TekSifreRolleri.Hesapla(katalog, []));
    }

    [Fact]
    public void Katalog_disi_TekSifre_rolleri_kullanici_claimlerinden_gelir_ve_yinelenmez()
    {
        var roller = TekSifreRolleri.Hesapla(["akademisyen"],
        [
            new(TekSifreRolleri.RolClaimi, "OrnekYoneticisi"),
            new(TekSifreRolleri.RolClaimi, "OrnekYoneticisi"),
            new("baska_claim", "Sizmamali"),
        ]);

        Assert.Equal(["AkademikPersonel", "OrnekYoneticisi"], roller);
        Assert.Equal("AkademikPersonel", TekSifreRolleri.KullaniciTuru(roller));
        Assert.Null(TekSifreRolleri.KullaniciTuru(["SistemYoneticisi"]));
    }

    [Fact]
    public void Her_Selcuk_rolu_icin_TekSifre_cikisi_yalnizca_izinli_kume_icindedir()
    {
        var izinli = new[] { "Ogrenci", "AkademikPersonel", "IdariPersonel", "BolumBaskani" };

        // Katalogun tamamı bir kullanıcıda toplansa bile kümenin dışına çıkılmaz.
        var roller = TekSifreRolleri.Hesapla(Roller.Tumu, []);

        Assert.All(roller, r => Assert.Contains(r, izinli));
    }

    [Theory]
    [InlineData("Ali Can Yılmaz", "Ali Can", "Yılmaz")]
    [InlineData("Ayşe Demir", "Ayşe", "Demir")]
    [InlineData("Madonna", "Madonna", null)]
    [InlineData("  Ali   Veli  ", "Ali", "Veli")]
    [InlineData("", "", null)]
    public void Ad_soyad_son_sozcuge_gore_bolunur(string adSoyad, string ad, string? soyad)
    {
        Assert.Equal((ad, soyad), TekSifreRolleri.AdiBol(adSoyad));
    }

    [Theory]
    [InlineData("Bilgisayar Mühendisliği Bölümü", "Bilgisayar Mühendisliği")]
    [InlineData("Bilgisayar Mühendisliği", "Bilgisayar Mühendisliği")]
    [InlineData(null, null)]
    [InlineData("  ", null)]
    public void Bolum_adinin_sonundaki_Bolumu_atilir(string? bolum, string? beklenen)
    {
        Assert.Equal(beklenen, TekSifreRolleri.BolumAdi(bolum));
    }

    // ---------------------------------------------------------------------------------------------------------
    // Demo kullanıcılar
    // ---------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task DemoParola_varsa_yerlesik_ve_dosyadaki_demo_kullanicilar_dogru_rollerle_olusur()
    {
        var fabrika = UyumFabrikasi();
        await using var scope = fabrika.Services.CreateAsyncScope();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();

        async Task<string[]> RollerAsync(string kullaniciAdi)
        {
            var k = (await userManager.FindByNameAsync(kullaniciAdi))!;
            return [.. TekSifreRolleri.Hesapla(await userManager.GetRolesAsync(k), await userManager.GetClaimsAsync(k))];
        }

        Assert.Equal(["SistemYoneticisi"], await RollerAsync("yonetici"));
        Assert.Equal(["Ogrenci"], await RollerAsync("231101001"));
        Assert.Equal(["Ogrenci"], await RollerAsync("231101002"));
        Assert.Equal(["AkademikPersonel"], await RollerAsync("akademik1"));
        Assert.Equal(["IdariPersonel"], await RollerAsync("idari1"));
        Assert.Equal(["AkademikPersonel", "BolumBaskani"], await RollerAsync("baskan1"));
        Assert.Equal(["AkademikPersonel", "OrnekYoneticisi"], await RollerAsync("ornek.yonetici"));

        var baskan = (await userManager.FindByNameAsync("baskan1"))!;
        Assert.Equal("Bilgisayar Mühendisliği", baskan.Bolum);
        Assert.NotNull(baskan.Fakulte);
        Assert.Empty(await userManager.GetRolesAsync((await userManager.FindByNameAsync("yonetici"))!));
        Assert.Equal("Bilgisayar Mühendisliği", (await userManager.FindByNameAsync("ornek.yonetici"))!.Bolum);

        // Parola gerçekten user-secrets benzeri ayardaki değer.
        Assert.True(await userManager.CheckPasswordAsync(baskan, _demoParola));
    }

    [Fact]
    public async Task DemoParola_yoksa_demo_kullanicilar_olusmaz_ama_istemci_kaydedilir()
    {
        var fabrika = Fabrika([VarsayilanDosya()], demoParola: false);
        await using var scope = fabrika.Services.CreateAsyncScope();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();

        foreach (var ad in TekSifreBaslangici.YerlesikKullaniciAdlari.Append("ornek.yonetici"))
        {
            Assert.Null(await userManager.FindByNameAsync(ad));
        }

        Assert.Equal(1, await IstemciSayisiAsync(fabrika, IstemciKimligi));
    }

    [Fact]
    public async Task Var_olan_kullaniciya_ve_parolasina_dokunulmaz()
    {
        var fabrika = UyumFabrikasi();
        await using var scope = fabrika.Services.CreateAsyncScope();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var kullanici = (await userManager.FindByNameAsync("akademik1"))!;
        var yeniParola = $"Bb2{Guid.NewGuid():N}";
        await userManager.RemovePasswordAsync(kullanici);
        await userManager.AddPasswordAsync(kullanici, yeniParola);

        var yapilandirma = TekSifreYapilandirmasi.Oku(
            new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["TekSifreUyum:Etkin"] = "true",
                ["TekSifreUyum:IstemciDosyalari:0"] = VarsayilanDosya(),
            }).Build(), new SahteOrtam("Testing"), []);
        await new TekSifreBaslangici(yapilandirma, fabrika.Services, fabrika.Services.GetRequiredService<IConfiguration>(),
            NullLogger<TekSifreBaslangici>.Instance).StartAsync(CancellationToken.None);

        var sonra = (await userManager.FindByNameAsync("akademik1"))!;
        Assert.True(await userManager.CheckPasswordAsync(sonra, yeniParola));
        Assert.False(await userManager.CheckPasswordAsync(sonra, _demoParola));
    }

    [Fact]
    public async Task Mevcut_gosterim_hesaplari_ve_test_kullanicilari_demo_kullanicilarla_karismaz()
    {
        var ad = TekSifreBaslangici.YerlesikKullaniciAdlari;

        Assert.Empty(ad.Intersect(BaslangicVerisi.TestKullanicilari.Select(t => t.KullaniciAdi)));
        Assert.Empty(ad.Intersect(BaslangicVerisi.GosterimHesaplari));
        await Task.CompletedTask;
    }

    // ---------------------------------------------------------------------------------------------------------
    // /giris sayfa sözleşmesi
    // ---------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task Oturumsuz_authorize_tam_olarak_giris_sayfasina_yonlenir()
    {
        var fabrika = UyumFabrikasi();
        var client = fabrika.HttpsIstemcisi();

        var yanit = await client.GetAsync(OidcYardimcisi.AuthorizeAdresi(OidcYardimcisi.Pkce.Yeni(), IstemciKimligi, Donus, Kapsam));

        Assert.Equal(HttpStatusCode.Redirect, yanit.StatusCode);
        Assert.Equal("/giris", YolKismi(yanit.Headers.Location!));
    }

    [Fact]
    public async Task Giris_formu_sozlesmeye_uyar_form_kimligi_alan_adlari_ve_antiforgery()
    {
        var fabrika = UyumFabrikasi();
        var client = fabrika.HttpsIstemcisi();

        var yanit = await client.GetAsync("/giris");
        var html = await yanit.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.OK, yanit.StatusCode);
        Assert.Contains("id=\"girisFormu\"", html);
        Assert.Contains("method=\"post\"", html);
        Assert.Matches("<input[^>]*name=\"UserName\"", html);
        Assert.Matches("<input[^>]*name=\"Password\"", html);
        Assert.Matches("<input[^>]*type=\"password\"", html);
        Assert.Contains("name=\"__RequestVerificationToken\"", html);
        // Mevcut giriş sayfasıyla aynı tasarım: kapı paneli ve başlık.
        Assert.Contains("Giriş yap", html);
        Assert.DoesNotContain("<script>", html);
    }

    [Fact]
    public async Task Giris_basarili_olunca_3xx_ve_oturum_acilir()
    {
        var fabrika = UyumFabrikasi();
        var client = fabrika.HttpsIstemcisi();

        var yanit = await UyumGirisAsync(client, "akademik1");

        Assert.Equal(HttpStatusCode.Redirect, yanit.StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/hesabim")).StatusCode);
    }

    [Fact]
    public async Task Giris_ReturnUrl_ile_authorize_istegine_doner()
    {
        var fabrika = UyumFabrikasi();
        var client = fabrika.HttpsIstemcisi();
        var authorize = OidcYardimcisi.AuthorizeAdresi(OidcYardimcisi.Pkce.Yeni(), IstemciKimligi, Donus, Kapsam);
        var giris = await client.GetAsync(authorize);
        var sayfaAdresi = YolVeSorgu(giris.Headers.Location!);
        var html = await (await client.GetAsync(sayfaAdresi)).Content.ReadAsStringAsync();

        var yanit = await client.PostAsync(sayfaAdresi, new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["UserName"] = "akademik1",
            ["Password"] = _demoParola,
            ["__RequestVerificationToken"] = SelcukIdentityFactory.AntiforgeryTokenAl(html),
            ["ReturnUrl"] = QueryHelpers.ParseQuery(new Uri("https://x" + sayfaAdresi).Query)["ReturnUrl"].ToString(),
        }));

        Assert.Equal(HttpStatusCode.Redirect, yanit.StatusCode);
        Assert.StartsWith("/connect/authorize?", YolVeSorgu(yanit.Headers.Location!));
    }

    [Fact]
    public async Task Yanlis_sifre_ayni_genel_mesajla_200_doner_ve_hesap_kilidi_sayilir()
    {
        var fabrika = UyumFabrikasi();
        var client = fabrika.HttpsIstemcisi();

        var yanit = await UyumGirisAsync(client, "akademik1", "Yanlis1sifre");
        var html = WebUtility.HtmlDecode(await yanit.Content.ReadAsStringAsync());

        Assert.Equal(HttpStatusCode.OK, yanit.StatusCode);
        Assert.Contains(Pages.Account.LoginModel.GenelHataMesaji, html);

        // Var olmayan kullanıcıyla aynı mesaj (hesap var/yok ayırt edilmez).
        var yok = WebUtility.HtmlDecode(await (await UyumGirisAsync(client, "yok.kullanici", "Yanlis1sifre")).Content.ReadAsStringAsync());
        Assert.Contains(Pages.Account.LoginModel.GenelHataMesaji, yok);

        // 5 yanlış denemeden sonra doğru parola bile girmez (kilit).
        for (var i = 0; i < 5; i++)
        {
            await UyumGirisAsync(client, "akademik1", "Yanlis1sifre");
        }

        Assert.Equal(HttpStatusCode.OK, (await UyumGirisAsync(client, "akademik1")).StatusCode);
        var kayitlar = await fabrika.DenetimKayitlariAsync(k => k.Any(x => x.OlayTuru == DenetimOlayi.HesapKilitlendi));
        Assert.Contains(kayitlar, k => k.OlayTuru == DenetimOlayi.GirisBasarisiz);
    }

    [Fact]
    public async Task Bos_alanlar_dogrulama_hatasi_verir()
    {
        var fabrika = UyumFabrikasi();
        var client = fabrika.HttpsIstemcisi();

        var yanit = await SelcukIdentityFactory.FormGonderAsync(client, "/giris", new() { ["UserName"] = "", ["Password"] = "" });

        Assert.Equal(HttpStatusCode.OK, yanit.StatusCode);
        Assert.Contains("Kullanıcı adını veya öğrenci numaranı yaz.", WebUtility.HtmlDecode(await yanit.Content.ReadAsStringAsync()));
    }

    [Fact]
    public async Task Giris_sayfasi_POST_siniri_asilinca_429()
    {
        var fabrika = UyumFabrikasi();
        var client = fabrika.HttpsIstemcisi();

        for (var i = 0; i < Hesap.HizSiniri.VarsayilanDakikadaIstek; i++)
        {
            Assert.NotEqual(HttpStatusCode.TooManyRequests, (await UyumGirisAsync(client, "yok.kullanici", "Yanlis1sifre")).StatusCode);
        }

        Assert.Equal(HttpStatusCode.TooManyRequests, (await UyumGirisAsync(client, "yok.kullanici", "Yanlis1sifre")).StatusCode);
    }

    [Fact]
    public async Task Iki_adim_dogrulamasi_acik_kullanici_giris_dogrulamaya_yonlenir_oradan_mevcut_ekrana()
    {
        var fabrika = UyumFabrikasi();
        await fabrika.IkiAdimAcAsync("akademik1");
        var client = fabrika.HttpsIstemcisi();

        var yanit = await UyumGirisAsync(client, "akademik1");

        Assert.Equal(HttpStatusCode.Redirect, yanit.StatusCode);
        var konum = YolVeSorgu(yanit.Headers.Location!);
        Assert.Equal("/giris/dogrulama", konum.Split('?')[0]);

        var ikinci = await client.GetAsync(konum);
        Assert.Equal(HttpStatusCode.Redirect, ikinci.StatusCode);
        Assert.Equal("/Account/IkiAdim", YolKismi(ikinci.Headers.Location!));
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync(YolVeSorgu(ikinci.Headers.Location!))).StatusCode);

        // İkinci adım tamamlanana kadar oturum açık değil.
        Assert.NotEqual(HttpStatusCode.OK, (await client.GetAsync("/hesabim")).StatusCode);
    }

    // ---------------------------------------------------------------------------------------------------------
    // /hesabim ve /cikis
    // ---------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task Hesabim_oturum_yokken_200_degil_oturum_varken_200_ve_cikis_formu_icerir()
    {
        var fabrika = UyumFabrikasi();
        var client = fabrika.HttpsIstemcisi();

        var oturumsuz = await client.GetAsync("/hesabim");
        Assert.NotEqual(HttpStatusCode.OK, oturumsuz.StatusCode);
        Assert.Equal(HttpStatusCode.Redirect, oturumsuz.StatusCode);
        Assert.Equal("/giris", YolKismi(oturumsuz.Headers.Location!));

        await UyumGirisAsync(client, "akademik1");
        var oturumlu = await client.GetAsync("/hesabim");
        var html = await oturumlu.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.OK, oturumlu.StatusCode);
        Assert.Matches("<form[^>]*method=\"post\"[^>]*action=\"/cikis\"|<form[^>]*action=\"/cikis\"[^>]*method=\"post\"", html);
        Assert.Contains("name=\"__RequestVerificationToken\"", html);
        Assert.Equal("no-store", oturumlu.Headers.CacheControl?.ToString());
    }

    [Fact]
    public async Task Cikis_POST_oturumu_kapatir_3xx_doner_ve_antiforgery_ister()
    {
        var fabrika = UyumFabrikasi();
        var client = await GirisYapmisAsync(fabrika, "akademik1");
        var html = await (await client.GetAsync("/hesabim")).Content.ReadAsStringAsync();

        // Antiforgery belirteci olmadan çıkış yapılmaz.
        var belirtecsiz = await client.PostAsync("/cikis", new FormUrlEncodedContent([]));
        Assert.Equal(HttpStatusCode.BadRequest, belirtecsiz.StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/hesabim")).StatusCode);

        var yanit = await client.PostAsync("/cikis", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = SelcukIdentityFactory.AntiforgeryTokenAl(html),
        }));

        Assert.Equal(HttpStatusCode.Redirect, yanit.StatusCode);
        Assert.NotEqual(HttpStatusCode.OK, (await client.GetAsync("/hesabim")).StatusCode);
        var kayitlar = await fabrika.DenetimKayitlariAsync(k => k.Any(x => x.OlayTuru == DenetimOlayi.Cikis));
        Assert.Contains(kayitlar, k => k.OlayTuru == DenetimOlayi.Cikis);
    }

    [Fact]
    public async Task Cikis_GET_oturumu_kapatmaz()
    {
        var fabrika = UyumFabrikasi();
        var client = await GirisYapmisAsync(fabrika, "akademik1");

        var yanit = await client.GetAsync("/cikis");

        Assert.Equal(HttpStatusCode.Redirect, yanit.StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/hesabim")).StatusCode);
    }

    [Fact]
    public async Task Cikis_oturumdaki_istemciye_logout_token_gonderir_ve_token_sozlesmeye_uyar()
    {
        var fabrika = UyumFabrikasi();
        var client = await GirisYapmisAsync(fabrika, "akademik1");
        var token = await TokenAlAsync(client);
        var sid = OidcYardimcisi.JwtGovdesi(token.GetProperty("id_token").GetString()!).GetProperty("sid").GetString()!;
        var html = await (await client.GetAsync("/hesabim")).Content.ReadAsStringAsync();

        var yanit = await client.PostAsync("/cikis", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = SelcukIdentityFactory.AntiforgeryTokenAl(html),
        }));
        Assert.Equal(HttpStatusCode.Redirect, yanit.StatusCode);

        var istek = Assert.Single(fabrika.BackChannel.Istekler);
        Assert.Equal(new Uri(BackChannelAdresi), istek.Adres);
        Assert.Equal("application/x-www-form-urlencoded", istek.IcerikTuru);
        var logoutToken = istek.Form["logout_token"];

        // Sözleşme: RS256 + kid (JWKS'te), typ logout+jwt, iss, aud=client_id, exp, iat gelecekte değil, jti, events,
        // nonce yok, sid veya sub.
        var kesif = JsonDocument.Parse(await client.GetStringAsync("/.well-known/openid-configuration")).RootElement;
        var jwks = new JsonWebKeySet(await client.GetStringAsync(kesif.GetProperty("jwks_uri").GetString()!));
        var jwt = new JsonWebToken(logoutToken);
        Assert.Equal("RS256", jwt.Alg);
        Assert.False(string.IsNullOrEmpty(jwt.Kid));
        Assert.Contains(jwks.Keys, k => k.Kid == jwt.Kid);
        Assert.Equal("logout+jwt", jwt.Typ);

        var sonuc = await new JsonWebTokenHandler().ValidateTokenAsync(logoutToken, new TokenValidationParameters
        {
            ValidIssuer = kesif.GetProperty("issuer").GetString(),
            ValidAudience = IstemciKimligi,
            IssuerSigningKeys = jwks.GetSigningKeys(),
            ValidAlgorithms = [SecurityAlgorithms.RsaSha256],
            RequireExpirationTime = true,
        });
        Assert.True(sonuc.IsValid, sonuc.Exception?.Message);

        var govde = OidcYardimcisi.JwtGovdesi(logoutToken);
        Assert.False(govde.TryGetProperty("nonce", out _));
        Assert.False(string.IsNullOrEmpty(govde.GetProperty("jti").GetString()));
        Assert.True(govde.TryGetProperty("exp", out _));
        Assert.True(DateTimeOffset.FromUnixTimeSeconds(govde.GetProperty("iat").GetInt64()) <= DateTimeOffset.UtcNow.AddSeconds(5));
        Assert.True(govde.GetProperty("events").TryGetProperty("http://schemas.openid.net/event/backchannel-logout", out var olay));
        Assert.Equal(JsonValueKind.Object, olay.ValueKind);
        Assert.Equal(sid, govde.GetProperty("sid").GetString());
        Assert.False(string.IsNullOrEmpty(govde.GetProperty("sub").GetString()));
        Assert.Equal(IstemciKimligi, govde.GetProperty("aud").GetString());
    }

    [Fact]
    public async Task Cikis_baska_otomasyonlarin_oturumlarini_da_kapatir()
    {
        var fabrika = UyumFabrikasi();
        var client = await GirisYapmisAsync(fabrika, "akademik1");
        var idToken = (await TokenAlAsync(client)).GetProperty("id_token").GetString()!;
        var sid = OidcYardimcisi.JwtGovdesi(idToken).GetProperty("sid").GetString()!;
        var kullanici = await fabrika.KullaniciAsync("akademik1");
        await fabrika.IstemciOturumuEkleAsync(sid, kullanici.Id, "demo-obis");
        await OidcYardimcisi.DemoObisKaydetAsync(fabrika);
        await using (var scope = fabrika.Services.CreateAsyncScope())
        {
            // demo-obis'in back-channel adresi https; iki istemci de bildirim almalı.
            Assert.NotNull(await scope.ServiceProvider.GetRequiredService<IOpenIddictApplicationManager>().FindByClientIdAsync("demo-obis"));
        }

        var html = await (await client.GetAsync("/hesabim")).Content.ReadAsStringAsync();
        await client.PostAsync("/cikis", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = SelcukIdentityFactory.AntiforgeryTokenAl(html),
        }));

        Assert.Contains(fabrika.BackChannel.Istekler, i => i.Adres == new Uri(BackChannelAdresi));
        Assert.Contains(fabrika.BackChannel.Istekler, i => i.Adres.Host == "localhost" && i.Adres.AbsolutePath.EndsWith("/signout-backchannel"));
        Assert.All(await fabrika.IstemciOturumlariAsync(kullanici.Id), o => Assert.NotNull(o.KapanmaZamani));
    }

    // ---------------------------------------------------------------------------------------------------------
    // authorize: onay, 403, tanı metinleri, form_post
    // ---------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task Onay_ekrani_yok_kod_dogrudan_http_localhost_donus_adresine_verilir()
    {
        var fabrika = UyumFabrikasi();
        var client = await GirisYapmisAsync(fabrika, "akademik1");

        var yanit = await client.GetAsync(OidcYardimcisi.AuthorizeAdresi(OidcYardimcisi.Pkce.Yeni(), IstemciKimligi, Donus, Kapsam));

        Assert.Equal(HttpStatusCode.Redirect, yanit.StatusCode);
        Assert.StartsWith(Donus + "?code=", yanit.Headers.Location!.OriginalString);
        Assert.Contains("state=durum-123", yanit.Headers.Location.OriginalString);
    }

    [Fact]
    public async Task Izinsiz_kullanici_icin_authorize_kendi_kaynagimizda_403_ve_erisim_yok_ekrani_verir()
    {
        var fabrika = UyumFabrikasi();
        var client = await GirisYapmisAsync(fabrika, "231101001");

        var yanit = await client.GetAsync(OidcYardimcisi.AuthorizeAdresi(OidcYardimcisi.Pkce.Yeni(), IstemciKimligi, Donus, Kapsam));
        var html = await yanit.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.Forbidden, yanit.StatusCode);
        Assert.Null(yanit.Headers.Location);
        Assert.Contains("Erişim reddedildi", WebUtility.HtmlDecode(html));
        Assert.DoesNotContain("code=", html);
        var kayitlar = await fabrika.DenetimKayitlariAsync(k => k.Any(x => x.OlayTuru == DenetimOlayi.IstemciErisimiReddedildi));
        Assert.Contains(kayitlar, k => k.OlayTuru == DenetimOlayi.IstemciErisimiReddedildi && k.Ayrinti == "uc=authorize");
    }

    [Fact]
    public async Task Izinli_roller_kesisiminde_kullanici_girer_kataloktaki_komisyon_rolu_yetki_vermez()
    {
        // İstemci yalnızca "BolumBaskani" ve "IdariPersonel" ister: danışman/komisyon rolleri sayılmaz.
        var fabrika = UyumFabrikasi(izinli: ["BolumBaskani", "IdariPersonel"]);
        await using (var scope = fabrika.Services.CreateAsyncScope())
        {
            var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            var komisyon = BaslangicVerisi.TestKullanicilari.Single(t => t.KullaniciAdi == "komisyon.test");
            await BaslangicVerisi.TestKullanicisiOlusturAsync(userManager, komisyon, _demoParola, NullLogger.Instance);
        }

        var komisyonClient = fabrika.HttpsIstemcisi();
        Assert.Equal(HttpStatusCode.Redirect, (await UyumGirisAsync(komisyonClient, "komisyon.test")).StatusCode);
        var kapali = await komisyonClient.GetAsync(OidcYardimcisi.AuthorizeAdresi(OidcYardimcisi.Pkce.Yeni(), IstemciKimligi, Donus, Kapsam));
        Assert.Equal(HttpStatusCode.Forbidden, kapali.StatusCode);

        var baskan = await GirisYapmisAsync(fabrika, "baskan1");
        Assert.Equal(HttpStatusCode.Redirect, (await baskan.GetAsync(OidcYardimcisi.AuthorizeAdresi(OidcYardimcisi.Pkce.Yeni(), IstemciKimligi, Donus, Kapsam))).StatusCode);

        var idari = await GirisYapmisAsync(fabrika, "idari1");
        Assert.Equal(HttpStatusCode.Redirect, (await idari.GetAsync(OidcYardimcisi.AuthorizeAdresi(OidcYardimcisi.Pkce.Yeni(), IstemciKimligi, Donus, Kapsam))).StatusCode);
    }

    [Fact]
    public async Task Izinsiz_kullanici_token_uc_noktasindan_da_kod_alamaz()
    {
        // Kod verildikten sonra izin kaldırılırsa token verilmez (mevcut davranış TekSifre istemcisinde de sürer).
        var fabrika = UyumFabrikasi();
        var client = await GirisYapmisAsync(fabrika, "akademik1");
        var pkce = OidcYardimcisi.Pkce.Yeni();
        var code = await OidcYardimcisi.KodAlAsync(client, pkce, IstemciKimligi, Donus, Kapsam);
        await using (var scope = fabrika.Services.CreateAsyncScope())
        {
            var manager = scope.ServiceProvider.GetRequiredService<IOpenIddictApplicationManager>();
            var uygulama = (await manager.FindByClientIdAsync(IstemciKimligi))!;
            var ozellikler = (await manager.GetPropertiesAsync(uygulama)).SetItem(Istemciler.IzinliRollerOzelligi,
                JsonSerializer.SerializeToElement(new[] { "BolumBaskani" }));
            var tanim = new OpenIddictApplicationDescriptor();
            await manager.PopulateAsync(tanim, uygulama);
            tanim.Properties.Clear();
            foreach (var (ad, deger) in ozellikler)
            {
                tanim.Properties[ad] = deger;
            }

            await manager.UpdateAsync(uygulama, tanim);
        }

        var yanit = await client.PostAsync("/connect/token", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            [Parameters.GrantType] = GrantTypes.AuthorizationCode,
            [Parameters.Code] = code,
            [Parameters.RedirectUri] = Donus,
            [Parameters.ClientId] = IstemciKimligi,
            [Parameters.ClientSecret] = _istemciSirri,
            [Parameters.CodeVerifier] = pkce.Verifier,
        }));

        Assert.Equal(HttpStatusCode.BadRequest, yanit.StatusCode);
        Assert.Contains("invalid_grant", await yanit.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Bilinmeyen_istemci_ve_kayitsiz_donus_adresi_okunur_400_verir()
    {
        var fabrika = UyumFabrikasi();
        var client = fabrika.HttpsIstemcisi();

        var bilinmeyen = await client.GetAsync(OidcYardimcisi.AuthorizeAdresi(OidcYardimcisi.Pkce.Yeni(), "yok-boyle", Donus, "openid"));
        var kayitsiz = await client.GetAsync(OidcYardimcisi.AuthorizeAdresi(OidcYardimcisi.Pkce.Yeni(), IstemciKimligi, Adres + "/baska", "openid"));

        Assert.Equal(HttpStatusCode.BadRequest, bilinmeyen.StatusCode);
        Assert.Contains("client_id gecersiz", await bilinmeyen.Content.ReadAsStringAsync());
        Assert.Equal(HttpStatusCode.BadRequest, kayitsiz.StatusCode);
        Assert.Contains("redirect_uri kayitli degil", await kayitsiz.Content.ReadAsStringAsync());
        // Hata istemciye yönlendirilmez.
        Assert.Null(bilinmeyen.Headers.Location);
        Assert.Null(kayitsiz.Headers.Location);
    }

    [Fact]
    public async Task Kayitli_olmayan_localhost_disi_http_adres_hala_reddedilir()
    {
        var fabrika = UyumFabrikasi();
        var client = fabrika.HttpsIstemcisi();

        var yanit = await client.GetAsync(OidcYardimcisi.AuthorizeAdresi(OidcYardimcisi.Pkce.Yeni(), IstemciKimligi, "http://ornek.edu.tr/signin-oidc", "openid"));

        Assert.Equal(HttpStatusCode.BadRequest, yanit.StatusCode);
        Assert.Contains("redirect_uri", await yanit.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Form_post_yanit_kipi_kapali_discovery_ilan_etmez_ve_istek_reddedilir()
    {
        var fabrika = UyumFabrikasi();
        var client = await GirisYapmisAsync(fabrika, "akademik1");

        var kesif = JsonDocument.Parse(await client.GetStringAsync("/.well-known/openid-configuration")).RootElement;
        var kipler = kesif.GetProperty("response_modes_supported").EnumerateArray().Select(e => e.GetString()).ToArray();
        Assert.DoesNotContain("form_post", kipler);
        Assert.Contains("query", kipler);

        var adres = OidcYardimcisi.AuthorizeAdresi(OidcYardimcisi.Pkce.Yeni(), IstemciKimligi, Donus, Kapsam) + "&response_mode=form_post";
        var yanit = await client.GetAsync(adres);
        // Satır içi betikli otomatik form hiç üretilmez (CSP gevşetilmedi); istek ya hata ya da query dönüşüyle sonuçlanır.
        Assert.DoesNotContain("<form", await yanit.Content.ReadAsStringAsync());
        Assert.NotEqual(HttpStatusCode.OK, yanit.StatusCode);
    }

    [Fact]
    public async Task Kurum_kapsami_ilan_edilir_ve_CSP_gevsemez()
    {
        var fabrika = UyumFabrikasi();
        var client = fabrika.HttpsIstemcisi();

        var kesif = JsonDocument.Parse(await client.GetStringAsync("/.well-known/openid-configuration")).RootElement;
        Assert.Contains("kurum", kesif.GetProperty("scopes_supported").EnumerateArray().Select(e => e.GetString()));
        Assert.Contains("roles", kesif.GetProperty("scopes_supported").EnumerateArray().Select(e => e.GetString()));

        var giris = await client.GetAsync("/giris");
        var csp = giris.Headers.GetValues("Content-Security-Policy").Single();
        Assert.Equal(GuvenlikBasliklari.ContentSecurityPolicy, csp);
        Assert.DoesNotContain("unsafe", csp);
    }

    // ---------------------------------------------------------------------------------------------------------
    // Token ve userinfo claim'leri
    // ---------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task Id_token_TekSifre_claimlerini_tasir_baskan_ornegi()
    {
        var fabrika = UyumFabrikasi(izinli: ["AkademikPersonel"]);
        var client = await GirisYapmisAsync(fabrika, "baskan1");

        var token = await TokenAlAsync(client);
        var idToken = OidcYardimcisi.JwtGovdesi(token.GetProperty("id_token").GetString()!);

        var kullanici = await fabrika.KullaniciAsync("baskan1");
        Assert.Equal(kullanici.Id, idToken.GetProperty("sub").GetString());
        Assert.False(string.IsNullOrEmpty(idToken.GetProperty("sid").GetString()));
        Assert.Equal("Hasan Öztürk", idToken.GetProperty("name").GetString());
        Assert.Equal("Hasan", idToken.GetProperty("given_name").GetString());
        Assert.Equal("Öztürk", idToken.GetProperty("family_name").GetString());
        Assert.Equal("baskan1", idToken.GetProperty("preferred_username").GetString());
        Assert.Equal("baskan1@test.local", idToken.GetProperty("email").GetString());
        Assert.Equal(JsonValueKind.True, idToken.GetProperty("email_verified").ValueKind);
        Assert.Equal(["AkademikPersonel", "BolumBaskani"], Dizi(idToken.GetProperty("role")));
        Assert.Equal("AkademikPersonel", idToken.GetProperty("user_type").GetString());
        Assert.Equal("Prof. Dr.", idToken.GetProperty("title").GetString());
        Assert.Equal("9003", idToken.GetProperty("personnel_no").GetString());
        Assert.Equal("Bilgisayar Mühendisliği", idToken.GetProperty("department").GetString());
        Assert.False(idToken.TryGetProperty("student_no", out _));
        // Kurumsal claim'ler (bizim istemcilerimize özgü) TekSifre istemcisine gitmez.
        foreach (var ad in new[] { "fakulte", "bolum", "sicil", "ogrenci_no" })
        {
            Assert.False(idToken.TryGetProperty(ad, out _), $"'{ad}' TekSifre id_token'ında olmamalı.");
        }
    }

    [Fact]
    public async Task Sicili_olmayan_kurumsal_personelde_personnel_no_uydurulmaz_eposta_claimi_gitmez()
    {
        // Fakülte API 2.1.0 sonrası kurumsal personel: sicil claim'i yok, personel_eposta var.
        var fabrika = UyumFabrikasi(izinli: ["AkademikPersonel"]);
        await using (var scope = fabrika.Services.CreateAsyncScope())
        {
            var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            var kullanici = (await userManager.FindByNameAsync("baskan1"))!;
            var siciller = (await userManager.GetClaimsAsync(kullanici)).Where(c => c.Type == "sicil").ToList();
            Assert.True((await userManager.RemoveClaimsAsync(kullanici, siciller)).Succeeded);
            Assert.True((await userManager.AddClaimAsync(kullanici,
                new System.Security.Claims.Claim("personel_eposta", "baskan1@selcuk.edu.tr"))).Succeeded);
        }

        var client = await GirisYapmisAsync(fabrika, "baskan1");
        var token = await TokenAlAsync(client);
        var idToken = OidcYardimcisi.JwtGovdesi(token.GetProperty("id_token").GetString()!);
        var bilgi = await UserInfoAsync(client, token.GetProperty("access_token").GetString()!);

        foreach (var govde in new[] { idToken, bilgi })
        {
            Assert.False(govde.TryGetProperty("personnel_no", out _));
            Assert.False(govde.TryGetProperty("personel_eposta", out _));
            Assert.DoesNotContain("baskan1@selcuk.edu.tr", govde.GetRawText());
        }

        // Diğer TekSifre claim'leri aynı.
        Assert.Equal("AkademikPersonel", idToken.GetProperty("user_type").GetString());
        Assert.Equal("Prof. Dr.", idToken.GetProperty("title").GetString());
    }

    [Fact]
    public async Task Id_token_ogrencide_tek_rol_bile_dizidir_ve_ogrenci_numarasi_gelir()
    {
        var fabrika = UyumFabrikasi(izinli: []);
        var client = await GirisYapmisAsync(fabrika, "231101001");

        var idToken = OidcYardimcisi.JwtGovdesi((await TokenAlAsync(client)).GetProperty("id_token").GetString()!);

        Assert.Equal(["Ogrenci"], Dizi(idToken.GetProperty("role")));
        Assert.Equal("Ogrenci", idToken.GetProperty("user_type").GetString());
        Assert.Equal("231101001", idToken.GetProperty("student_no").GetString());
        Assert.False(idToken.TryGetProperty("personnel_no", out _));
        Assert.False(idToken.TryGetProperty("title", out _));
        Assert.Equal("Bilgisayar Mühendisliği", idToken.GetProperty("department").GetString());
    }

    [Fact]
    public async Task Access_token_kucuk_kalir_profil_claimleri_yalnizca_id_token_ve_userinfo_da()
    {
        var fabrika = UyumFabrikasi(izinli: ["AkademikPersonel"]);
        var client = await GirisYapmisAsync(fabrika, "baskan1");
        var token = await TokenAlAsync(client);

        var erisim = OidcYardimcisi.JwtGovdesi(token.GetProperty("access_token").GetString()!);
        Assert.Equal(["AkademikPersonel", "BolumBaskani"], Dizi(erisim.GetProperty("role")));
        foreach (var ad in new[] { "name", "given_name", "family_name", "email", "department", "title", "personnel_no", "user_type" })
        {
            Assert.False(erisim.TryGetProperty(ad, out _), $"'{ad}' access token'da olmamalı.");
        }

        var bilgi = await UserInfoAsync(client, token.GetProperty("access_token").GetString()!);
        Assert.Equal("Hasan", bilgi.GetProperty("given_name").GetString());
        Assert.Equal("Öztürk", bilgi.GetProperty("family_name").GetString());
        Assert.Equal("baskan1", bilgi.GetProperty("preferred_username").GetString());
        Assert.True(bilgi.GetProperty("email_verified").GetBoolean());
        Assert.Equal(["AkademikPersonel", "BolumBaskani"], Dizi(bilgi.GetProperty("role")));
        Assert.Equal("AkademikPersonel", bilgi.GetProperty("user_type").GetString());
        Assert.Equal("Prof. Dr.", bilgi.GetProperty("title").GetString());
        Assert.Equal("9003", bilgi.GetProperty("personnel_no").GetString());
        Assert.Equal("Bilgisayar Mühendisliği", bilgi.GetProperty("department").GetString());
        foreach (var ad in new[] { "fakulte", "bolum", "sicil", "ogrenci_no" })
        {
            Assert.False(bilgi.TryGetProperty(ad, out _));
        }
    }

    [Fact]
    public async Task Kapsam_verilmeyen_claimler_gelmez()
    {
        var fabrika = UyumFabrikasi(izinli: ["AkademikPersonel"]);
        var client = await GirisYapmisAsync(fabrika, "akademik1");

        var token = await TokenAlAsync(client, "openid roles");
        var idToken = OidcYardimcisi.JwtGovdesi(token.GetProperty("id_token").GetString()!);

        Assert.Equal(["AkademikPersonel"], Dizi(idToken.GetProperty("role")));
        foreach (var ad in new[] { "given_name", "family_name", "email", "email_verified", "user_type", "department", "title", "personnel_no" })
        {
            Assert.False(idToken.TryGetProperty(ad, out _), $"'{ad}' kapsam verilmediği için olmamalı.");
        }
    }

    [Fact]
    public async Task Yonetici_hesabi_yalnizca_SistemYoneticisi_rolu_tasir_ve_uygulama_erisimi_yok()
    {
        var fabrika = UyumFabrikasi(izinli: []);   // herkese açık istemci
        var client = await GirisYapmisAsync(fabrika, "yonetici");

        var idToken = OidcYardimcisi.JwtGovdesi((await TokenAlAsync(client)).GetProperty("id_token").GetString()!);

        Assert.Equal(["SistemYoneticisi"], Dizi(idToken.GetProperty("role")));
        Assert.False(idToken.TryGetProperty("user_type", out _));
    }

    [Fact]
    public async Task Yonetici_izinli_roller_listesine_bagli_uygulamaya_giremez()
    {
        var fabrika = UyumFabrikasi();   // izinli: AkademikPersonel, OrnekYoneticisi
        var client = await GirisYapmisAsync(fabrika, "yonetici");

        var yanit = await client.GetAsync(OidcYardimcisi.AuthorizeAdresi(OidcYardimcisi.Pkce.Yeni(), IstemciKimligi, Donus, Kapsam));

        Assert.Equal(HttpStatusCode.Forbidden, yanit.StatusCode);
    }

    [Fact]
    public async Task Baska_istemcilerin_token_icerigi_uyum_modunda_da_degismez()
    {
        var fabrika = UyumFabrikasi();
        var secret = await OidcYardimcisi.DemoObisKaydetAsync(fabrika);
        var client = await GirisYapmisAsync(fabrika, "231101001");

        var token = await OidcYardimcisi.TokenAlAsync(client, secret);
        var idToken = OidcYardimcisi.JwtGovdesi(token.GetProperty("id_token").GetString()!);

        Assert.Equal("ogrenci", idToken.GetProperty("role").GetString());
        Assert.Equal("Teknoloji Fakültesi", idToken.GetProperty("fakulte").GetString());
        foreach (var ad in new[] { "given_name", "family_name", "user_type", "department", "email_verified" })
        {
            Assert.False(idToken.TryGetProperty(ad, out _), $"'{ad}' kendi istemcimizde olmamalı.");
        }
    }

    // ---------------------------------------------------------------------------------------------------------
    // end_session, Uygulamalarım, bölüm yönetimi
    // ---------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task EndSession_id_token_hint_ile_onaysiz_cikar_ve_kayitli_adrese_doner()
    {
        var fabrika = UyumFabrikasi();
        var client = await GirisYapmisAsync(fabrika, "akademik1");
        var idToken = (await TokenAlAsync(client)).GetProperty("id_token").GetString()!;

        var adres = QueryHelpers.AddQueryString("/connect/logout", new Dictionary<string, string?>
        {
            ["id_token_hint"] = idToken,
            ["post_logout_redirect_uri"] = CikisDonus,
            ["state"] = "cikis-1",
        });
        var yanit = await client.GetAsync(adres);

        Assert.Equal(HttpStatusCode.Redirect, yanit.StatusCode);
        Assert.StartsWith(CikisDonus + "?state=cikis-1", yanit.Headers.Location!.OriginalString);
        Assert.NotEqual(HttpStatusCode.OK, (await client.GetAsync("/hesabim")).StatusCode);
        Assert.Single(fabrika.BackChannel.Istekler);
    }

    [Fact]
    public async Task EndSession_baska_kullanicinin_oturumunu_hint_ile_kapatmaz_onay_sayfasi_gosterilir()
    {
        var fabrika = UyumFabrikasi();
        var akademik = await GirisYapmisAsync(fabrika, "akademik1");
        var idToken = (await TokenAlAsync(akademik)).GetProperty("id_token").GetString()!;
        var baskan = await GirisYapmisAsync(fabrika, "baskan1");

        var yanit = await baskan.GetAsync(QueryHelpers.AddQueryString("/connect/logout", new Dictionary<string, string?>
        {
            ["id_token_hint"] = idToken,
            ["post_logout_redirect_uri"] = CikisDonus,
        }));

        Assert.Equal(HttpStatusCode.OK, yanit.StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await baskan.GetAsync("/hesabim")).StatusCode);
    }

    [Fact]
    public async Task EndSession_hintsiz_istek_onay_sayfasini_gosterir_form_kimligi_cikisOnayFormu()
    {
        var fabrika = UyumFabrikasi();
        var client = await GirisYapmisAsync(fabrika, "akademik1");

        var yanit = await client.GetAsync("/connect/logout");
        var html = await yanit.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.OK, yanit.StatusCode);
        Assert.Contains("id=\"cikisOnayFormu\"", html);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/hesabim")).StatusCode);
    }

    [Fact]
    public async Task Kapaliyken_cikis_onay_sayfasinda_form_kimligi_yok_ve_hint_onay_sorar()
    {
        var fabrika = Fabrika(uyum: false);
        var secret = await OidcYardimcisi.DemoObisKaydetAsync(fabrika);
        var (kullanici, sifre) = await fabrika.KullaniciOlusturAsync("ogrenci");
        var client = fabrika.HttpsIstemcisi();
        await SelcukIdentityFactory.GirisYapAsync(client, kullanici, sifre);
        var idToken = (await OidcYardimcisi.TokenAlAsync(client, secret)).GetProperty("id_token").GetString()!;

        var yanit = await client.GetAsync(QueryHelpers.AddQueryString("/connect/logout", new Dictionary<string, string?>
        {
            ["id_token_hint"] = idToken,
            ["post_logout_redirect_uri"] = "https://localhost:5101/signout-callback-oidc",
        }));

        Assert.Equal(HttpStatusCode.OK, yanit.StatusCode);
        Assert.DoesNotContain("cikisOnayFormu", await yanit.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Uygulamalarim_TekSifre_istemcisini_Fakulte_otomasyonlari_grubunda_yalniz_izinli_kullaniciya_gosterir()
    {
        var fabrika = UyumFabrikasi();
        var akademik = await GirisYapmisAsync(fabrika, "akademik1");
        var ogrenci = await GirisYapmisAsync(fabrika, "231101001");

        var akademikHtml = WebUtility.HtmlDecode(await akademik.GetStringAsync("/"));
        var ogrenciHtml = WebUtility.HtmlDecode(await ogrenci.GetStringAsync("/"));

        Assert.Contains("Fakülte otomasyonları", akademikHtml);
        Assert.Contains("Örnek Uygulama", akademikHtml);
        Assert.Contains("Deneme uygulaması.", akademikHtml);
        Assert.Contains(Adres, akademikHtml);
        Assert.DoesNotContain("Örnek Uygulama", ogrenciHtml);
        Assert.DoesNotContain("Fakülte otomasyonları", ogrenciHtml);
        // Temsili ekran notu yalnızca bizim otomasyon kartlarında çıkar.
        Assert.DoesNotContain("Bölüm otomasyonları temsili ekranlardan oluşur", akademikHtml);
    }

    [Fact]
    public async Task Baskan1_bolum_yonetimine_girebilir()
    {
        var fabrika = UyumFabrikasi();
        var client = await GirisYapmisAsync(fabrika, "baskan1");

        var yanit = await client.GetAsync("/Yonetim/Bolum");
        var html = WebUtility.HtmlDecode(await yanit.Content.ReadAsStringAsync());

        Assert.Equal(HttpStatusCode.OK, yanit.StatusCode);
        Assert.Contains("Bölüm yönetimi: Bilgisayar Mühendisliği", html);

        var ogrenci = await GirisYapmisAsync(fabrika, "231101001");
        var ogrenciYanit = await ogrenci.GetAsync("/Yonetim/Bolum");
        Assert.NotEqual("Bölüm yönetimi: Bilgisayar Mühendisliği",
            Regex.Match(WebUtility.HtmlDecode(await ogrenciYanit.Content.ReadAsStringAsync()), "Bölüm yönetimi: [^<]+").Value);
    }

    [Fact]
    public async Task Refresh_token_TekSifre_istemcisinde_de_TekSifre_claimlerini_korur()
    {
        var fabrika = UyumFabrikasi();
        var client = await GirisYapmisAsync(fabrika, "baskan1");
        var pkce = OidcYardimcisi.Pkce.Yeni();
        var kapsam = Kapsam + " offline_access";
        var code = await OidcYardimcisi.KodAlAsync(client, pkce, IstemciKimligi, Donus, kapsam);
        var ilk = await client.PostAsync("/connect/token", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            [Parameters.GrantType] = GrantTypes.AuthorizationCode,
            [Parameters.Code] = code,
            [Parameters.RedirectUri] = Donus,
            [Parameters.ClientId] = IstemciKimligi,
            [Parameters.ClientSecret] = _istemciSirri,
            [Parameters.CodeVerifier] = pkce.Verifier,
        }));
        var ilkJson = JsonDocument.Parse(await ilk.Content.ReadAsStringAsync()).RootElement;

        var yenile = await client.PostAsync("/connect/token", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            [Parameters.GrantType] = GrantTypes.RefreshToken,
            [Parameters.RefreshToken] = ilkJson.GetProperty("refresh_token").GetString()!,
            [Parameters.ClientId] = IstemciKimligi,
            [Parameters.ClientSecret] = _istemciSirri,
        }));

        Assert.Equal(HttpStatusCode.OK, yenile.StatusCode);
        var yeni = JsonDocument.Parse(await yenile.Content.ReadAsStringAsync()).RootElement;
        var idToken = OidcYardimcisi.JwtGovdesi(yeni.GetProperty("id_token").GetString()!);
        Assert.Equal(["AkademikPersonel", "BolumBaskani"], Dizi(idToken.GetProperty("role")));
        Assert.Equal("Bilgisayar Mühendisliği", idToken.GetProperty("department").GetString());
    }
}
