using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using Microsoft.AspNetCore.Identity;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using OpenIddict.Abstractions;
using Selcuk.Identity.Data;
using Selcuk.Identity.Data.Migrations;
using Selcuk.Identity.Yonetim;
using Selcuk.Sartlar;
using static OpenIddict.Abstractions.OpenIddictConstants;

namespace Selcuk.Identity.Tests;

/// <summary>
/// Bölüm şart değerleri (R20): Bölüm yönetimi > Şart değerleri ekranı, doğrulama, denetim ve otomasyonların kullandığı
/// korumalı okuma ucu (client_credentials). Ağa çıkılmaz; her test kendi sunucusunu kurar.
/// </summary>
public sealed class BolumSartTests : IDisposable
{
    private const string Sayfa = "/Yonetim/Bolum/Sartlar";
    private const string Fakulte = "Teknoloji Fakültesi";
    private const string Bolum = "Bilgisayar Mühendisliği";
    private const string DigerBolum = "Makine Mühendisliği";
    private const string Mezuniyet = "mezuniyet-otomasyonu";
    private const string Cap = "cap-yandal-otomasyonu";

    private readonly List<SelcukIdentityFactory> _fabrikalar = [];

    public void Dispose() => _fabrikalar.ForEach(f => f.Dispose());

    private SelcukIdentityFactory Fabrika()
    {
        var factory = new SelcukIdentityFactory();
        _fabrikalar.Add(factory);
        return factory;
    }

    private sealed record Kisi(string Id, string KullaniciAdi, string Sifre);

