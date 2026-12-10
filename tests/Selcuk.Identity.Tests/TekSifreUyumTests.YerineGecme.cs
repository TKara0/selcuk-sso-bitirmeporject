using System.Net;
using System.Security.Claims;
using System.Text.Json;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.JsonWebTokens;
using OpenIddict.Abstractions;
using Selcuk.Identity.Data;
using Selcuk.Identity.Oidc;
using Selcuk.Identity.TekSifre;
using static OpenIddict.Abstractions.OpenIddictConstants;

namespace Selcuk.Identity.Tests;

/// <summary>
/// R24: uyum modunda sunucunun yerel TekSifre'nin yerine geçmesi. Yayınlanan issuer'ın biçimi (sonda "/" yok) keşifte,
/// id_token'da, access token'da, yetkilendirme yanıtının iss'inde ve logout_token'da aynıdır ve kendi doğrulamalarımız
/// (refresh, id_token_hint, userinfo, client_credentials ile şart okuma) onu kabul eder; mod kapalıyken issuer değişmez.
/// Adres yalnızca loopback olabilir. Bizim otomasyonlarımızla aynı client_id'li dosya o otomasyonu devralır (makine
/// erişimi yok, R22 ekranında yok) ve mod kapanınca tanım koddaki hâline döner. Klasörden dosya bulma, RolAtamalari ve
/// çerezlerin Secure ilkesi.
/// </summary>
public sealed partial class TekSifreUyumTests
{
    private const string TekSifreIssuer = "http://localhost:5000";

    private SelcukIdentityFactory AyarliFabrika(string[] dosyalar, Dictionary<string, string?> ek)
    {
        var ayarlar = new Dictionary<string, string?>
        {
            ["TekSifreUyum:Etkin"] = "true",
            [TekSifreAyarlari.DemoParolaAyari] = _demoParola,
        };
        for (var i = 0; i < dosyalar.Length; i++)
        {
            ayarlar[$"TekSifreUyum:IstemciDosyalari:{i}"] = dosyalar[i];
        }

        foreach (var (anahtar, deger) in ek)
        {
            ayarlar[anahtar] = deger;
        }

        var fabrika = new SelcukIdentityFactory(ayarlar: ayarlar);
        _fabrikalar.Add(fabrika);
        return fabrika;
    }

    private static TekSifreYapilandirmasi UyumYapilandirmasi(params string[] dosyalar)
    {
        var ayarlar = new Dictionary<string, string?> { ["TekSifreUyum:Etkin"] = "true" };
        for (var i = 0; i < dosyalar.Length; i++)
        {
            ayarlar[$"TekSifreUyum:IstemciDosyalari:{i}"] = dosyalar[i];
        }

        return TekSifreYapilandirmasi.Oku(new ConfigurationBuilder().AddInMemoryCollection(ayarlar).Build(),
            new SahteOrtam("Testing"), []);
    }

    private static string Iss(string jwt) => OidcYardimcisi.JwtGovdesi(jwt).GetProperty("iss").GetString()!;

    // ---------------------------------------------------------------------------------------------------------
    // Issuer
    // ---------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task Uyum_modunda_issuer_kesif_kod_yaniti_id_token_ve_access_tokenda_ayni_bicimdedir()
    {
        var fabrika = UyumFabrikasi();
        var client = await GirisYapmisAsync(fabrika, "akademik1");

        var kesif = JsonDocument.Parse(await client.GetStringAsync("/.well-known/openid-configuration")).RootElement;
        Assert.Equal(TekSifreIssuer, kesif.GetProperty("issuer").GetString());

        var pkce = OidcYardimcisi.Pkce.Yeni();
        var yetki = await client.GetAsync(OidcYardimcisi.AuthorizeAdresi(pkce, IstemciKimligi, Donus, Kapsam));
        Assert.Equal(HttpStatusCode.Redirect, yetki.StatusCode);
        var sorgu = QueryHelpers.ParseQuery(yetki.Headers.Location!.Query);
        Assert.Equal(TekSifreIssuer, sorgu[Parameters.Iss].ToString());

        var token = await TokenAlAsync(client);
        Assert.Equal(TekSifreIssuer, Iss(token.GetProperty("id_token").GetString()!));
        Assert.Equal(TekSifreIssuer, Iss(token.GetProperty("access_token").GetString()!));

        // Access token kendi doğrulamamızdan (userinfo) geçer.
        var userinfo = await UserInfoAsync(client, token.GetProperty("access_token").GetString()!);
        Assert.False(string.IsNullOrEmpty(userinfo.GetProperty("sub").GetString()));
    }

