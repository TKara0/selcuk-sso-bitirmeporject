using System.Collections.Immutable;
using System.Net;
using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.Tokens;
using OpenIddict.Abstractions;
using Selcuk.Identity.Data;
using Selcuk.Identity.Data.Migrations;
using Selcuk.Identity.TekSifre;
using Selcuk.Identity.Yonetim;
using static OpenIddict.Abstractions.OpenIddictConstants;

namespace Selcuk.Identity.Tests;

/// <summary>
/// Bölüm yönetimi > Uygulama erişimi (R22): başkan kendi bölümündeki bir rolün bir otomasyona girişini kapatır ve
/// yeniden açar. Erişim kararı (authorize, token, refresh, Uygulamalarım), kilitli roller, kapsam sınırı, açık
/// oturumların kapanması (Back-Channel Logout) ve denetim. Ağa çıkılmaz; her test kendi sunucusunu kurar.
/// </summary>
public sealed class BolumErisimTests : IDisposable
{
    private const string Sayfa = "/Yonetim/Bolum/Erisim";
    private const string Fakulte = "Teknoloji Fakültesi";
    private const string Bolum = "Bilgisayar Mühendisliği";
    private const string DigerBolum = "Makine Mühendisliği";
    private const string Intibak = Istemciler.IntibakOtomasyonuClientId;
    private const string IntibakAdres = "https://localhost:5301/signin-oidc";
    private const string IntibakKapsam = "openid profile email roles offline_access intibak.oku intibak.yaz";
    private const string Komisyon = "intibak_komisyonu";

    private readonly List<SelcukIdentityFactory> _fabrikalar = [];

    public void Dispose() => _fabrikalar.ForEach(f => f.Dispose());

    private sealed record Kisi(string Id, string KullaniciAdi, string Sifre);

    private sealed record Ortam(SelcukIdentityFactory Fabrika, Dictionary<string, string> Sirlar);

    /// <summary>Fabrikayı kurar ve 11 otomasyonu, demo-obis ile demo-yemekhane'yi uygulamanın kendi tanımlarıyla kaydeder.</summary>
    private async Task<Ortam> OrtamAsync()
    {
        var factory = new SelcukIdentityFactory();
        _fabrikalar.Add(factory);
        var sirlar = new Dictionary<string, string>();
        Func<string, OpenIddictApplicationDescriptor>[] tanimlar =
        [
            Istemciler.DemoObis, Istemciler.DemoYemekhane,
            Istemciler.IntibakOtomasyonu, Istemciler.StajOtomasyonu, Istemciler.MezuniyetOtomasyonu, Istemciler.CapYandalOtomasyonu,
            Istemciler.DanismanlikOtomasyonu, Istemciler.LisansProjeleriOtomasyonu, Istemciler.IskurOtomasyonu,
            Istemciler.EtikKurulOtomasyonu, Istemciler.BolumKurulOtomasyonu, Istemciler.MudekOtomasyonu,
            Istemciler.SinavAnaliziOtomasyonu,
        ];
        await using var scope = factory.Services.CreateAsyncScope();
        var manager = scope.ServiceProvider.GetRequiredService<IOpenIddictApplicationManager>();
        foreach (var tanimla in tanimlar)
        {
            var secret = Base64UrlEncoder.Encode(RandomNumberGenerator.GetBytes(32));
            var tanim = tanimla(secret);
            Istemciler.AdresleriDogrula(tanim);
            await manager.CreateAsync(tanim);
            sirlar[tanim.ClientId!] = secret;
        }

        return new Ortam(factory, sirlar);
    }