    private static async Task<T> HizmetAsync<T>(SelcukIdentityFactory factory, Func<IServiceProvider, Task<T>> islem)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        return await islem(scope.ServiceProvider);
    }

    private static Task<Kisi> KisiAsync(SelcukIdentityFactory factory, string? bolum, params string[] roller) =>
        HizmetAsync(factory, async s =>
        {
            var userManager = s.GetRequiredService<UserManager<ApplicationUser>>();
            var ad = $"t.{Guid.NewGuid():N}"[..14];
            var sifre = $"Aa1{Guid.NewGuid():N}";
            var user = new ApplicationUser
            {
                UserName = ad, Email = ad + "@test.local", EmailConfirmed = true, AdSoyad = "Deneme Kişi",
                Fakulte = Fakulte, Bolum = bolum,
            };
            Assert.True((await userManager.CreateAsync(user, sifre)).Succeeded);
            Assert.True((await userManager.AddToRolesAsync(user, roller)).Succeeded);
            return new Kisi(user.Id, ad, sifre);
        });

    private static Task<Kisi> BaskanAsync(SelcukIdentityFactory factory, string? bolum = Bolum) =>
        KisiAsync(factory, bolum, Roller.Akademisyen, Roller.BolumBaskani);

    private static async Task<HttpClient> GirisAsync(SelcukIdentityFactory factory, Kisi kisi)
    {
        var client = factory.HttpsIstemcisi();
        Assert.Equal(HttpStatusCode.Redirect,
            (await SelcukIdentityFactory.GirisYapAsync(client, kisi.KullaniciAdi, kisi.Sifre)).StatusCode);
        return client;
    }

    private static async Task<string> SayfaAsync(HttpClient client, HttpStatusCode durum = HttpStatusCode.OK)
    {
        var yanit = await client.GetAsync(Sayfa);
        Assert.Equal(durum, yanit.StatusCode);
        return WebUtility.HtmlDecode(await yanit.Content.ReadAsStringAsync());
    }

    private static async Task<HttpResponseMessage> GonderAsync(
        HttpClient client, string islem, string uygulama, string anahtar, string? deger = null, string? token = null,
        IDictionary<string, string>? ek = null)
    {
        token ??= SelcukIdentityFactory.AntiforgeryTokenAl(await client.GetStringAsync(Sayfa));
        var alanlar = new Dictionary<string, string>
        {
            ["uygulama"] = uygulama, ["anahtar"] = anahtar, ["__RequestVerificationToken"] = token,
        };
        if (deger is not null)
        {
            alanlar["deger"] = deger;
        }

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
        var yonlendirilen = await client.GetAsync(yanit.Headers.Location!.OriginalString.Split('#')[0]);
        return WebUtility.HtmlDecode(await yonlendirilen.Content.ReadAsStringAsync());
    }

    private static Task<List<BolumSartDegeri>> DegerlerAsync(SelcukIdentityFactory factory) =>
        HizmetAsync(factory, s => s.GetRequiredService<ApplicationDbContext>().BolumSartDegerleri.AsNoTracking().ToListAsync());

    private static async Task<DenetimKaydi> KayitAsync(SelcukIdentityFactory factory, DenetimOlayi olay, string icerik)
    {
        var kayitlar = await factory.DenetimKayitlariAsync(
            k => k.Any(x => x.OlayTuru == olay && x.Ayrinti!.Contains(icerik, StringComparison.Ordinal)));
        return kayitlar.First(x => x.OlayTuru == olay && x.Ayrinti!.Contains(icerik, StringComparison.Ordinal));
    }

    // ---- Yetki ----

    [Fact]
    public async Task Baskan_olmayan_ekrana_ve_POSTa_erisemez_ve_ret_kaydedilir()
    {
        var factory = Fabrika();
        var hoca = await KisiAsync(factory, Bolum, Roller.Akademisyen, Roller.Danisman);
        var anonim = factory.HttpsIstemcisi();
        Assert.Equal(HttpStatusCode.Redirect, (await anonim.GetAsync(Sayfa)).StatusCode);

        var client = await GirisAsync(factory, hoca);
        var html = await SayfaAsync(client, HttpStatusCode.Forbidden);
        Assert.DoesNotContain("data-uygulama", html);

        // Antiforgery token başka bir sayfadan alınır; yetkisiz kullanıcının POST'u yine reddedilir.
        var token = SelcukIdentityFactory.AntiforgeryTokenAl(await client.GetStringAsync("/Account/SifreDegistir"));
        var yanit = await GonderAsync(client, "Kaydet", Mezuniyet, "GerekenAkts", "250", token);
        Assert.Equal(HttpStatusCode.Forbidden, yanit.StatusCode);
        Assert.Empty(await DegerlerAsync(factory));
        await KayitAsync(factory, DenetimOlayi.BolumYonetimReddedildi, "neden=baskan-degil");
    }

    [Fact]
    public async Task Bolumu_bos_baskan_degistiremez()
    {
        var factory = Fabrika();
        var baskan = await BaskanAsync(factory, bolum: null);
        var client = await GirisAsync(factory, baskan);
        Assert.Contains("Bölüm bilgin bulunamadı.", await SayfaAsync(client));
        var token = SelcukIdentityFactory.AntiforgeryTokenAl(await client.GetStringAsync("/Account/SifreDegistir"));
        Assert.Equal(HttpStatusCode.Forbidden, (await GonderAsync(client, "Kaydet", Mezuniyet, "GerekenAkts", "250", token)).StatusCode);
        Assert.Empty(await DegerlerAsync(factory));
        await KayitAsync(factory, DenetimOlayi.BolumYonetimReddedildi, "neden=bolum-yok");
    }

    [Fact]
    public async Task Antiforgery_token_olmadan_POST_reddedilir()
    {
        var factory = Fabrika();
        var client = await GirisAsync(factory, await BaskanAsync(factory));
        var yanit = await client.PostAsync($"{Sayfa}?handler=Kaydet", new FormUrlEncodedContent(
            new Dictionary<string, string> { ["uygulama"] = Mezuniyet, ["anahtar"] = "GerekenAkts", ["deger"] = "250" }));
        Assert.Equal(HttpStatusCode.BadRequest, yanit.StatusCode);
        Assert.Empty(await DegerlerAsync(factory));
    }

    // ---- Kaydetme, bölüm sınırı ----

    [Fact]
    public async Task Baskan_degeri_kaydeder_varsayilan_ve_bolum_kaynagi_gorunur_ve_denetim_yazilir()
    {
        var factory = Fabrika();
        var baskan = await BaskanAsync(factory);
        var client = await GirisAsync(factory, baskan);

        var liste = await SayfaAsync(client);
        Assert.Matches($"data-uygulama=\"{Mezuniyet}\"[\\s\\S]*?data-sart=\"GerekenAkts\"[\\s\\S]*?data-varsayilan>240 AKTS<[\\s\\S]*?data-gecerli>240 AKTS<[\\s\\S]*?data-kaynak>Varsayılan<", liste);

        var html = await SonucAsync(client, await GonderAsync(client, "Kaydet", Mezuniyet, "GerekenAkts", "250"));
        Assert.Contains("250 AKTS olarak kaydedildi", html);
        Assert.Matches($"data-uygulama=\"{Mezuniyet}\"[\\s\\S]*?data-sart=\"GerekenAkts\"[\\s\\S]*?data-varsayilan>240 AKTS<[\\s\\S]*?data-gecerli>250 AKTS<[\\s\\S]*?data-kaynak>Bölüm<", html);
        Assert.Contains("Bölüm değeri", html);

        var satir = Assert.Single(await DegerlerAsync(factory));
        Assert.Equal((Fakulte, Bolum, Mezuniyet, "GerekenAkts", "250"), (satir.Fakulte, satir.Bolum, satir.Uygulama, satir.Anahtar, satir.Deger));
        Assert.Equal(baskan.Id, satir.DegistirenKullaniciId);

        var kayit = await KayitAsync(factory, DenetimOlayi.BolumSartDegistirildi, "anahtar=GerekenAkts");
        Assert.Equal($"bolum={Bolum}; fakulte={Fakulte}; uygulama={Mezuniyet}; anahtar=GerekenAkts; eski=240; yeni=250; sonuc=basarili", kayit.Ayrinti);
        Assert.Equal(baskan.Id, kayit.KullaniciId);
        Assert.Equal(DenetimSonucu.Basarili, kayit.Sonuc);
    }

    [Fact]
    public async Task Ondalik_virgullu_ve_oran_yuzde_olarak_girilir_ve_degismez_biciminde_saklanir()
    {
        var factory = Fabrika();
        var client = await GirisAsync(factory, await BaskanAsync(factory));

        await SonucAsync(client, await GonderAsync(client, "Kaydet", Mezuniyet, "GnoAltSiniri", "2,25"));
        await SonucAsync(client, await GonderAsync(client, "Kaydet", "mudek-otomasyonu", "DersCiktisiBasariEsigi", "65"));
        var html = await SonucAsync(client, await GonderAsync(client, "Kaydet", Cap, "Cap:BasvuruGnoAltSiniri", "3.5"));

        var degerler = (await DegerlerAsync(factory)).ToDictionary(d => d.Anahtar, d => d.Deger);
        Assert.Equal("2.25", degerler["GnoAltSiniri"]);
        Assert.Equal("0.65", degerler["DersCiktisiBasariEsigi"]);
        Assert.Equal("3.50", degerler["Cap:BasvuruGnoAltSiniri"]);
        Assert.Contains("%65", html);
        Assert.Contains("2,25", html);
    }

    [Fact]
    public async Task Baska_bolumun_degeri_degistirilemez_form_alani_degistirilse_bile()
    {
        var factory = Fabrika();
        var baskan = await BaskanAsync(factory);
        var diger = await BaskanAsync(factory, DigerBolum);
        var client = await GirisAsync(factory, baskan);
        var digerClient = await GirisAsync(factory, diger);

        // Form bölüm ve fakülte alanlarıyla oynansa bile yazılan satır başkanın kendi bölümüne aittir.
        await SonucAsync(client, await GonderAsync(client, "Kaydet", Mezuniyet, "GerekenAkts", "260", ek: new Dictionary<string, string>
        {
            ["bolum"] = DigerBolum, ["fakulte"] = "Mühendislik Fakültesi", ["Bolum"] = DigerBolum, ["Fakulte"] = "Mühendislik Fakültesi",
        }));
        var satir = Assert.Single(await DegerlerAsync(factory));
        Assert.Equal((Fakulte, Bolum), (satir.Fakulte, satir.Bolum));

        // Diğer bölümün başkanı kendi ekranında bu değeri görmez; kendi değerini yazınca ayrı satır olur.
        var digerListe = await SayfaAsync(digerClient);
        Assert.DoesNotContain("260", digerListe);
        await SonucAsync(digerClient, await GonderAsync(digerClient, "Kaydet", Mezuniyet, "GerekenAkts", "270"));
        var satirlar = await DegerlerAsync(factory);
        Assert.Equal(2, satirlar.Count);
        Assert.Equal("260", satirlar.Single(d => d.Bolum == Bolum).Deger);
        Assert.Equal("270", satirlar.Single(d => d.Bolum == DigerBolum).Deger);

        // Varsayılana dönmek de yalnızca kendi bölümünün satırını siler.
        await SonucAsync(digerClient, await GonderAsync(digerClient, "Varsayilan", Mezuniyet, "GerekenAkts",
            ek: new Dictionary<string, string> { ["bolum"] = Bolum }));
        Assert.Equal("260", Assert.Single(await DegerlerAsync(factory)).Deger);
    }

    // ---- Doğrulama ----

    [Theory]
    [InlineData(Mezuniyet, "GerekenAkts", "179", "gecersiz-deger")]
    [InlineData(Mezuniyet, "GerekenAkts", "301", "gecersiz-deger")]
    [InlineData(Mezuniyet, "GerekenAkts", "abc", "gecersiz-deger")]
    [InlineData(Mezuniyet, "GerekenAkts", "", "gecersiz-deger")]
    [InlineData(Mezuniyet, "GerekenAkts", "240,5", "gecersiz-deger")]
    [InlineData(Mezuniyet, "GnoAltSiniri", "1,95", "gecersiz-deger")]
    [InlineData(Mezuniyet, "GnoAltSiniri", "4,05", "gecersiz-deger")]
    [InlineData(Mezuniyet, "GnoAltSiniri", "2,03", "gecersiz-deger")]
    [InlineData(Cap, "Cap:Kontenjan", "0", "gecersiz-deger")]
    [InlineData(Cap, "Cap:BasariYuzdesiUstSiniri", "21", "gecersiz-deger")]
    [InlineData("mudek-otomasyonu", "DersCiktisiBasariEsigi", "35", "gecersiz-deger")]
    [InlineData("mudek-otomasyonu", "DersCiktisiBasariEsigi", "62", "gecersiz-deger")]
    [InlineData("sinav-analizi-otomasyonu", "GecmeNotu", "AA", "sabit-sart")]
    [InlineData("bolum-kurul-otomasyonu", "YeterSayiOrani", "60", "sabit-sart")]
    [InlineData("iskur-otomasyonu", "AylikEnFazlaDevamSaati", "80", "sabit-sart")]
    [InlineData(Mezuniyet, "YokBoyleBirSart", "1", "bilinmeyen-sart")]
    [InlineData("yok-otomasyonu", "GerekenAkts", "250", "bilinmeyen-uygulama")]
    public async Task Gecersiz_deger_kaydedilmez_anlasilir_hata_gosterilir_ret_kaydedilir(string uygulama, string anahtar, string deger, string neden)
    {
        var factory = Fabrika();
        var client = await GirisAsync(factory, await BaskanAsync(factory));

        var html = await SonucAsync(client, await GonderAsync(client, "Kaydet", uygulama, anahtar, deger));

        Assert.Contains("bant-hata", html);
        Assert.Empty(await DegerlerAsync(factory));
        var kayit = await KayitAsync(factory, DenetimOlayi.BolumYonetimReddedildi, "neden=" + neden);
        Assert.Equal(DenetimSonucu.Basarisiz, kayit.Sonuc);
        // Girilen metin olduğu gibi yazılmaz.
        Assert.DoesNotContain("yok-otomasyonu", kayit.Ayrinti!);
        Assert.DoesNotContain("YokBoyleBirSart", kayit.Ayrinti!);
    }

    [Fact]
    public async Task Gecersiz_deger_hatasi_sinir_ve_etiketi_soyler()
    {
        var factory = Fabrika();
        var client = await GirisAsync(factory, await BaskanAsync(factory));
        var html = await SonucAsync(client, await GonderAsync(client, "Kaydet", Mezuniyet, "GerekenAkts", "100"));
        Assert.Contains("Gereken toplam AKTS: 180 ile 300 arasında olmalı.", html);
        html = await SonucAsync(client, await GonderAsync(client, "Kaydet", Mezuniyet, "GnoAltSiniri", "xyz"));
        Assert.Contains("Mezuniyet GNO alt sınırı: sayı girmelisin.", html);
    }

    [Fact]
    public async Task Ayni_deger_yeniden_kaydedilirse_degisiklik_yapilmaz_ve_denetim_yazilmaz()
    {
        var factory = Fabrika();
        var client = await GirisAsync(factory, await BaskanAsync(factory));
        var html = await SonucAsync(client, await GonderAsync(client, "Kaydet", Mezuniyet, "GerekenAkts", "240"));
        Assert.Contains("değişiklik yapılmadı", html);
        Assert.Empty(await DegerlerAsync(factory));
        await Task.Delay(300);
        var kayitlar = await factory.DenetimKayitlariAsync(_ => true);
        Assert.DoesNotContain(kayitlar, k => k.OlayTuru is DenetimOlayi.BolumSartDegistirildi);
    }

    // ---- Varsayılana dön ----

    [Fact]
    public async Task Varsayilana_don_satiri_siler_ve_denetim_yazar()
    {
        var factory = Fabrika();
        var client = await GirisAsync(factory, await BaskanAsync(factory));
        await SonucAsync(client, await GonderAsync(client, "Kaydet", Cap, "Cap:Kontenjan", "8"));
        Assert.Single(await DegerlerAsync(factory));
        Assert.Contains("Varsayılana dön", await SayfaAsync(client));

        var html = await SonucAsync(client, await GonderAsync(client, "Varsayilan", Cap, "Cap:Kontenjan"));

        Assert.Contains("varsayılan değere (4 öğrenci) dönüldü", html);
        Assert.Empty(await DegerlerAsync(factory));
        Assert.DoesNotContain("Varsayılana dön", html);
        var kayit = await KayitAsync(factory, DenetimOlayi.BolumSartVarsayilanaDondu, "anahtar=Cap:Kontenjan");
        Assert.Equal($"bolum={Bolum}; fakulte={Fakulte}; uygulama={Cap}; anahtar=Cap:Kontenjan; eski=8; yeni=4; sonuc=basarili", kayit.Ayrinti);

        // Zaten varsayılan olan değerde tekrar basmak değişiklik ve denetim üretmez.
        var tekrar = await SonucAsync(client, await GonderAsync(client, "Varsayilan", Cap, "Cap:Kontenjan"));
        Assert.Contains("zaten varsayılan değerde", tekrar);
    }

    // ---- Kartlar ----

    [Fact]
    public async Task Her_otomasyon_icin_kart_var_sabit_degerler_gerekceyle_salt_okunur()
    {
        var factory = Fabrika();
        var client = await GirisAsync(factory, await BaskanAsync(factory));
        var html = await SayfaAsync(client);

        foreach (var uygulama in SartKatalogu.Tumu)
        {
            Assert.Contains($"data-uygulama=\"{uygulama.UygulamaKimligi}\"", html);
        }

        Assert.Equal(11, SartKatalogu.Tumu.Count);
        Assert.Contains("Bu otomasyonda bölüme göre ayarlanan bir şart değeri yok.", html); // Staj
        Assert.Contains("Değiştirilemez: Harf notu eşiği üniversite genelinde yönetmelikle sabittir.", html);
        Assert.Contains("Şart değerleri örnektir", html);
        // Değiştirilemeyen satırda form yoktur.
        Assert.DoesNotContain("name=\"anahtar\" value=\"GecmeNotu\"", html);
        Assert.DoesNotContain("name=\"anahtar\" value=\"YeterSayiOrani\"", html);
    }

    [Fact]
    public async Task Gorevler_ve_Sart_degerleri_sekmeleri_gorunur()
    {
        var factory = Fabrika();
        var client = await GirisAsync(factory, await BaskanAsync(factory));
        var sartlar = await SayfaAsync(client);
        Assert.Matches("<a(?=[^>]*href=\"/Yonetim/Bolum/Sartlar\")(?=[^>]*aria-current=\"page\")[^>]*>Şart değerleri</a>", sartlar);
        Assert.Contains("href=\"/Yonetim/Bolum\"", sartlar);
        var gorevler = WebUtility.HtmlDecode(await client.GetStringAsync("/Yonetim/Bolum"));
        Assert.Matches("<a(?=[^>]*href=\"/Yonetim/Bolum\")(?=[^>]*aria-current=\"page\")[^>]*>Görevler</a>", gorevler);
        Assert.Contains("href=\"/Yonetim/Bolum/Sartlar\"", gorevler);
    }

    [Fact]
    public async Task Istek_siniri_gecerli_kalir()
    {
        var factory = Fabrika();
        var client = await GirisAsync(factory, await BaskanAsync(factory));
        var token = SelcukIdentityFactory.AntiforgeryTokenAl(await client.GetStringAsync(Sayfa));
        for (var i = 0; i < 10; i++)
        {
            Assert.NotEqual(HttpStatusCode.TooManyRequests,
                (await GonderAsync(client, "Kaydet", Mezuniyet, "GerekenAkts", "xx", token)).StatusCode);
        }

        Assert.Equal(HttpStatusCode.TooManyRequests,
            (await GonderAsync(client, "Kaydet", Mezuniyet, "GerekenAkts", "xx", token)).StatusCode);
    }

    // ---- Okuma ucu ----

    private static async Task KaydetAsync(SelcukIdentityFactory factory, Func<string, OpenIddictApplicationDescriptor> tanim, string secret)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<IOpenIddictApplicationManager>().CreateAsync(tanim(secret));
    }

    private static async Task<HttpResponseMessage> MakineTokeniIsteAsync(
        HttpClient client, string clientId, string secret, string kapsam = Istemciler.BolumAyarlariOkuKapsami) =>
        await client.PostAsync("/connect/token", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            [Parameters.GrantType] = GrantTypes.ClientCredentials,
            [Parameters.ClientId] = clientId,
            [Parameters.ClientSecret] = secret,
            [Parameters.Scope] = kapsam,
        }));

    private static async Task<string> MakineTokeniAsync(HttpClient client, string clientId, string secret)
    {
        var yanit = await MakineTokeniIsteAsync(client, clientId, secret);
        Assert.Equal(HttpStatusCode.OK, yanit.StatusCode);
        using var json = JsonDocument.Parse(await yanit.Content.ReadAsStringAsync());
        return json.RootElement.GetProperty("access_token").GetString()!;
    }

    private static Task<HttpResponseMessage> OkuAsync(
        HttpClient client, string? token, string uygulama, string fakulte = Fakulte, string bolum = Bolum)
    {
        var istek = new HttpRequestMessage(HttpMethod.Get,
            $"/api/bolum-sartlari/{uygulama}?fakulte={Uri.EscapeDataString(fakulte)}&bolum={Uri.EscapeDataString(bolum)}");
        if (token is not null)
        {
            istek.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        }

        return client.SendAsync(istek);
    }

    private static async Task<Dictionary<string, string>> DegerlerOkuAsync(HttpResponseMessage yanit)
    {
        Assert.Equal(HttpStatusCode.OK, yanit.StatusCode);
        using var json = JsonDocument.Parse(await yanit.Content.ReadAsStringAsync());
        return json.RootElement.GetProperty("degerler").EnumerateObject().ToDictionary(p => p.Name, p => p.Value.GetString()!);
    }

    private static Task SatirEkleAsync(SelcukIdentityFactory factory, string uygulama, string anahtar, string deger, string bolum = Bolum) =>
        HizmetAsync(factory, async s =>
        {
            var db = s.GetRequiredService<ApplicationDbContext>();
            db.BolumSartDegerleri.Add(new BolumSartDegeri
            {
                Fakulte = Fakulte, Bolum = bolum, Uygulama = uygulama, Anahtar = anahtar, Deger = deger,
                DegistirenKullaniciId = "deneme", DegisiklikZamaniUtc = DateTime.UtcNow,
            });
            await db.SaveChangesAsync();
            return true;
        });

    [Fact]
    public async Task Okuma_ucu_tokensiz_ve_kapsamsiz_istegi_reddeder()
    {
        var factory = Fabrika();
        var client = factory.HttpsIstemcisi();
        Assert.Equal(HttpStatusCode.Unauthorized, (await OkuAsync(client, null, Mezuniyet)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await OkuAsync(client, "sahte.token.degeri", Mezuniyet)).StatusCode);

        // Kullanıcı token'ı (demo-obis, kod akışı): kapsam yok, kullanıcı sub'ı var -> 403.
        var secret = await OidcYardimcisi.DemoObisKaydetAsync(factory);
        var kisi = await KisiAsync(factory, Bolum, Roller.Ogrenci);
        var girisli = await GirisAsync(factory, kisi);
        var kullaniciToken = (await OidcYardimcisi.TokenAlAsync(girisli, secret)).GetProperty("access_token").GetString()!;
        Assert.Equal(HttpStatusCode.Forbidden, (await OkuAsync(client, kullaniciToken, Mezuniyet)).StatusCode);
    }

    [Fact]
    public async Task Makine_tokeni_yalnizca_bolum_ayarlari_oku_kapsamini_ve_yalnizca_izinli_istemciye_verir()
    {
        var factory = Fabrika();
        var client = factory.HttpsIstemcisi();
        await KaydetAsync(factory, Istemciler.MezuniyetOtomasyonu, "gizli-mezuniyet");
        await KaydetAsync(factory, Istemciler.BolumKurulOtomasyonu, "gizli-kurul");

        Assert.Equal(HttpStatusCode.OK, (await MakineTokeniIsteAsync(client, Mezuniyet, "gizli-mezuniyet")).StatusCode);
        // Yanlış secret.
        Assert.Equal(HttpStatusCode.Unauthorized, (await MakineTokeniIsteAsync(client, Mezuniyet, "yanlis")).StatusCode);
        // Başka kapsamlar makine token'ında verilmez (izinli olsa bile, tek başına veya birlikte).
        foreach (var kapsam in new[] { "mezuniyet.oku", $"{Istemciler.BolumAyarlariOkuKapsami} mezuniyet.oku", "openid", "" })
        {
            var yanit = await MakineTokeniIsteAsync(client, Mezuniyet, "gizli-mezuniyet", kapsam);
            Assert.Equal(HttpStatusCode.BadRequest, yanit.StatusCode);
            Assert.DoesNotContain("access_token", await yanit.Content.ReadAsStringAsync());
        }

        // Bölüme göre değiştirilebilir şartı olmayan otomasyonda client_credentials izni de kapsam izni de yok.
        var kurul = await MakineTokeniIsteAsync(client, "bolum-kurul-otomasyonu", "gizli-kurul");
        Assert.Equal(HttpStatusCode.BadRequest, kurul.StatusCode);
        Assert.DoesNotContain("access_token", await kurul.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Otomasyon_yalnizca_kendi_bolum_degerlerini_okur_baska_otomasyonun_degerini_okuyamaz()
    {
        var factory = Fabrika();
        var client = factory.HttpsIstemcisi();
        await KaydetAsync(factory, Istemciler.MezuniyetOtomasyonu, "gizli-mezuniyet");
        await KaydetAsync(factory, Istemciler.CapYandalOtomasyonu, "gizli-cap");
        await SatirEkleAsync(factory, Mezuniyet, "GerekenAkts", "250");
        await SatirEkleAsync(factory, Mezuniyet, "GnoAltSiniri", "2.50", DigerBolum);
        await SatirEkleAsync(factory, Cap, "Cap:Kontenjan", "9");
        var mezuniyetToken = await MakineTokeniAsync(client, Mezuniyet, "gizli-mezuniyet");
        var capToken = await MakineTokeniAsync(client, Cap, "gizli-cap");

        // Kendi değerleri: yalnızca istenen bölümün satırları.
        var kendi = await OkuAsync(client, mezuniyetToken, Mezuniyet);
        Assert.Contains("no-store", kendi.Headers.CacheControl?.ToString());
        Assert.Equal(new Dictionary<string, string> { ["GerekenAkts"] = "250" }, await DegerlerOkuAsync(kendi));
        Assert.Equal(new Dictionary<string, string> { ["GnoAltSiniri"] = "2.50" },
            await DegerlerOkuAsync(await OkuAsync(client, mezuniyetToken, Mezuniyet, bolum: DigerBolum)));
        Assert.Empty(await DegerlerOkuAsync(await OkuAsync(client, mezuniyetToken, Mezuniyet, bolum: "Hiç Yok")));
        Assert.Empty(await DegerlerOkuAsync(await OkuAsync(client, mezuniyetToken, Mezuniyet, fakulte: "Başka Fakülte")));

        // Başka otomasyonun değeri: 403 ve denetim kaydı; iki yönde de.
        Assert.Equal(HttpStatusCode.Forbidden, (await OkuAsync(client, mezuniyetToken, Cap)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await OkuAsync(client, capToken, Mezuniyet)).StatusCode);
        Assert.Equal(new Dictionary<string, string> { ["Cap:Kontenjan"] = "9" }, await DegerlerOkuAsync(await OkuAsync(client, capToken, Cap)));
        var kayit = await KayitAsync(factory, DenetimOlayi.IstemciErisimiReddedildi, "neden=baska-uygulama");
        Assert.Equal("uc=bolum-sart-oku; neden=baska-uygulama", kayit.Ayrinti);
        Assert.Equal(DenetimSonucu.Basarisiz, kayit.Sonuc);
    }

    [Fact]
    public async Task Okuma_ucu_sabit_ve_gecersiz_satirlari_ve_eksik_parametreyi_isler()
    {
        var factory = Fabrika();
        var client = factory.HttpsIstemcisi();
        await KaydetAsync(factory, Istemciler.MezuniyetOtomasyonu, "gizli-mezuniyet");
        await KaydetAsync(factory, Istemciler.SinavAnaliziOtomasyonu, "gizli-sinav");
        await SatirEkleAsync(factory, Mezuniyet, "GerekenAkts", "250");
        await SatirEkleAsync(factory, Mezuniyet, "GnoAltSiniri", "1.00"); // sınır dışı: dönmez
        await SatirEkleAsync(factory, Mezuniyet, "Uydurma", "5");           // katalogda yok: dönmez
        await SatirEkleAsync(factory, "sinav-analizi-otomasyonu", "GecmeNotu", "AA"); // sabit: dönmez
        var token = await MakineTokeniAsync(client, Mezuniyet, "gizli-mezuniyet");

        Assert.Equal(new Dictionary<string, string> { ["GerekenAkts"] = "250" }, await DegerlerOkuAsync(await OkuAsync(client, token, Mezuniyet)));
        var sinavToken = await MakineTokeniAsync(client, "sinav-analizi-otomasyonu", "gizli-sinav");
        Assert.Empty(await DegerlerOkuAsync(await OkuAsync(client, sinavToken, "sinav-analizi-otomasyonu")));

        var istek = new HttpRequestMessage(HttpMethod.Get, $"/api/bolum-sartlari/{Mezuniyet}");
        istek.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.SendAsync(istek)).StatusCode);
    }

    // ---- Kayıt ve katalog ----

    [Fact]
    public async Task Istemci_kayitlari_yalnizca_degistirilebilir_sarti_olanlara_makine_izni_verir()
    {
        var factory = Fabrika();
        await using var scope = factory.Services.CreateAsyncScope();
        var manager = scope.ServiceProvider.GetRequiredService<IOpenIddictApplicationManager>();
        var tanimlar = new (string Kimlik, Func<string, OpenIddictApplicationDescriptor> Tanim)[]
        {
            (Istemciler.StajOtomasyonuClientId, Istemciler.StajOtomasyonu),
            (Istemciler.IntibakOtomasyonuClientId, Istemciler.IntibakOtomasyonu),
            (Istemciler.MezuniyetOtomasyonuClientId, Istemciler.MezuniyetOtomasyonu),
            (Istemciler.CapYandalOtomasyonuClientId, Istemciler.CapYandalOtomasyonu),
            (Istemciler.EtikKurulOtomasyonuClientId, Istemciler.EtikKurulOtomasyonu),
            (Istemciler.BolumKurulOtomasyonuClientId, Istemciler.BolumKurulOtomasyonu),
            (Istemciler.LisansProjeleriOtomasyonuClientId, Istemciler.LisansProjeleriOtomasyonu),
            (Istemciler.DanismanlikOtomasyonuClientId, Istemciler.DanismanlikOtomasyonu),
            (Istemciler.IskurOtomasyonuClientId, Istemciler.IskurOtomasyonu),
            (Istemciler.MudekOtomasyonuClientId, Istemciler.MudekOtomasyonu),
            (Istemciler.SinavAnaliziOtomasyonuClientId, Istemciler.SinavAnaliziOtomasyonu),
        };
        Assert.Equal(11, tanimlar.Length);
        foreach (var (kimlik, tanim) in tanimlar)
        {
            var uygulama = await manager.CreateAsync(tanim("gizli"));
            var izinler = await manager.GetPermissionsAsync(uygulama);
            var beklenen = SartKatalogu.Bul(kimlik)!.DegistirilebilirVar;
            Assert.Equal(beklenen, izinler.Contains(Permissions.GrantTypes.ClientCredentials));
            Assert.Equal(beklenen, izinler.Contains(Permissions.Prefixes.Scope + Istemciler.BolumAyarlariOkuKapsami));
            // Önceki izinler aynı: kod akışı var, implicit ve password yok.
            Assert.Contains(Permissions.GrantTypes.AuthorizationCode, izinler);
            Assert.DoesNotContain(Permissions.GrantTypes.Implicit, izinler);
            Assert.DoesNotContain(Permissions.GrantTypes.Password, izinler);
        }

        Assert.False(SartKatalogu.Bul(Istemciler.StajOtomasyonuClientId)!.DegistirilebilirVar);
        Assert.False(SartKatalogu.Bul(Istemciler.BolumKurulOtomasyonuClientId)!.DegistirilebilirVar);
        Assert.Equal(9, SartKatalogu.Tumu.Count(u => u.DegistirilebilirVar));
    }

    [Fact]
    public void Katalog_varsayilanlari_sinirlar_icinde_ve_sabitlerin_gerekcesi_var()
    {
        var yapilandirma = new ConfigurationBuilder()
            .AddJsonFile(Path.Combine(DepoKoku(), "src", "Selcuk.Identity", "appsettings.json")).Build();
        var varsayilanlar = new SartVarsayilanlari(yapilandirma);
        foreach (var uygulama in SartKatalogu.Tumu)
        {
            foreach (var sart in uygulama.Sartlar)
            {
                Assert.False(string.IsNullOrWhiteSpace(varsayilanlar.Al(uygulama.UygulamaKimligi, sart.Anahtar)));
                Assert.Equal(sart.Degistirilebilir, sart.SabitGerekce is null);
                if (sart.Degistirilebilir)
                {
                    Assert.True(sart.Alt < sart.Ust && sart.Adim > 0, $"{uygulama.UygulamaKimligi}:{sart.Anahtar}");
                }
            }
        }
    }

    [Fact]
    public void Kimlik_sunucusunun_varsayilan_aynasi_otomasyonlarin_appsettingsiyle_ayni()
    {
        var kok = DepoKoku();
        var kimlik = new ConfigurationBuilder().AddJsonFile(Path.Combine(kok, "src", "Selcuk.Identity", "appsettings.json")).Build();
        foreach (var uygulama in SartKatalogu.Tumu.Where(u => u.Sartlar.Count > 0))
        {
            var klasor = "Selcuk.Otomasyon." + uygulama.UygulamaKimligi switch
            {
                "intibak-otomasyonu" => "Intibak",
                "mezuniyet-otomasyonu" => "Mezuniyet",
                "cap-yandal-otomasyonu" => "CapYandal",
                "etik-kurul-otomasyonu" => "EtikKurul",
                "bolum-kurul-otomasyonu" => "BolumKurul",
                "lisans-projeleri-otomasyonu" => "LisansProjeleri",
                "danismanlik-otomasyonu" => "Danismanlik",
                "iskur-otomasyonu" => "Iskur",
                "mudek-otomasyonu" => "Mudek",
                "sinav-analizi-otomasyonu" => "SinavAnalizi",
                var diger => throw new InvalidOperationException(diger),
            };
            var otomasyon = new ConfigurationBuilder().AddJsonFile(Path.Combine(kok, "src", klasor, "appsettings.json")).Build();
            Assert.Equal(uygulama.UygulamaKimligi, otomasyon["Kimlik:ClientId"]);
            foreach (var sart in uygulama.Sartlar)
            {
                var asil = otomasyon[$"{uygulama.AyarBolumu}:{sart.Anahtar}"];
                var ayna = kimlik[$"{SartVarsayilanlari.Bolum}:{uygulama.UygulamaKimligi}:{sart.Anahtar}"];
                Assert.NotNull(asil);
                Assert.NotNull(ayna);
                if (sart.Tur == SartTuru.Harf)
                {
                    Assert.Equal(asil, ayna);
                }
                else
                {
                    var invariant = System.Globalization.CultureInfo.InvariantCulture;
                    Assert.Equal(decimal.Parse(asil, invariant), decimal.Parse(ayna, invariant));
                }
            }
        }
    }

    private static string DepoKoku()
    {
        var klasor = new DirectoryInfo(AppContext.BaseDirectory);
        while (klasor is not null && !File.Exists(Path.Combine(klasor.FullName, "SelcukSSO.sln")))
        {
            klasor = klasor.Parent;
        }

        return klasor?.FullName ?? throw new InvalidOperationException("Depo kökü bulunamadı.");
    }

    [Theory]
    [InlineData("GerekenAkts", "240", true, "240")]
    [InlineData("GnoAltSiniri", "2,05", true, "2.05")]
    [InlineData("GnoAltSiniri", " 3.5 ", true, "3.50")]
    [InlineData("GnoAltSiniri", "2.001", false, null)]
    [InlineData("GerekenAkts", "240.0", true, "240")]
    [InlineData("GerekenAkts", "-5", false, null)]
    public void Katalog_dogrulama_normallestirir(string anahtar, string girdi, bool gecerli, string? deger)
    {
        var sonuc = SartKatalogu.Dogrula(SartKatalogu.BulSart(Mezuniyet, anahtar)!, girdi);
        Assert.Equal(gecerli, sonuc.Gecerli);
        Assert.Equal(deger, sonuc.Deger);
    }

    // ---- Migration ----

    [Fact]
    public async Task Migration_SQLite_uzerinde_uygulanir_ve_ayni_bolum_uygulama_anahtar_iki_kez_yazilamaz()
    {
        await using var baglanti = new SqliteConnection("Data Source=:memory:");
        await baglanti.OpenAsync();
        await using var db = new ApplicationDbContext(
            new DbContextOptionsBuilder<ApplicationDbContext>().UseSqlite(baglanti).Options);
        // Yalnızca bu turun migration'ı: önceki migration'ların nvarchar(max) türlerini SQLite okuyamaz.
        foreach (var komut in db.GetService<IMigrationsSqlGenerator>().Generate(new BolumSartDegerleri().UpOperations))
        {
            await db.Database.ExecuteSqlRawAsync(komut.CommandText);
        }

        BolumSartDegeri Deger(int id, string bolum = Bolum) => new()
        {
            Id = id, Fakulte = Fakulte, Bolum = bolum, Uygulama = Mezuniyet, Anahtar = "GerekenAkts", Deger = "250",
            DegistirenKullaniciId = "deneme", DegisiklikZamaniUtc = DateTime.UtcNow,
        };
        db.BolumSartDegerleri.Add(Deger(1));
        db.BolumSartDegerleri.Add(Deger(2, DigerBolum)); // başka bölüm aynı anahtarı yazabilir
        await db.SaveChangesAsync();
        db.BolumSartDegerleri.Add(Deger(3));
        await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
    }
}