    [Fact]
    public async Task Uyum_modunda_logout_token_issuer_kesifle_aynidir()
    {
        var fabrika = UyumFabrikasi();
        var client = await GirisYapmisAsync(fabrika, "akademik1");
        await TokenAlAsync(client);
        var html = await (await client.GetAsync("/hesabim")).Content.ReadAsStringAsync();

        await client.PostAsync("/cikis", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = SelcukIdentityFactory.AntiforgeryTokenAl(html),
        }));

        var logoutToken = Assert.Single(fabrika.BackChannel.Istekler).Form["logout_token"];
        Assert.Equal(TekSifreIssuer, Iss(logoutToken));
    }

    [Fact]
    public async Task Uyum_modunda_refresh_ve_id_token_hint_yayinlanan_issuerli_tokenlari_kabul_eder()
    {
        var fabrika = UyumFabrikasi();
        var client = await GirisYapmisAsync(fabrika, "akademik1");
        var pkce = OidcYardimcisi.Pkce.Yeni();
        var code = await OidcYardimcisi.KodAlAsync(client, pkce, IstemciKimligi, Donus, Kapsam + " offline_access");
        var ilk = JsonDocument.Parse(await (await client.PostAsync("/connect/token", new FormUrlEncodedContent(
            new Dictionary<string, string>
            {
                [Parameters.GrantType] = GrantTypes.AuthorizationCode,
                [Parameters.Code] = code,
                [Parameters.RedirectUri] = Donus,
                [Parameters.ClientId] = IstemciKimligi,
                [Parameters.ClientSecret] = _istemciSirri,
                [Parameters.CodeVerifier] = pkce.Verifier,
            }))).Content.ReadAsStringAsync()).RootElement;
        // Refresh token şifrelidir (JWE); içeriği okunamaz, yalnızca kabul edildiği denetlenir.
        var refresh = ilk.GetProperty("refresh_token").GetString()!;

        var yenile = await client.PostAsync("/connect/token", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            [Parameters.GrantType] = GrantTypes.RefreshToken,
            [Parameters.RefreshToken] = refresh,
            [Parameters.ClientId] = IstemciKimligi,
            [Parameters.ClientSecret] = _istemciSirri,
        }));
        Assert.Equal(HttpStatusCode.OK, yenile.StatusCode);
        var yeniIdToken = JsonDocument.Parse(await yenile.Content.ReadAsStringAsync()).RootElement.GetProperty("id_token").GetString()!;
        Assert.Equal(TekSifreIssuer, Iss(yeniIdToken));

        var cikis = await client.GetAsync(QueryHelpers.AddQueryString("/connect/logout", new Dictionary<string, string?>
        {
            ["id_token_hint"] = yeniIdToken,
            ["post_logout_redirect_uri"] = CikisDonus,
        }));
        Assert.Equal(HttpStatusCode.Redirect, cikis.StatusCode);
        Assert.StartsWith(CikisDonus, cikis.Headers.Location!.OriginalString);
    }

    [Fact]
    public async Task Uyum_modunda_devralinmayan_otomasyonun_makine_tokeni_sart_okumasinda_kabul_edilir()
    {
        var fabrika = UyumFabrikasi();
        var secret = Guid.NewGuid().ToString("N");
        await using (var scope = fabrika.Services.CreateAsyncScope())
        {
            await scope.ServiceProvider.GetRequiredService<IOpenIddictApplicationManager>()
                .CreateAsync(Istemciler.MezuniyetOtomasyonu(secret));
        }

        var client = fabrika.HttpsIstemcisi();
        var token = await client.PostAsync("/connect/token", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            [Parameters.GrantType] = GrantTypes.ClientCredentials,
            [Parameters.ClientId] = Istemciler.MezuniyetOtomasyonuClientId,
            [Parameters.ClientSecret] = secret,
            [Parameters.Scope] = Istemciler.BolumAyarlariOkuKapsami,
        }));
        Assert.Equal(HttpStatusCode.OK, token.StatusCode);
        var accessToken = JsonDocument.Parse(await token.Content.ReadAsStringAsync()).RootElement.GetProperty("access_token").GetString()!;
        Assert.Equal(TekSifreIssuer, Iss(accessToken));

        using var istek = new HttpRequestMessage(HttpMethod.Get,
            "/api/bolum-sartlari/" + Istemciler.MezuniyetOtomasyonuClientId + "?fakulte=" +
            Uri.EscapeDataString("Teknoloji Fakültesi") + "&bolum=" + Uri.EscapeDataString("Bilgisayar Mühendisliği"));
        istek.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", accessToken);
        Assert.Equal(HttpStatusCode.OK, (await client.SendAsync(istek)).StatusCode);
    }

    [Fact]
    public async Task Kapaliyken_issuer_kesifte_ve_id_tokenda_degismez()
    {
        var fabrika = Fabrika(uyum: false);
        var secret = await OidcYardimcisi.DemoObisKaydetAsync(fabrika);
        var (kullanici, sifre) = await fabrika.KullaniciOlusturAsync("ogrenci");
        var client = fabrika.HttpsIstemcisi();
        await SelcukIdentityFactory.GirisYapAsync(client, kullanici, sifre);

        var kesif = JsonDocument.Parse(await client.GetStringAsync("/.well-known/openid-configuration")).RootElement;
        var token = await OidcYardimcisi.TokenAlAsync(client, secret);

        Assert.Equal("https://localhost:5001/", kesif.GetProperty("issuer").GetString());
        Assert.Equal("https://localhost:5001/", Iss(token.GetProperty("id_token").GetString()!));
        Assert.Equal("https://localhost:5001/", Iss(token.GetProperty("access_token").GetString()!));
        Assert.Equal("https://localhost:5001/", fabrika.Services.GetRequiredService<YayinlananIssuer>().Deger);
    }

    // ---------------------------------------------------------------------------------------------------------
    // Adres
    // ---------------------------------------------------------------------------------------------------------

    [Theory]
    [InlineData(null, "http://localhost:5000")]
    [InlineData("http://localhost:5000", "http://localhost:5000")]
    [InlineData("http://127.0.0.1:5050/", "http://127.0.0.1:5050")]
    [InlineData("http://[::1]:5000", "http://[::1]:5000")]
    public void Uyum_adresi_loopback_kok_adres_olabilir_issuer_sonda_egik_cizgisizdir(string? adres, string issuer)
    {
        var ayar = TekSifreAyarlari.Oku(new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["TekSifreUyum:Etkin"] = "true",
            ["TekSifreUyum:Adres"] = adres,
        }).Build(), new SahteOrtam("Development"), []);

        Assert.Equal(issuer, ayar.Issuer);
    }

    [Theory]
    [InlineData("http://example.com:5000")]
    [InlineData("http://10.0.0.5:5000")]
    [InlineData("http://localhost:5000/teksifre")]
    [InlineData("http://localhost:5000/?a=1")]
    [InlineData("http://kisi:parola@localhost:5000")]
    [InlineData("ftp://localhost:5000")]
    [InlineData("localhost:5000")]
    public void Loopback_olmayan_veya_kok_olmayan_uyum_adresi_acilisi_durdurur(string adres)
    {
        var hata = Assert.Throws<InvalidOperationException>(() => TekSifreAyarlari.Oku(
            new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["TekSifreUyum:Etkin"] = "true",
                ["TekSifreUyum:Adres"] = adres,
            }).Build(), new SahteOrtam("Development"), []));

        Assert.Contains("TekSifreUyum:Adres", hata.Message);
        Assert.Contains("loopback", hata.Message);
    }

    [Fact]
    public void Uretimde_uyum_adresi_loopback_olsa_da_mod_acilmaz()
    {
        Assert.Throws<InvalidOperationException>(() => TekSifreAyarlari.Oku(
            new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["TekSifreUyum:Etkin"] = "true",
                ["TekSifreUyum:Adres"] = "http://localhost:5000",
            }).Build(), new SahteOrtam("Production"), []));
    }

    // ---------------------------------------------------------------------------------------------------------
    // Çerezler
    // ---------------------------------------------------------------------------------------------------------

    [Theory]
    [InlineData(false, CookieSecurePolicy.Always)]
    [InlineData(true, CookieSecurePolicy.SameAsRequest)]
    public void Cerez_Secure_ilkesi_yalnizca_uyum_modunda_istege_gore(bool uyum, CookieSecurePolicy beklenen)
    {
        var fabrika = uyum ? UyumFabrikasi() : Fabrika(uyum: false);
        var hizmetler = fabrika.Services;

        Assert.Equal(beklenen, hizmetler.GetRequiredService<IOptionsMonitor<CookieAuthenticationOptions>>()
            .Get(IdentityConstants.ApplicationScheme).Cookie.SecurePolicy);
        Assert.Equal(beklenen, hizmetler.GetRequiredService<IOptions<AntiforgeryOptions>>().Value.Cookie.SecurePolicy);
        Assert.Equal(beklenen, hizmetler.GetRequiredService<IOptions<CookiePolicyOptions>>().Value.Secure);
    }

    [Fact]
    public async Task Kapaliyken_https_disi_istek_OpenIddict_tarafindan_reddedilir_uyum_modunda_kabul_edilir()
    {
        var kapali = Fabrika(uyum: false).CreateClient(new() { BaseAddress = new Uri("http://localhost"), AllowAutoRedirect = false });
        var acik = UyumFabrikasi().CreateClient(new() { BaseAddress = new Uri("http://localhost"), AllowAutoRedirect = false });

        Assert.NotEqual(HttpStatusCode.OK, (await kapali.GetAsync("/.well-known/openid-configuration")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await acik.GetAsync("/.well-known/openid-configuration")).StatusCode);
    }

    // ---------------------------------------------------------------------------------------------------------
    // Devralma
    // ---------------------------------------------------------------------------------------------------------

    [Theory]
    [InlineData("staj-otomasyonu", true)]
    [InlineData("intibak-otomasyonu", true)]
    [InlineData("mezuniyet-otomasyonu", true)]
    [InlineData("iskur-otomasyonu", true)]
    [InlineData("mudek-otomasyonu", true)]
    [InlineData("demo-obis", false)]
    [InlineData("demo-yemekhane", false)]
    [InlineData("tek-kapi", false)]
    [InlineData("demo-api", false)]
    public void Yalnizca_bolum_otomasyonlari_devralinabilir(string clientId, bool beklenen) =>
        Assert.Equal(beklenen, TekSifreBaslangici.DevralinabilirMi(clientId));

    [Fact]
    public async Task Devralinan_otomasyon_makine_erisimi_almaz_R22_ekraninda_yok_mod_kapaninca_koddaki_hale_doner()
    {
        var stajDosyasi = VarsayilanDosya(Istemciler.StajOtomasyonuClientId, ["AkademikPersonel"]);
        var fabrika = Fabrika([stajDosyasi]);
        var stajSirri = Guid.NewGuid().ToString("N");
        var gelistirmeAyarlari = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Istemciler:StajOtomasyonu:ClientSecret"] = stajSirri,
            ["Istemciler:IntibakOtomasyonu:ClientSecret"] = Guid.NewGuid().ToString("N"),
        }).Build();

        Task AcilisAsync(TekSifreYapilandirmasi yapilandirma) =>
            new BaslangicVerisi(fabrika.Services, new SahteOrtam("Development"), gelistirmeAyarlari,
                NullLogger<BaslangicVerisi>.Instance, yapilandirma).StartAsync(CancellationToken.None);

        // Uyum modu açık ve dosya staj-otomasyonu: bizim tanımımız kaydedilmez, dosyadaki geçerli kalır.
        await AcilisAsync(UyumYapilandirmasi(stajDosyasi));
        await using (var scope = fabrika.Services.CreateAsyncScope())
        {
            var manager = scope.ServiceProvider.GetRequiredService<IOpenIddictApplicationManager>();
            var staj = (await manager.FindByClientIdAsync(Istemciler.StajOtomasyonuClientId))!;
            Assert.True(TekSifreBaslangici.TekSifreIstemcisi(await manager.GetPropertiesAsync(staj)));
            Assert.False(await manager.HasPermissionAsync(staj, Permissions.GrantTypes.ClientCredentials));
            Assert.False(await manager.HasPermissionAsync(staj, Permissions.Prefixes.Scope + Istemciler.BolumAyarlariOkuKapsami));
            Assert.True(await manager.ValidateClientSecretAsync(staj, _istemciSirri));
            Assert.False(await manager.ValidateClientSecretAsync(staj, stajSirri));
        }

        // Makine token'ı alamaz.
        var makine = await fabrika.HttpsIstemcisi().PostAsync("/connect/token", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            [Parameters.GrantType] = GrantTypes.ClientCredentials,
            [Parameters.ClientId] = Istemciler.StajOtomasyonuClientId,
            [Parameters.ClientSecret] = _istemciSirri,
            [Parameters.Scope] = Istemciler.BolumAyarlariOkuKapsami,
        }));
        Assert.NotEqual(HttpStatusCode.OK, makine.StatusCode);

        // TekSifre claim'lerini alır (rol dizisi, TekSifre rol adları).
        var akademik = await GirisYapmisAsync(fabrika, "akademik1");
        var pkce = OidcYardimcisi.Pkce.Yeni();
        var code = await OidcYardimcisi.KodAlAsync(akademik, pkce, Istemciler.StajOtomasyonuClientId, Donus, Kapsam);
        var tokenYaniti = await akademik.PostAsync("/connect/token", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            [Parameters.GrantType] = GrantTypes.AuthorizationCode,
            [Parameters.Code] = code,
            [Parameters.RedirectUri] = Donus,
            [Parameters.ClientId] = Istemciler.StajOtomasyonuClientId,
            [Parameters.ClientSecret] = _istemciSirri,
            [Parameters.CodeVerifier] = pkce.Verifier,
        }));
        Assert.Equal(HttpStatusCode.OK, tokenYaniti.StatusCode);
        var idToken = OidcYardimcisi.JwtGovdesi(JsonDocument.Parse(await tokenYaniti.Content.ReadAsStringAsync())
            .RootElement.GetProperty("id_token").GetString()!);
        Assert.Equal(["AkademikPersonel"], Dizi(idToken.GetProperty("role")));
        Assert.Equal("AkademikPersonel", idToken.GetProperty("user_type").GetString());

        // R22 uygulama erişimi ekranında devralınan istemci yok, devralınmayan otomasyon var.
        var baskan = await GirisYapmisAsync(fabrika, "baskan1");
        var erisim = await baskan.GetAsync("/Yonetim/Bolum/Erisim");
        var erisimHtml = await erisim.Content.ReadAsStringAsync();
        Assert.Equal(HttpStatusCode.OK, erisim.StatusCode);
        Assert.Contains("data-uygulama=\"" + Istemciler.IntibakOtomasyonuClientId + "\"", erisimHtml);
        Assert.DoesNotContain("data-uygulama=\"" + Istemciler.StajOtomasyonuClientId + "\"", erisimHtml);

        // Mod kapalı (veya dosya çıkarıldı): sonraki açılışta koddaki tanım birebir geri gelir; iki kez çalışsa da aynı.
        await AcilisAsync(TekSifreYapilandirmasi.Kapali);
        await AcilisAsync(TekSifreYapilandirmasi.Kapali);
        await using (var scope = fabrika.Services.CreateAsyncScope())
        {
            var manager = scope.ServiceProvider.GetRequiredService<IOpenIddictApplicationManager>();
            var staj = (await manager.FindByClientIdAsync(Istemciler.StajOtomasyonuClientId))!;
            var tohum = Istemciler.StajOtomasyonu(stajSirri);

            Assert.Equal(tohum.Permissions.Order(), (await manager.GetPermissionsAsync(staj)).Order());
            Assert.Equal(tohum.Requirements.Order(), (await manager.GetRequirementsAsync(staj)).Order());
            Assert.Equal(tohum.RedirectUris.Select(u => u.AbsoluteUri).Order(), (await manager.GetRedirectUrisAsync(staj)).Order());
            Assert.Equal(tohum.PostLogoutRedirectUris.Select(u => u.AbsoluteUri).Order(),
                (await manager.GetPostLogoutRedirectUrisAsync(staj)).Order());
            Assert.Equal(tohum.ConsentType, await manager.GetConsentTypeAsync(staj));
            Assert.Equal(tohum.ClientType, await manager.GetClientTypeAsync(staj));
            Assert.Equal(tohum.DisplayName, await manager.GetDisplayNameAsync(staj));

            var ozellikler = await manager.GetPropertiesAsync(staj);
            Assert.Equal(tohum.Properties.Keys.Order(), ozellikler.Keys.Order());
            foreach (var (anahtar, deger) in tohum.Properties)
            {
                Assert.True(JsonElement.DeepEquals(deger, ozellikler[anahtar]), anahtar);
            }

            Assert.False(TekSifreBaslangici.TekSifreIstemcisi(ozellikler));
            Assert.True(await manager.ValidateClientSecretAsync(staj, stajSirri));
            Assert.False(await manager.ValidateClientSecretAsync(staj, _istemciSirri));
            Assert.Equal(1, await IstemciSayisiAsync(fabrika, Istemciler.StajOtomasyonuClientId));
        }
    }

    [Fact]
    public async Task Devralma_logu_tek_satirda_devralinan_istemcileri_adlandirir()
    {
        var fabrika = Fabrika(uyum: false);
        var loglar = new List<string>();
        var yapilandirma = UyumYapilandirmasi(
            VarsayilanDosya(Istemciler.StajOtomasyonuClientId), VarsayilanDosya(Istemciler.MezuniyetOtomasyonuClientId),
            VarsayilanDosya("baska-uygulama"));

        await new TekSifreBaslangici(yapilandirma, fabrika.Services, fabrika.Services.GetRequiredService<IConfiguration>(),
            new ListeKaydedici<TekSifreBaslangici>(loglar)).StartAsync(CancellationToken.None);

        var satir = Assert.Single(loglar, l => l.Contains("devraldı"));
        Assert.Contains(Istemciler.StajOtomasyonuClientId, satir);
        Assert.Contains(Istemciler.MezuniyetOtomasyonuClientId, satir);
        Assert.DoesNotContain("baska-uygulama", satir);
    }

    private sealed class ListeKaydedici<T>(List<string> satirlar) : Microsoft.Extensions.Logging.ILogger<T>
    {
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(Microsoft.Extensions.Logging.LogLevel logLevel) => true;

        public void Log<TState>(Microsoft.Extensions.Logging.LogLevel logLevel, Microsoft.Extensions.Logging.EventId eventId,
            TState state, Exception? exception, Func<TState, Exception?, string> formatter) => satirlar.Add(formatter(state, exception));
    }

    // ---------------------------------------------------------------------------------------------------------
    // Birden çok dosya ve klasör
    // ---------------------------------------------------------------------------------------------------------

    [Fact]
    public void Klasor_verilince_kendisindeki_ve_bir_alt_duzeydeki_dosyalar_bulunur_daha_derini_alinmaz()
    {
        var kok = Path.Combine(_klasor, "uygulamalar");
        var a = Directory.CreateDirectory(Path.Combine(kok, "a")).FullName;
        var b = Directory.CreateDirectory(Path.Combine(kok, "b")).FullName;
        var derin = Directory.CreateDirectory(Path.Combine(b, "derin")).FullName;
        Directory.CreateDirectory(Path.Combine(kok, "bos"));
        File.Copy(VarsayilanDosya("kok-uygulama"), Path.Combine(kok, TekSifreAyarlari.IstemciDosyaAdi));
        File.Copy(VarsayilanDosya("a-uygulama"), Path.Combine(a, TekSifreAyarlari.IstemciDosyaAdi));
        File.Copy(VarsayilanDosya("b-uygulama"), Path.Combine(b, TekSifreAyarlari.IstemciDosyaAdi));
        File.Copy(VarsayilanDosya("derin-uygulama"), Path.Combine(derin, TekSifreAyarlari.IstemciDosyaAdi));

        var yapilandirma = TekSifreYapilandirmasi.Oku(new ConfigurationBuilder().Build(), new SahteOrtam("Development"),
            ["--istemci", kok]);

        Assert.Equal(["kok-uygulama", "a-uygulama", "b-uygulama"], yapilandirma.Dosyalar.Select(d => d.Istemci.ClientId));
    }

    [Fact]
    public void Dosya_ve_klasor_birlikte_verilebilir_ayni_dosya_bir_kez_okunur()
    {
        var kok = Directory.CreateDirectory(Path.Combine(_klasor, "tek")).FullName;
        var icerdeki = Path.Combine(kok, TekSifreAyarlari.IstemciDosyaAdi);
        File.Copy(VarsayilanDosya("klasordeki"), icerdeki);
        var ayri = VarsayilanDosya("ayri");

        var yapilandirma = TekSifreYapilandirmasi.Oku(new ConfigurationBuilder().Build(), new SahteOrtam("Development"),
            ["--istemci", kok, "--istemci", ayri, "--istemci", icerdeki]);

        Assert.Equal(["klasordeki", "ayri"], yapilandirma.Dosyalar.Select(d => d.Istemci.ClientId));
    }

    [Fact]
    public void Bos_klasor_acilisi_durdurur()
    {
        var bos = Directory.CreateDirectory(Path.Combine(_klasor, "bos-klasor")).FullName;

        var hata = Assert.Throws<InvalidOperationException>(() => TekSifreYapilandirmasi.Oku(
            new ConfigurationBuilder().Build(), new SahteOrtam("Development"), ["--istemci", bos]));

        Assert.Contains(TekSifreAyarlari.IstemciDosyaAdi, hata.Message);
        Assert.Contains(bos, hata.Message);
    }

    [Fact]
    public void Klasordeki_iki_dosyada_ayni_clientId_acilisi_durdurur()
    {
        var kok = Path.Combine(_klasor, "cift");
        foreach (var ad in new[] { "x", "y" })
        {
            var alt = Directory.CreateDirectory(Path.Combine(kok, ad)).FullName;
            File.Copy(VarsayilanDosya("ayni-kimlik"), Path.Combine(alt, TekSifreAyarlari.IstemciDosyaAdi));
        }

        var hata = Assert.Throws<InvalidOperationException>(() => TekSifreYapilandirmasi.Oku(
            new ConfigurationBuilder().Build(), new SahteOrtam("Development"), ["--istemci", kok]));

        Assert.Contains("ayni-kimlik", hata.Message);
    }

    // ---------------------------------------------------------------------------------------------------------
    // RolAtamalari
    // ---------------------------------------------------------------------------------------------------------

    private static IReadOnlyList<TekSifreRolAtamasi> AtamalariOku(Dictionary<string, string?> ayarlar, params string[] dosyalar)
    {
        var tum = new Dictionary<string, string?>(ayarlar) { ["TekSifreUyum:Etkin"] = "true" };
        for (var i = 0; i < dosyalar.Length; i++)
        {
            tum[$"TekSifreUyum:IstemciDosyalari:{i}"] = dosyalar[i];
        }

        return TekSifreYapilandirmasi.Oku(new ConfigurationBuilder().AddInMemoryCollection(tum).Build(),
            new SahteOrtam("Development"), []).RolAtamalari;
    }

    [Fact]
    public void Gecerli_rol_atamalari_okunur_kit_yonetici_rolu_yeniRol_ve_SistemYoneticisi()
    {
        var atamalar = AtamalariOku(new()
        {
            ["TekSifreUyum:RolAtamalari:0:Rol"] = "StajYoneticisi",
            ["TekSifreUyum:RolAtamalari:0:KullaniciAdi"] = "akademik1",
            ["TekSifreUyum:RolAtamalari:1:Rol"] = "OrnekYoneticisi",
            ["TekSifreUyum:RolAtamalari:1:Sicil"] = "12345",
            ["TekSifreUyum:RolAtamalari:2:Rol"] = "SistemYoneticisi",
            ["TekSifreUyum:RolAtamalari:2:KullaniciAdi"] = "baskan1",
        }, VarsayilanDosya());

        Assert.Equal(
            [new("StajYoneticisi", "akademik1", null), new("OrnekYoneticisi", null, "12345"), new TekSifreRolAtamasi("SistemYoneticisi", "baskan1", null)],
            atamalar);
    }

    [Theory]
    [InlineData("BilinmeyenYoneticisi", "bilinmeyen")]
    [InlineData("OrnekYoneticisi", "bilinmeyen")]   // dosya yüklenmediği için yeniRoller'de yok
    [InlineData("AkademikPersonel", "kataloğ")]
    [InlineData("Ogrenci", "kataloğ")]
    [InlineData("BolumBaskani", "kataloğ")]
    [InlineData("bolum_baskani", "kataloğ")]
    [InlineData("staj_komisyonu", "kataloğ")]
    [InlineData("akademisyen", "kataloğ")]
    public void Bilinmeyen_veya_katalog_rolu_atamasi_acilisi_durdurur(string rol, string beklenenSozcuk)
    {
        var hata = Assert.Throws<InvalidOperationException>(() => AtamalariOku(new()
        {
            ["TekSifreUyum:RolAtamalari:0:Rol"] = rol,
            ["TekSifreUyum:RolAtamalari:0:KullaniciAdi"] = "akademik1",
        }));

        Assert.Contains(rol, hata.Message);
        Assert.Contains(beklenenSozcuk, hata.Message);
    }

    [Theory]
    [InlineData(null, null)]
    [InlineData("akademik1", "12345")]
    public void Rol_atamasinda_kullanici_adi_veya_sicilden_tam_olarak_biri_gerekir(string? kullaniciAdi, string? sicil)
    {
        var hata = Assert.Throws<InvalidOperationException>(() => AtamalariOku(new()
        {
            ["TekSifreUyum:RolAtamalari:0:Rol"] = "StajYoneticisi",
            ["TekSifreUyum:RolAtamalari:0:KullaniciAdi"] = kullaniciAdi,
            ["TekSifreUyum:RolAtamalari:0:Sicil"] = sicil,
        }));

        Assert.Contains("tam olarak biri", hata.Message);
    }

    [Fact]
    public async Task Rol_atamasi_giriste_uygulanir_TekSifre_istemcisine_gider_bizim_istemcimize_gitmez()
    {
        var fabrika = AyarliFabrika([VarsayilanDosya(izinli: [])], new()
        {
            ["TekSifreUyum:RolAtamalari:0:Rol"] = "StajYoneticisi",
            ["TekSifreUyum:RolAtamalari:0:KullaniciAdi"] = "akademik1",
        });
        var secret = await OidcYardimcisi.DemoObisKaydetAsync(fabrika);
        var client = await GirisYapmisAsync(fabrika, "akademik1");

        var tekSifreIdToken = OidcYardimcisi.JwtGovdesi((await TokenAlAsync(client)).GetProperty("id_token").GetString()!);
        Assert.Equal(["AkademikPersonel", "StajYoneticisi"], Dizi(tekSifreIdToken.GetProperty("role")).Order());

        var bizimToken = await OidcYardimcisi.TokenAlAsync(client, secret);
        foreach (var jwt in new[] { bizimToken.GetProperty("id_token").GetString()!, bizimToken.GetProperty("access_token").GetString()! })
        {
            Assert.DoesNotContain("StajYoneticisi", new JsonWebToken(jwt).Claims.Where(c => c.Type == "role").Select(c => c.Value));
        }

        // Katalog değişmez: kullanıcının Identity rolleri arasında yok, yalnızca teksifre_rol claim'i.
        await using var scope = fabrika.Services.CreateAsyncScope();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var user = (await userManager.FindByNameAsync("akademik1"))!;
        Assert.DoesNotContain("StajYoneticisi", await userManager.GetRolesAsync(user));
        Assert.Contains(await userManager.GetClaimsAsync(user), c => c.Type == TekSifreRolleri.RolClaimi && c.Value == "StajYoneticisi");
        Assert.DoesNotContain("StajYoneticisi", Selcuk.Roller.Tumu);
    }

    [Fact]
    public async Task Rol_atamasi_sicille_eslesir_ayardan_cikarilinca_kaldirilir_dosyadan_gelen_rol_korunur()
    {
        var fabrika = UyumFabrikasi();
        await using var scope = fabrika.Services.CreateAsyncScope();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var (kullaniciAdi, _) = await fabrika.KullaniciOlusturAsync("akademisyen");
        var user = (await userManager.FindByNameAsync(kullaniciAdi))!;
        await userManager.AddClaimAsync(user, new Claim(OidcKimlik.SicilClaim, "777"));

        IReadOnlyList<TekSifreRolAtamasi> atama = [new("MudekYoneticisi", null, "777"), new("IskurYoneticisi", "baska.kisi", null)];
        await TekSifreRolAtamalari.EsitleAsync(userManager, user, atama);
        await TekSifreRolAtamalari.EsitleAsync(userManager, user, atama);   // ikinci kez: değişiklik yok
        Assert.Equal(["MudekYoneticisi"], await TekSifreRolleriAsync(userManager, user));

        await TekSifreRolAtamalari.EsitleAsync(userManager, user, []);
        Assert.Empty(await TekSifreRolleriAsync(userManager, user));

        // Rol kullanıcıda başka kaynaktan (demo kullanıcı tanımı) varsa atamanın kaldırılması onu silmez.
        var ornek = (await userManager.FindByNameAsync("ornek.yonetici"))!;
        await TekSifreRolAtamalari.EsitleAsync(userManager, ornek, [new("OrnekYoneticisi", "ornek.yonetici", null)]);
        await TekSifreRolAtamalari.EsitleAsync(userManager, ornek, []);
        Assert.Contains("OrnekYoneticisi", await TekSifreRolleriAsync(userManager, ornek));
    }

    private static async Task<string[]> TekSifreRolleriAsync(UserManager<ApplicationUser> userManager, ApplicationUser user) =>
        [.. (await userManager.GetClaimsAsync(user)).Where(c => c.Type == TekSifreRolleri.RolClaimi).Select(c => c.Value).Order()];
}