    private static async Task<T> HizmetAsync<T>(SelcukIdentityFactory factory, Func<IServiceProvider, Task<T>> islem)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        return await islem(scope.ServiceProvider);
    }

    private static Task<Kisi> KisiAsync(SelcukIdentityFactory factory, string? bolum, string[] roller, string? fakulte = Fakulte) =>
        HizmetAsync(factory, async s =>
        {
            var userManager = s.GetRequiredService<UserManager<ApplicationUser>>();
            var ad = $"t.{Guid.NewGuid():N}"[..14];
            var sifre = $"Aa1{Guid.NewGuid():N}";
            var user = new ApplicationUser
            {
                UserName = ad, Email = ad + "@test.local", EmailConfirmed = true, AdSoyad = "Deneme Kişi",
                Fakulte = fakulte, Bolum = bolum,
            };
            Assert.True((await userManager.CreateAsync(user, sifre)).Succeeded);
            Assert.True((await userManager.AddToRolesAsync(user, roller)).Succeeded);
            return new Kisi(user.Id, ad, sifre);
        });

    private static Task<Kisi> BaskanAsync(SelcukIdentityFactory factory, string? bolum = Bolum) =>
        KisiAsync(factory, bolum, [Roller.Akademisyen, Roller.BolumBaskani]);

    private static async Task<HttpClient> GirisAsync(SelcukIdentityFactory factory, Kisi kisi)
    {
        var client = factory.HttpsIstemcisi();
        Assert.Equal(HttpStatusCode.Redirect,
            (await SelcukIdentityFactory.GirisYapAsync(client, kisi.KullaniciAdi, kisi.Sifre)).StatusCode);
        return client;
    }

    private static async Task<string> SayfaAsync(HttpClient client, string adres = Sayfa, HttpStatusCode durum = HttpStatusCode.OK)
    {
        var yanit = await client.GetAsync(adres);
        Assert.Equal(durum, yanit.StatusCode);
        return WebUtility.HtmlDecode(await yanit.Content.ReadAsStringAsync());
    }

    private static async Task<HttpResponseMessage> GonderAsync(
        HttpClient client, string islem, string uygulama, string rol, string? token = null,
        IDictionary<string, string>? ek = null)
    {
        // Açık satırlarda form yoktur; token, tarayıcının da kullanacağı onay adımındaki formdan alınır.
        token ??= SelcukIdentityFactory.AntiforgeryTokenAl(
            await client.GetStringAsync($"{Sayfa}?onayUygulama={Intibak}&onayRol={Komisyon}"));
        var alanlar = new Dictionary<string, string>
        {
            ["uygulama"] = uygulama, ["rol"] = rol, ["__RequestVerificationToken"] = token,
        };
        foreach (var (k, v) in ek ?? new Dictionary<string, string>())
        {
            alanlar[k] = v;
        }

        return await client.PostAsync($"{Sayfa}?handler={islem}", new FormUrlEncodedContent(alanlar));
    }

    /// <summary>POST sonrası yönlendirilen sayfanın metni (başarı veya hata bandı orada).</summary>
    private static async Task<string> SonucAsync(HttpClient client, HttpResponseMessage yanit)
    {
        Assert.Equal(HttpStatusCode.Redirect, yanit.StatusCode);
        return await SayfaAsync(client, yanit.Headers.Location!.OriginalString.Split('#')[0]);
    }

    private static Task<List<BolumErisimKisiti>> KisitlarAsync(SelcukIdentityFactory factory) =>
        HizmetAsync(factory, s => s.GetRequiredService<ApplicationDbContext>().BolumErisimKisitlari.AsNoTracking().ToListAsync());

    private static async Task<DenetimKaydi> KayitAsync(SelcukIdentityFactory factory, DenetimOlayi olay, string icerik)
    {
        var kayitlar = await factory.DenetimKayitlariAsync(
            k => k.Any(x => x.OlayTuru == olay && x.Ayrinti!.Contains(icerik, StringComparison.Ordinal)));
        return kayitlar.First(x => x.OlayTuru == olay && x.Ayrinti!.Contains(icerik, StringComparison.Ordinal));
    }

    /// <summary>İntibak için authorize isteği (onay ekranı gelirse "izin ver"); kodu döndürür.</summary>
    private static async Task<(string Kod, OidcYardimcisi.Pkce Pkce)> KodAlAsync(HttpClient client)
    {
        var pkce = OidcYardimcisi.Pkce.Yeni();
        return (await OidcYardimcisi.KodAlAsync(client, pkce, Intibak, IntibakAdres, IntibakKapsam), pkce);
    }

    private static Task<HttpResponseMessage> KodlaTokenAsync(HttpClient client, string secret, string kod, string verifier) =>
        client.PostAsync("/connect/token", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            [Parameters.GrantType] = GrantTypes.AuthorizationCode, [Parameters.Code] = kod,
            [Parameters.RedirectUri] = IntibakAdres, [Parameters.ClientId] = Intibak,
            [Parameters.ClientSecret] = secret, [Parameters.CodeVerifier] = verifier,
        }));

    private static Task<HttpResponseMessage> YenileAsync(HttpClient client, string secret, string refreshToken) =>
        client.PostAsync("/connect/token", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            [Parameters.GrantType] = GrantTypes.RefreshToken, [Parameters.RefreshToken] = refreshToken,
            [Parameters.ClientId] = Intibak, [Parameters.ClientSecret] = secret,
        }));

    private static async Task<JsonElement> JsonAsync(HttpResponseMessage yanit)
    {
        using var belge = JsonDocument.Parse(await yanit.Content.ReadAsStringAsync());
        return belge.RootElement.Clone();
    }

    /// <summary>İntibak'ta tam giriş: kod + token (refresh dahil); sunucu tarafında IstemciOturumlari kaydı oluşur.</summary>
    private static async Task<JsonElement> IntibakaGirAsync(HttpClient client, string secret)
    {
        var (kod, pkce) = await KodAlAsync(client);
        var yanit = await KodlaTokenAsync(client, secret, kod, pkce.Verifier);
        Assert.Equal(HttpStatusCode.OK, yanit.StatusCode);
        return await JsonAsync(yanit);
    }

    /// <summary>Kapat: önce sayfa içi onay adımı (GET), sonra onay formu (POST). Onay metnindeki sayıyı da döndürür.</summary>
    private static async Task<(string Html, int Sayi)> KapatAsync(HttpClient client, string uygulama, string rol)
    {
        var onay = await SayfaAsync(client,
            $"{Sayfa}?onayUygulama={Uri.EscapeDataString(uygulama)}&onayRol={Uri.EscapeDataString(rol)}");
        var eslesme = System.Text.RegularExpressions.Regex.Match(onay,
            @"Bu işlem <strong>(\d+)</strong> kişinin bu uygulamadaki açık oturumunu kapatır\.");
        Assert.True(eslesme.Success, "Onay adımı beklenen metni göstermedi.");
        var html = await SonucAsync(client,
            await GonderAsync(client, "Kapat", uygulama, rol, SelcukIdentityFactory.AntiforgeryTokenAl(onay)));
        return (html, int.Parse(eslesme.Groups[1].Value));
    }

    private static async Task<HttpResponseMessage> AuthorizeAsync(HttpClient client) =>
        await client.GetAsync(OidcYardimcisi.AuthorizeAdresi(OidcYardimcisi.Pkce.Yeni(), Intibak, IntibakAdres, IntibakKapsam));

    // ---- Yetki ----

    [Fact]
    public async Task Baskan_olmayan_ekrana_ve_POSTa_erisemez_ve_ret_kaydedilir()
    {
        var o = await OrtamAsync();
        var komisyon = await KisiAsync(o.Fabrika, Bolum, [Roller.Akademisyen, Komisyon]);
        Assert.Equal(HttpStatusCode.Redirect, (await o.Fabrika.HttpsIstemcisi().GetAsync(Sayfa)).StatusCode);

        var client = await GirisAsync(o.Fabrika, komisyon);
        Assert.DoesNotContain("data-uygulama", await SayfaAsync(client, durum: HttpStatusCode.Forbidden));

        var token = SelcukIdentityFactory.AntiforgeryTokenAl(await client.GetStringAsync("/Account/SifreDegistir"));
        Assert.Equal(HttpStatusCode.Forbidden, (await GonderAsync(client, "Kapat", Intibak, Komisyon, token)).StatusCode);
        Assert.Empty(await KisitlarAsync(o.Fabrika));
        await KayitAsync(o.Fabrika, DenetimOlayi.BolumYonetimReddedildi, "neden=baskan-degil");
    }

    [Fact]
    public async Task Bolumu_bos_baskan_degistiremez()
    {
        var o = await OrtamAsync();
        var client = await GirisAsync(o.Fabrika, await BaskanAsync(o.Fabrika, bolum: null));
        Assert.Contains("Bölüm bilgin bulunamadı.", await SayfaAsync(client));
        var token = SelcukIdentityFactory.AntiforgeryTokenAl(await client.GetStringAsync("/Account/SifreDegistir"));
        Assert.Equal(HttpStatusCode.Forbidden, (await GonderAsync(client, "Kapat", Intibak, Komisyon, token)).StatusCode);
        Assert.Empty(await KisitlarAsync(o.Fabrika));
        await KayitAsync(o.Fabrika, DenetimOlayi.BolumYonetimReddedildi, "neden=bolum-yok");
    }

    [Fact]
    public async Task Antiforgery_token_olmadan_POST_reddedilir()
    {
        var o = await OrtamAsync();
        var client = await GirisAsync(o.Fabrika, await BaskanAsync(o.Fabrika));
        var yanit = await client.PostAsync($"{Sayfa}?handler=Kapat", new FormUrlEncodedContent(
            new Dictionary<string, string> { ["uygulama"] = Intibak, ["rol"] = Komisyon }));
        Assert.Equal(HttpStatusCode.BadRequest, yanit.StatusCode);
        Assert.Empty(await KisitlarAsync(o.Fabrika));
    }

    // ---- Ekran: kapsam, roller, kilit ----

    [Fact]
    public async Task Ekran_11_otomasyonu_ve_genel_izinli_rolleri_listeler_kampus_ve_TekSifre_istemcileri_yok()
    {
        var o = await OrtamAsync();
        // TekSifre uyum modunda kaydedilen bir istemci (kaynak işareti) ekranda görünmez.
        await using (var scope = o.Fabrika.Services.CreateAsyncScope())
        {
            var tanim = Istemciler.IntibakOtomasyonu("gizli");
            tanim.ClientId = "teksifre-ornek";
            tanim.RedirectUris.Clear();
            tanim.RedirectUris.Add(new Uri("https://localhost:5999/signin-oidc"));
            tanim.PostLogoutRedirectUris.Clear();
            tanim.PostLogoutRedirectUris.Add(new Uri("https://localhost:5999/signout-callback-oidc"));
            tanim.Properties[TekSifreBaslangici.KaynakOzelligi] = JsonSerializer.SerializeToElement(TekSifreBaslangici.KaynakDegeri);
            await scope.ServiceProvider.GetRequiredService<IOpenIddictApplicationManager>().CreateAsync(tanim);
        }

        var client = await GirisAsync(o.Fabrika, await BaskanAsync(o.Fabrika));
        var html = await SayfaAsync(client);

        Assert.Equal(11, System.Text.RegularExpressions.Regex.Matches(html, "data-uygulama=\"").Count);
        foreach (var kimlik in BolumErisimi.OtomasyonKimlikleri)
        {
            Assert.Contains($"data-uygulama=\"{kimlik}\"", html);
        }

        Assert.DoesNotContain("demo-obis", html);
        Assert.DoesNotContain("demo-yemekhane", html);
        Assert.DoesNotContain("demo-api", html);
        Assert.DoesNotContain("teksifre-ornek", html);

        // Sekmeler ve İntibak'ın genel izinli rolleri (kilitliler işaretli).
        Assert.Matches("aria-current=\"page\"[^>]*>Uygulama erişimi<", html);
        Assert.Contains("Görevler", html);
        Assert.Contains("Şart değerleri", html);
        var intibak = html[html.IndexOf($"data-uygulama=\"{Intibak}\"", StringComparison.Ordinal)..];
        intibak = intibak[..intibak.IndexOf("</section>", StringComparison.Ordinal)];
        foreach (var (rol, durum) in new[]
        {
            ("ogrenci", "acik"), (Komisyon, "acik"), ("bolum_sekreteri", "acik"),
            ("bolum_baskani", "kilitli"), ("fakulte_sekreteri", "kilitli"),
        })
        {
            Assert.Contains($"data-rol=\"{rol}\" data-durum=\"{durum}\"", intibak);
        }

        Assert.Equal(5, System.Text.RegularExpressions.Regex.Matches(intibak, "data-rol=\"").Count);
        Assert.Contains("data-kilit-gerekce", intibak);
    }

    [Fact]
    public async Task Kilitli_roller_kapatilamaz_ve_ekranda_dugmesi_yoktur()
    {
        var o = await OrtamAsync();
        var client = await GirisAsync(o.Fabrika, await BaskanAsync(o.Fabrika));
        var html = await SayfaAsync(client);
        var satir = html[html.IndexOf($"data-rol=\"bolum_baskani\"", StringComparison.Ordinal)..];
        satir = satir[..satir.IndexOf("</li>", StringComparison.Ordinal)];
        Assert.Contains("Kilitli", satir);
        Assert.DoesNotContain("<button", satir);
        Assert.DoesNotContain("Kapat", satir.Replace("kapatılamaz", string.Empty, StringComparison.Ordinal));

        foreach (var rol in BolumErisimi.KilitliRoller)
        {
            var sonuc = await SonucAsync(client, await GonderAsync(client, "Kapat", Intibak, rol));
            Assert.Contains("erişimi kapatılamaz", sonuc);
            await KayitAsync(o.Fabrika, DenetimOlayi.BolumYonetimReddedildi, $"rol={rol}; sonuc=reddedildi; neden=kilitli-rol");
        }

        Assert.Empty(await KisitlarAsync(o.Fabrika));
    }

    [Fact]
    public async Task Genel_listede_olmayan_rol_ne_kapatilir_ne_acilir()
    {
        var o = await OrtamAsync();
        var client = await GirisAsync(o.Fabrika, await BaskanAsync(o.Fabrika));
        foreach (var islem in new[] { "Kapat", "Ac" })
        {
            var sonuc = await SonucAsync(client, await GonderAsync(client, islem, Intibak, "mudek_komisyonu"));
            Assert.Contains("genel izinli rolleri arasında değil", sonuc);
        }

        Assert.Empty(await KisitlarAsync(o.Fabrika));
        await KayitAsync(o.Fabrika, DenetimOlayi.BolumYonetimReddedildi, "neden=rol-listede-yok");
    }

    [Theory]
    [InlineData("demo-obis")]
    [InlineData("demo-yemekhane")]
    [InlineData("demo-api")]
    [InlineData("teksifre-ornek")]
    [InlineData("bilinmeyen-otomasyonu")]
    public async Task Kampus_demo_API_TekSifre_ve_bilinmeyen_istemci_POSTla_istense_de_reddedilir(string uygulama)
    {
        var o = await OrtamAsync();
        var client = await GirisAsync(o.Fabrika, await BaskanAsync(o.Fabrika));
        foreach (var islem in new[] { "Kapat", "Ac" })
        {
            var sonuc = await SonucAsync(client, await GonderAsync(client, islem, uygulama, "ogrenci"));
            Assert.Contains("Bu uygulama için erişim ayarlanamaz", sonuc);
        }

        Assert.Empty(await KisitlarAsync(o.Fabrika));
        await KayitAsync(o.Fabrika, DenetimOlayi.BolumYonetimReddedildi, "neden=kapsam-disi");
    }

    [Fact]
    public void TekSifre_isaretli_istemci_otomasyon_kimligi_tasisa_bile_kapsam_disidir()
    {
        var isaretli = ImmutableDictionary<string, JsonElement>.Empty.Add(
            TekSifreBaslangici.KaynakOzelligi, JsonSerializer.SerializeToElement(TekSifreBaslangici.KaynakDegeri));
        Assert.False(BolumErisimi.KapsamdaMi(Intibak, isaretli));
        Assert.True(BolumErisimi.KapsamdaMi(Intibak, ImmutableDictionary<string, JsonElement>.Empty));
        Assert.False(BolumErisimi.KapsamdaMi(Istemciler.DemoObisClientId, ImmutableDictionary<string, JsonElement>.Empty));
        Assert.Equal(11, BolumErisimi.OtomasyonKimlikleri.Count);
    }

    [Fact]
    public async Task Fakulte_ve_bolum_istekten_alinmaz_baska_bolumun_kaydi_degistirilemez()
    {
        var o = await OrtamAsync();
        var baskan = await BaskanAsync(o.Fabrika);
        var client = await GirisAsync(o.Fabrika, baskan);
        var token = SelcukIdentityFactory.AntiforgeryTokenAl(
            await client.GetStringAsync($"{Sayfa}?onayUygulama={Intibak}&onayRol={Komisyon}"));
        await SonucAsync(client, await GonderAsync(client, "Kapat", Intibak, Komisyon, token,
            new Dictionary<string, string> { ["bolum"] = DigerBolum, ["fakulte"] = "Başka Fakülte", ["Bolum"] = DigerBolum }));

        var satir = Assert.Single(await KisitlarAsync(o.Fabrika));
        Assert.Equal((Fakulte, Bolum, Intibak, Komisyon, baskan.Id), (satir.Fakulte, satir.Bolum, satir.ClientId, satir.Rol, satir.KapatanKullaniciId));

        // Başka bölümün kapattığı bir erişim, bu başkanın "Aç" isteğiyle (başka bölüm değeri gönderilse de) silinemez.
        await using (var scope = o.Fabrika.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            db.BolumErisimKisitlari.Add(new BolumErisimKisiti
            {
                Fakulte = Fakulte, Bolum = DigerBolum, ClientId = Intibak, Rol = "ogrenci", KapatanKullaniciId = "baska",
                KapatmaZamaniUtc = DateTime.UtcNow,
            });
            await db.SaveChangesAsync();
        }

        await SonucAsync(client, await GonderAsync(client, "Ac", Intibak, "ogrenci", token,
            new Dictionary<string, string> { ["bolum"] = DigerBolum }));
        Assert.Equal(2, (await KisitlarAsync(o.Fabrika)).Count);
    }

    [Fact]
    public async Task Onay_adimi_GET_ile_hicbir_sey_degistirmez_ve_istek_metnini_yansitmaz()
    {
        var o = await OrtamAsync();
        var client = await GirisAsync(o.Fabrika, await BaskanAsync(o.Fabrika));
        var onay = await SayfaAsync(client, $"{Sayfa}?onayUygulama={Intibak}&onayRol={Komisyon}");
        Assert.Contains("data-onay", onay);
        Assert.Empty(await KisitlarAsync(o.Fabrika));

        // Kilitli rol veya bilinmeyen değer için onay adımı açılmaz; sayfaya yazılmaz.
        var sahte = "<script>alert(1)</script>";
        var html = await SayfaAsync(client, $"{Sayfa}?onayUygulama={Intibak}&onayRol={Uri.EscapeDataString(sahte)}");
        Assert.DoesNotContain("data-onay", html);
        Assert.DoesNotContain(sahte, html);
        Assert.DoesNotContain("data-onay", await SayfaAsync(client, $"{Sayfa}?onayUygulama={Intibak}&onayRol=bolum_baskani"));
    }

    // ---- Kapatma: erişim kararı, oturumlar, sayım ----

    [Fact]
    public async Task Kapatinca_bolumdeki_kisi_authorizeda_403_ve_ek_satir_alir_token_ve_refresh_reddedilir()
    {
        var o = await OrtamAsync();
        var baskan = await BaskanAsync(o.Fabrika);
        var komisyon = await KisiAsync(o.Fabrika, Bolum, [Roller.Akademisyen, Komisyon]);
        var komisyonIstemci = await GirisAsync(o.Fabrika, komisyon);
        var sir = o.Sirlar[Intibak];

        var token = await IntibakaGirAsync(komisyonIstemci, sir);
        var refresh = token.GetProperty("refresh_token").GetString()!;
        var (bekleyenKod, bekleyenPkce) = await KodAlAsync(komisyonIstemci);

        var baskanIstemci = await GirisAsync(o.Fabrika, baskan);
        var (sonuc, sayi) = await KapatAsync(baskanIstemci, Intibak, Komisyon);
        Assert.Equal(1, sayi);
        Assert.Contains("Bölüm için kapalı", sonuc);
        Assert.Contains("1 kişi etkilendi", sonuc);

        // Authorize: 403 + ek satır (kimlik sunucusunun erişim reddedildi ekranı).
        var authorize = await AuthorizeAsync(komisyonIstemci);
        Assert.Equal(HttpStatusCode.Forbidden, authorize.StatusCode);
        var html = WebUtility.HtmlDecode(await authorize.Content.ReadAsStringAsync());
        Assert.Contains("Bölümün bu uygulamaya erişimi kapattı. Bilgi için bölüm başkanlığına başvur.", html);
        Assert.DoesNotContain("Bu sayfayı açma yetkin yok", html); // genel cümle kısıt cümlesine çelişir, çıkmaz
        Assert.Contains("Erişim reddedildi", html);

        // Daha önce alınmış kod ve refresh token artık geçmez.
        var kodYaniti = await KodlaTokenAsync(komisyonIstemci, sir, bekleyenKod, bekleyenPkce.Verifier);
        Assert.Equal(HttpStatusCode.BadRequest, kodYaniti.StatusCode);
        Assert.Equal(Errors.InvalidGrant, (await JsonAsync(kodYaniti)).GetProperty("error").GetString());
        var yenile = await YenileAsync(komisyonIstemci, sir, refresh);
        Assert.Equal(HttpStatusCode.BadRequest, yenile.StatusCode);
        Assert.Equal(Errors.InvalidGrant, (await JsonAsync(yenile)).GetProperty("error").GetString());

        // Denetim: erişim reddi bölüm kısıtı nedeniyle yazılır; kapatma olayı sayıları taşır.
        var red = await KayitAsync(o.Fabrika, DenetimOlayi.IstemciErisimiReddedildi, "uc=authorize; neden=bolum_kisiti");
        Assert.Equal((komisyon.Id, Intibak), (red.KullaniciId, red.IstemciId));
        var kapatma = await KayitAsync(o.Fabrika, DenetimOlayi.BolumErisimKapatildi, $"rol={Komisyon}");
        Assert.Equal(baskan.Id, kapatma.KullaniciId);
        Assert.Equal(Intibak, kapatma.IstemciId);
        Assert.Equal($"bolum={Bolum}; fakulte={Fakulte}; client_id={Intibak}; rol={Komisyon}; etkilenen_kisi=1; kapatilan_oturum=1; sonuc=basarili",
            kapatma.Ayrinti);
    }

    [Fact]
    public async Task Rol_yoklugundan_gelen_ret_eskisi_gibi_istemciye_access_denied_doner_ek_satir_yok()
    {
        var o = await OrtamAsync();
        var hoca = await KisiAsync(o.Fabrika, Bolum, [Roller.Akademisyen]);
        var yanit = await AuthorizeAsync(await GirisAsync(o.Fabrika, hoca));
        Assert.Equal(HttpStatusCode.Redirect, yanit.StatusCode);
        Assert.Equal(Errors.AccessDenied, QueryHelpers.ParseQuery(yanit.Headers.Location!.Query)[Parameters.Error].ToString());
        var kayit = await KayitAsync(o.Fabrika, DenetimOlayi.IstemciErisimiReddedildi, "uc=authorize");
        Assert.DoesNotContain("bolum_kisiti", kayit.Ayrinti);
    }

    [Fact]
    public async Task Erisim_reddedildi_ekraninda_genel_cumle_yalnizca_kisit_disi_retlerde_cikar()
    {
        var o = await OrtamAsync();
        const string Genel = "Bu sayfayı açma yetkin yok. Yetki gerekiyorsa birim yöneticine başvur.";
        const string Kisit = "Bölümün bu uygulamaya erişimi kapattı. Bilgi için bölüm başkanlığına başvur.";

        // Kısıt reddi: yalnızca kısıt cümlesi, genel cümle yok.
        var baskan = await BaskanAsync(o.Fabrika);
        var komisyon = await KisiAsync(o.Fabrika, Bolum, [Komisyon]);
        await KapatAsync(await GirisAsync(o.Fabrika, baskan), Intibak, Komisyon);
        var kisitli = WebUtility.HtmlDecode(await (await AuthorizeAsync(await GirisAsync(o.Fabrika, komisyon))).Content.ReadAsStringAsync());
        Assert.Contains(Kisit, kisitli);
        Assert.Contains("data-bolum-kisiti", kisitli);
        Assert.DoesNotContain(Genel, kisitli);

        // Başka retler: bölüm başkanı olmayan kişi yönetim sayfasında 403 görür; genel cümle aynen çıkar, kısıt cümlesi çıkmaz.
        var hoca = await KisiAsync(o.Fabrika, Bolum, [Roller.Akademisyen]);
        var yonetim = WebUtility.HtmlDecode(await SayfaAsync(await GirisAsync(o.Fabrika, hoca), Sayfa, HttpStatusCode.Forbidden));
        Assert.Contains(Genel, yonetim);
        Assert.DoesNotContain("data-bolum-kisiti", yonetim);
        Assert.DoesNotContain(Kisit, yonetim);

        // /Account/AccessDenied (kısıt bağlamı yok): genel cümle.
        var acik = WebUtility.HtmlDecode(await SayfaAsync(o.Fabrika.HttpsIstemcisi(), "/Account/AccessDenied"));
        Assert.Contains(Genel, acik);
        Assert.DoesNotContain("data-bolum-kisiti", acik);
    }

    [Fact]
    public async Task Baska_bolum_baska_fakulte_bolumsuz_ve_baska_acik_rolu_olan_etkilenmez_uygulamalarimda_kart_gizlenir()
    {
        var o = await OrtamAsync();
        var baskan = await BaskanAsync(o.Fabrika);
        var etkilenen = await KisiAsync(o.Fabrika, Bolum, [Roller.Akademisyen, Komisyon]);
        var digerBolum = await KisiAsync(o.Fabrika, DigerBolum, [Roller.Akademisyen, Komisyon]);
        var digerFakulte = await KisiAsync(o.Fabrika, Bolum, [Roller.Akademisyen, Komisyon], fakulte: "Başka Fakülte");
        var bolumsuz = await KisiAsync(o.Fabrika, null, [Roller.Akademisyen, Komisyon]);
        var baskaAcikRol = await KisiAsync(o.Fabrika, Bolum, [Roller.Akademisyen, Komisyon, Roller.BolumSekreteri]);

        var baskanIstemci = await GirisAsync(o.Fabrika, baskan);
        var (_, sayi) = await KapatAsync(baskanIstemci, Intibak, Komisyon);
        Assert.Equal(1, sayi); // yalnızca bölümün, başka açık rolü olmayan tek kişisi

        const string Kart = "İntibak Otomasyonu";
        var etkilenenIstemci = await GirisAsync(o.Fabrika, etkilenen);
        Assert.DoesNotContain(Kart, await SayfaAsync(etkilenenIstemci, "/"));
        Assert.Equal(HttpStatusCode.Forbidden, (await AuthorizeAsync(etkilenenIstemci)).StatusCode);

        foreach (var kisi in new[] { digerBolum, digerFakulte, bolumsuz, baskaAcikRol })
        {
            var istemci = await GirisAsync(o.Fabrika, kisi);
            Assert.Contains(Kart, await SayfaAsync(istemci, "/"));
            Assert.Equal(HttpStatusCode.OK, (await AuthorizeAsync(istemci)).StatusCode); // onay ekranı: giriş serbest
        }
    }

    [Fact]
    public async Task Etkilenen_kisi_sayisi_baska_acik_rolu_olanlari_saymaz_ve_rol_basina_kisi_sayisi_dogrudur()
    {
        var o = await OrtamAsync();
        var baskan = await BaskanAsync(o.Fabrika);
        for (var i = 0; i < 3; i++)
        {
            await KisiAsync(o.Fabrika, Bolum, [Roller.Akademisyen, Komisyon]);
        }

        await KisiAsync(o.Fabrika, Bolum, [Roller.Akademisyen, Komisyon, Roller.BolumSekreteri]);
        await KisiAsync(o.Fabrika, DigerBolum, [Roller.Akademisyen, Komisyon]); // başka bölüm sayılmaz

        var client = await GirisAsync(o.Fabrika, baskan);
        var html = await SayfaAsync(client);
        var intibak = html[html.IndexOf($"data-uygulama=\"{Intibak}\"", StringComparison.Ordinal)..];
        intibak = intibak[..intibak.IndexOf("</section>", StringComparison.Ordinal)];
        Assert.Matches($"data-rol=\"{Komisyon}\"[\\s\\S]*?data-kisi>4<", intibak);
        Assert.Matches("data-rol=\"bolum_sekreteri\"[\\s\\S]*?data-kisi>1<", intibak);
        Assert.Matches("data-rol=\"bolum_baskani\"[\\s\\S]*?data-kisi>1<", intibak);

        // Komisyon rolü kapanınca yalnızca üç kişi erişimini tamamen kaybeder (dördüncünün sekreter rolü açık).
        var (_, sayi) = await KapatAsync(client, Intibak, Komisyon);
        Assert.Equal(3, sayi);
        await KayitAsync(o.Fabrika, DenetimOlayi.BolumErisimKapatildi, "etkilenen_kisi=3");
    }

    [Fact]
    public async Task Kapatma_yalnizca_o_uygulamadaki_oturumu_kapatir_BackChannel_Logout_gider_kimlik_sunucusu_ve_digerleri_acik_kalir()
    {
        var o = await OrtamAsync();
        var baskan = await BaskanAsync(o.Fabrika);
        var komisyon = await KisiAsync(o.Fabrika, Bolum, [Roller.Akademisyen, Komisyon]);
        var komisyonIstemci = await GirisAsync(o.Fabrika, komisyon);
        await IntibakaGirAsync(komisyonIstemci, o.Sirlar[Intibak]);
        var oturumlar = await o.Fabrika.IstemciOturumlariAsync(komisyon.Id);
        var intibakOturumu = Assert.Single(oturumlar, x => x.ClientId == Intibak);
        Assert.Null(intibakOturumu.KapanmaZamani);
        // Aynı kullanıcının başka bir uygulamadaki oturumu (bu rolün erişimini kapatmakla ilgisi yok).
        await o.Fabrika.IstemciOturumuEkleAsync("baska-sid", komisyon.Id, Istemciler.MezuniyetOtomasyonuClientId);
        var oncekiIstek = o.Fabrika.BackChannel.Istekler.Count;

        await KapatAsync(await GirisAsync(o.Fabrika, baskan), Intibak, Komisyon);

        var sonra = await o.Fabrika.IstemciOturumlariAsync(komisyon.Id);
        Assert.NotNull(sonra.Single(x => x.ClientId == Intibak).KapanmaZamani);
        Assert.Null(sonra.Single(x => x.ClientId == Istemciler.MezuniyetOtomasyonuClientId).KapanmaZamani);

        var gonderilen = o.Fabrika.BackChannel.Istekler.Skip(oncekiIstek).ToList();
        var istek = Assert.Single(gonderilen);
        Assert.Equal(5301, istek.Adres.Port);
        var logoutToken = OidcYardimcisi.JwtGovdesi(istek.Form["logout_token"]);
        Assert.Equal(komisyon.Id, logoutToken.GetProperty("sub").GetString());
        Assert.Equal(intibakOturumu.Sid, logoutToken.GetProperty("sid").GetString());
        Assert.Equal(Intibak, logoutToken.GetProperty("aud").GetString());

        // Kimlik sunucusu oturumu açık kalır (Uygulamalarım hâlâ açılır).
        Assert.Equal(HttpStatusCode.OK, (await komisyonIstemci.GetAsync("/")).StatusCode);
    }

    [Fact]
    public async Task Yeniden_acinca_erisim_geri_gelir_hicbir_oturum_kapatilmaz_ve_denetim_yazilir()
    {
        var o = await OrtamAsync();
        var baskan = await BaskanAsync(o.Fabrika);
        var komisyon = await KisiAsync(o.Fabrika, Bolum, [Roller.Akademisyen, Komisyon]);
        var komisyonIstemci = await GirisAsync(o.Fabrika, komisyon);
        var baskanIstemci = await GirisAsync(o.Fabrika, baskan);
        await KapatAsync(baskanIstemci, Intibak, Komisyon);
        Assert.Equal(HttpStatusCode.Forbidden, (await AuthorizeAsync(komisyonIstemci)).StatusCode);

        // Kapalıyken satırda "Aç" vardır; "Kapat" yoktur.
        var html = await SayfaAsync(baskanIstemci);
        var satir = html[html.IndexOf($"data-rol=\"{Komisyon}\"", StringComparison.Ordinal)..];
        satir = satir[..satir.IndexOf("</li>", StringComparison.Ordinal)];
        Assert.Contains("data-durum=\"kapali\"", satir);
        Assert.Contains("Bölüm için kapalı", satir);

        var oncekiIstek = o.Fabrika.BackChannel.Istekler.Count;
        var sonuc = await SonucAsync(baskanIstemci, await GonderAsync(baskanIstemci, "Ac", Intibak, Komisyon));
        Assert.Contains("yeniden açıldı", sonuc);
        Assert.Empty(await KisitlarAsync(o.Fabrika));
        Assert.Equal(oncekiIstek, o.Fabrika.BackChannel.Istekler.Count);
        Assert.All(await o.Fabrika.IstemciOturumlariAsync(komisyon.Id), x => Assert.Null(x.KapanmaZamani));

        var yanit = await AuthorizeAsync(komisyonIstemci);
        Assert.Equal(HttpStatusCode.OK, yanit.StatusCode); // onay ekranı (erişim var)
        Assert.DoesNotContain("erişimi kapattı", WebUtility.HtmlDecode(await yanit.Content.ReadAsStringAsync()));

        var acildi = await KayitAsync(o.Fabrika, DenetimOlayi.BolumErisimAcildi, $"rol={Komisyon}");
        Assert.Equal(baskan.Id, acildi.KullaniciId);
        Assert.Equal($"bolum={Bolum}; fakulte={Fakulte}; client_id={Intibak}; rol={Komisyon}; kapatilan_oturum=0; sonuc=basarili", acildi.Ayrinti);
    }

    [Fact]
    public async Task Zaten_kapali_veya_zaten_acik_erisim_degisiklik_yapmaz()
    {
        var o = await OrtamAsync();
        var client = await GirisAsync(o.Fabrika, await BaskanAsync(o.Fabrika));
        Assert.Contains("zaten açık", await SonucAsync(client, await GonderAsync(client, "Ac", Intibak, Komisyon)));
        await KapatAsync(client, Intibak, Komisyon);
        Assert.Contains("zaten kapalı", await SonucAsync(client, await GonderAsync(client, "Kapat", Intibak, Komisyon)));
        Assert.Single(await KisitlarAsync(o.Fabrika));
    }

    [Fact]
    public async Task Kapatma_baska_bolumun_ayni_roldeki_kisisinin_oturumunu_kapatmaz()
    {
        var o = await OrtamAsync();
        var baskan = await BaskanAsync(o.Fabrika);
        var diger = await KisiAsync(o.Fabrika, DigerBolum, [Roller.Akademisyen, Komisyon]);
        var digerIstemci = await GirisAsync(o.Fabrika, diger);
        var sir = o.Sirlar[Intibak];
        var refresh = (await IntibakaGirAsync(digerIstemci, sir)).GetProperty("refresh_token").GetString()!;

        await KapatAsync(await GirisAsync(o.Fabrika, baskan), Intibak, Komisyon);

        Assert.All(await o.Fabrika.IstemciOturumlariAsync(diger.Id), x => Assert.Null(x.KapanmaZamani));
        Assert.Equal(HttpStatusCode.OK, (await YenileAsync(digerIstemci, sir, refresh)).StatusCode);
    }

    // ---- Migration ----

    [Fact]
    public async Task Migration_SQLite_uzerinde_uygulanir_ve_ayni_bolum_istemci_rol_iki_kez_yazilamaz()
    {
        await using var baglanti = new SqliteConnection("Data Source=:memory:");
        await baglanti.OpenAsync();
        await using var db = new ApplicationDbContext(
            new DbContextOptionsBuilder<ApplicationDbContext>().UseSqlite(baglanti).Options);
        // Yalnızca bu turun migration'ı: önceki migration'ların nvarchar(max) türlerini SQLite okuyamaz.
        foreach (var komut in db.GetService<IMigrationsSqlGenerator>().Generate(new BolumErisimKisitlari().UpOperations))
        {
            await db.Database.ExecuteSqlRawAsync(komut.CommandText);
        }

        BolumErisimKisiti Kisit(int id, string bolum = Bolum) => new()
        {
            Id = id, Fakulte = Fakulte, Bolum = bolum, ClientId = Intibak, Rol = Komisyon,
            KapatanKullaniciId = "deneme", KapatmaZamaniUtc = DateTime.UtcNow,
        };
        db.BolumErisimKisitlari.Add(Kisit(1));
        db.BolumErisimKisitlari.Add(Kisit(2, DigerBolum)); // başka bölüm aynı erişimi kapatabilir
        await db.SaveChangesAsync();
        db.BolumErisimKisitlari.Add(Kisit(3));
        await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
    }
}
