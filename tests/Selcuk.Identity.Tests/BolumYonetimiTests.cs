using System.Net;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Selcuk.Identity.Data;
using Selcuk.Identity.Data.Migrations;
using Selcuk.Identity.Kurumsal;
using Selcuk.Identity.Pages.Yonetim;
using static OpenIddict.Abstractions.OpenIddictConstants;

namespace Selcuk.Identity.Tests;

/// <summary>
/// Bölüm yönetimi (/Yonetim/Bolum): bölüm başkanının görev ve komisyon ataması. Kurumsal taraf
/// <see cref="SahteKurumsalApi"/> ile; ağa çıkılmaz. Her test kendi sunucusunu kurar (istek sınırı sayfa başına
/// dakikada 10 POST'tur; testler bunun altında kalır).
/// </summary>
public sealed class BolumYonetimiTests : IDisposable
{
    private const string Sayfa = "/Yonetim/Bolum";
    private const string Fakulte = "Teknoloji Fakültesi";
    private const string Bolum = "Bilgisayar Mühendisliği";
    private const string DigerBolum = "Makine Mühendisliği";
    private const string BaskanEposta = "ekaraca@selcuk.edu.tr";
    private const string ArasGorEposta = "abayram@selcuk.edu.tr";
    private const string ArasGorSicil = "17947";
    private const string DigerBolumSicil = "10552";

    private readonly SahteKurumsalApi _api = new();
    private readonly IleriZaman _zaman = new();
    private readonly List<SelcukIdentityFactory> _fabrikalar = [];

    public void Dispose() => _fabrikalar.ForEach(f => f.Dispose());

    private sealed class IleriZaman : TimeProvider
    {
        public TimeSpan Fark { get; set; }

        public override DateTimeOffset GetUtcNow() => System.GetUtcNow() + Fark;
    }

    private sealed record Kisi(string Id, string KullaniciAdi, string Sifre)
    {
        public string Anahtar => "y:" + Id;
    }

    // ---- Yardımcılar ----

    private SelcukIdentityFactory Fabrika(bool kurumsal = false)
    {
        var ayarlar = new Dictionary<string, string?>();
        if (kurumsal)
        {
            ayarlar["KurumsalHesap:Mod"] = "TestApi";
            ayarlar["KurumsalHesap:ApiAdresi"] = SahteKurumsalApi.Kok;
            ayarlar["KurumsalHesap:EkRoller:7121:0"] = Roller.BolumBaskani;
            ayarlar["KurumsalHesap:EkRoller:7121:1"] = Roller.BolumKuruluUyesi;
        }

        var factory = new SelcukIdentityFactory(services =>
        {
            services.RemoveAll<TimeProvider>();
            services.AddSingleton<TimeProvider>(_zaman);
            services.AddHttpClient(KurumsalApiIstemcisi.HttpIstemciAdi).ConfigurePrimaryHttpMessageHandler(() => _api);
        }, ayarlar);
        _fabrikalar.Add(factory);
        return factory;
    }

    private static async Task<T> HizmetAsync<T>(SelcukIdentityFactory factory, Func<IServiceProvider, Task<T>> islem)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        return await islem(scope.ServiceProvider);
    }

    private static UserManager<ApplicationUser> Kullanicilar(IServiceProvider services) =>
        services.GetRequiredService<UserManager<ApplicationUser>>();

    private static Task<Kisi> KisiAsync(SelcukIdentityFactory factory, string adSoyad, string? bolum, params string[] roller) =>
        FakulteKisiAsync(factory, adSoyad, Fakulte, bolum, roller);

    private static Task<Kisi> FakulteKisiAsync(
        SelcukIdentityFactory factory, string adSoyad, string? fakulte, string? bolum, string[] roller) =>
        HizmetAsync(factory, async s =>
        {
            var userManager = Kullanicilar(s);
            var ad = $"t.{Guid.NewGuid():N}"[..14];
            var sifre = $"Aa1{Guid.NewGuid():N}";
            var user = new ApplicationUser
            {
                UserName = ad, Email = ad + "@test.local", EmailConfirmed = true, AdSoyad = adSoyad,
                Fakulte = fakulte, Bolum = bolum,
            };
            Assert.True((await userManager.CreateAsync(user, sifre)).Succeeded);
            Assert.True((await userManager.AddToRolesAsync(user, roller)).Succeeded);
            return new Kisi(user.Id, ad, sifre);
        });

    private static Task<Kisi> BaskanAsync(SelcukIdentityFactory factory, string? bolum = Bolum) =>
        KisiAsync(factory, "Deneme Başkan", bolum, Roller.Akademisyen, Roller.BolumBaskani);

    private static Task<Kisi> HocaAsync(SelcukIdentityFactory factory, string? bolum = Bolum, params string[] gorevler) =>
        KisiAsync(factory, "Deneme Hoca", bolum, [Roller.Akademisyen, .. gorevler]);

    private static Task<string[]> RollerAsync(SelcukIdentityFactory factory, string kullaniciAdi) =>
        HizmetAsync(factory, async s =>
        {
            var userManager = Kullanicilar(s);
            var roller = await userManager.GetRolesAsync((await userManager.FindByNameAsync(kullaniciAdi))!);
            return roller.Order(StringComparer.Ordinal).ToArray();
        });

    private static string[] Sirali(params string[] roller) => [.. roller.Order(StringComparer.Ordinal)];

    private static Task<List<BolumGorevAtamasi>> AtamalarAsync(SelcukIdentityFactory factory) =>
        HizmetAsync(factory, s => s.GetRequiredService<ApplicationDbContext>().BolumGorevAtamalari.AsNoTracking().ToListAsync());

    private static async Task<HttpClient> GirisAsync(SelcukIdentityFactory factory, string kullaniciAdi, string sifre)
    {
        var client = factory.HttpsIstemcisi();
        Assert.Equal(HttpStatusCode.Redirect,
            (await SelcukIdentityFactory.GirisYapAsync(client, kullaniciAdi, sifre)).StatusCode);
        return client;
    }

    private static Task<HttpClient> GirisAsync(SelcukIdentityFactory factory, Kisi kisi) =>
        GirisAsync(factory, kisi.KullaniciAdi, kisi.Sifre);

    private static async Task<string> MetinAsync(HttpClient client, string adres, HttpStatusCode durum = HttpStatusCode.OK)
    {
        var yanit = await client.GetAsync(adres);
        Assert.Equal(durum, yanit.StatusCode);
        return WebUtility.HtmlDecode(await yanit.Content.ReadAsStringAsync());
    }

    private static string KisiAdresi(string anahtar) => $"{Sayfa}?kisi={Uri.EscapeDataString(anahtar)}";

    /// <summary>Antiforgery token'ı, görev formu olan kişi panelinden alınır.</summary>
    private static async Task<string> TokenAsync(HttpClient client, string anahtar) =>
        SelcukIdentityFactory.AntiforgeryTokenAl(await client.GetStringAsync(KisiAdresi(anahtar)));

    private static Task<HttpResponseMessage> GonderAsync(
        HttpClient client, string islem, string anahtar, string rol, string? token)
    {
        var alanlar = new Dictionary<string, string> { ["kisi"] = anahtar, ["rol"] = rol };
        if (token is not null)
        {
            alanlar["__RequestVerificationToken"] = token;
        }

        return client.PostAsync($"{Sayfa}?handler={islem}", new FormUrlEncodedContent(alanlar));
    }

    /// <summary>POST sonrası yönlendirilen sayfanın metni (başarı veya hata bandı orada).</summary>
    private static async Task<string> SonucAsync(HttpClient client, HttpResponseMessage yanit)
    {
        Assert.Equal(HttpStatusCode.Redirect, yanit.StatusCode);
        return await MetinAsync(client, yanit.Headers.Location!.OriginalString);
    }

    private static async Task<DenetimKaydi> KayitAsync(SelcukIdentityFactory factory, DenetimOlayi olay, string icerik)
    {
        var kayitlar = await factory.DenetimKayitlariAsync(
            k => k.Any(x => x.OlayTuru == olay && x.Ayrinti!.Contains(icerik, StringComparison.Ordinal)));
        return kayitlar.First(x => x.OlayTuru == olay && x.Ayrinti!.Contains(icerik, StringComparison.Ordinal));
    }

    private static Task<DenetimKaydi> RetAsync(SelcukIdentityFactory factory, string neden) =>
        KayitAsync(factory, DenetimOlayi.BolumYonetimReddedildi, "neden=" + neden);

    private static bool BaglantiVar(string html) => html.Contains($"href=\"{Sayfa}\"", StringComparison.Ordinal);

    // ---- Atanabilir roller ----

    [Fact]
    public void Atanabilir_roller_listesi()
    {
        Assert.Equal(Sirali(Roller.Danisman, Roller.BolumSekreteri, Roller.IntibakKomisyonu, Roller.StajKomisyonu,
                Roller.EtikKurulUyesi, Roller.MezuniyetKomisyonu, Roller.BolumKuruluUyesi, Roller.MudekKomisyonu,
                Roller.CapYandalKoordinatoru, Roller.IskurSorumlusu),
            Sirali([.. Roller.BolumBaskaniAtayabilir]));
        // Katalogdaki bütün komisyon ve kurul rolleri atanabilir; kullanıcı türleri değil.
        Assert.All(Roller.Katalog.Where(r => r.Katman == RolKatmani.KomisyonVeKurul),
            r => Assert.Contains(r.Kimlik, Roller.BolumBaskaniAtayabilir));
        Assert.All(Roller.Katalog.Where(r => r.Katman == RolKatmani.KullaniciTuru),
            r => Assert.DoesNotContain(r.Kimlik, Roller.BolumBaskaniAtayabilir));
    }

    // ---- Yetki ----

    [Fact]
    public async Task Baskan_baglantiyi_gorur_ve_yalnizca_kendi_bolumunun_akademisyen_ve_personelini_listeler()
    {
        var factory = Fabrika();
        var baskan = await BaskanAsync(factory);
        await KisiAsync(factory, "Bölüm Hocası", Bolum, Roller.Akademisyen, Roller.Danisman);
        await KisiAsync(factory, "Bölüm Memuru", Bolum, Roller.Personel);
        await KisiAsync(factory, "Bölüm Öğrencisi", Bolum, Roller.Ogrenci);
        await KisiAsync(factory, "Başka Bölüm Hocası", DigerBolum, Roller.Akademisyen);
        await FakulteKisiAsync(factory, "Başka Fakülte Hocası", "Mühendislik Fakültesi", Bolum, [Roller.Akademisyen]);
        var client = await GirisAsync(factory, baskan);

        Assert.True(BaglantiVar(await MetinAsync(client, "/")));
        Assert.True(BaglantiVar(await MetinAsync(client, "/Account/Hesabim")));
        var html = await MetinAsync(client, Sayfa);

        Assert.Contains($"Bölüm yönetimi: {Bolum}", html);
        Assert.Contains("Bölüm Hocası", html);
        Assert.Contains("Bölüm Memuru", html);
        Assert.Contains("Danışman · Yerel kayıt", html);
        Assert.Contains("Kendi görevlerini değiştiremezsin", html);
        Assert.DoesNotContain("Bölüm Öğrencisi", html);
        Assert.DoesNotContain("Başka Bölüm Hocası", html);
        Assert.DoesNotContain("Başka Fakülte Hocası", html);
        Assert.Empty(_api.Istekler);
    }

    [Theory]
    [InlineData(Roller.Akademisyen)]
    [InlineData(Roller.Ogrenci)]
    [InlineData(Roller.Personel)]
    public async Task Baskan_olmayan_403_alir_ve_baglantiyi_gormez(string tur)
    {
        var factory = Fabrika();
        var kisi = await KisiAsync(factory, "Sıradan Kullanıcı", Bolum, tur);
        var client = await GirisAsync(factory, kisi);

        Assert.False(BaglantiVar(await MetinAsync(client, "/")));
        Assert.False(BaglantiVar(await MetinAsync(client, "/Account/Hesabim")));
        var html = await MetinAsync(client, Sayfa, HttpStatusCode.Forbidden);

        Assert.Contains("Erişim reddedildi", html);
        Assert.Contains("Bu sayfayı açma yetkin yok.", html);
        Assert.DoesNotContain("Bölüm yönetimi", html);
        var kayit = await RetAsync(factory, "baskan-degil");
        Assert.Equal(kisi.Id, kayit.KullaniciId);
        Assert.Equal(DenetimSonucu.Basarisiz, kayit.Sonuc);
    }

    [Fact]
    public async Task Oturumsuz_istek_girise_yonlenir()
    {
        var yanit = await Fabrika().HttpsIstemcisi().GetAsync(Sayfa);

        Assert.Equal(HttpStatusCode.Redirect, yanit.StatusCode);
        Assert.Contains("/Account/Login", yanit.Headers.Location!.OriginalString);
    }

    [Fact]
    public async Task Yerel_baskanligi_alinan_kullanici_eski_cerezle_bir_sonraki_istekte_403_alir()
    {
        var factory = Fabrika();
        var baskan = await BaskanAsync(factory);
        var hoca = await HocaAsync(factory);
        var client = await GirisAsync(factory, baskan);
        var token = await TokenAsync(client, hoca.Anahtar);

        // Güvenlik damgası yenilenmeden rol alınır: çerez geçerli kalır ve içinde hâlâ bolum_baskani yazar.
        await HizmetAsync(factory, async s =>
            await Kullanicilar(s).RemoveFromRoleAsync((await Kullanicilar(s).FindByIdAsync(baskan.Id))!, Roller.BolumBaskani));

        Assert.False(BaglantiVar(await MetinAsync(client, "/Account/Hesabim")));
        await MetinAsync(client, Sayfa, HttpStatusCode.Forbidden);
        var yanit = await GonderAsync(client, "Ekle", hoca.Anahtar, Roller.Danisman, token);
        Assert.Equal(HttpStatusCode.Forbidden, yanit.StatusCode);
        Assert.Equal([Roller.Akademisyen], await RollerAsync(factory, hoca.KullaniciAdi));
    }

    [Fact]
    public async Task Yapilandirmadan_cikarilan_kurumsal_baskan_eski_cerezle_403_alir()
    {
        var factory = Fabrika(kurumsal: true);
        var client = await GirisAsync(factory, BaskanEposta, _api.Sifre);
        Assert.Contains($"Bölüm yönetimi: {Bolum}", await MetinAsync(client, Sayfa));

        factory.Services.GetRequiredService<IConfiguration>()["KurumsalHesap:EkRoller:7121:0"] = Roller.MudekKomisyonu;

        // Kullanıcı kaydında rol hâlâ var (yeniden giriş yok); yapılandırma yetmiyor.
        Assert.Contains(Roller.BolumBaskani, await RollerAsync(factory, "ekaraca"));
        await MetinAsync(client, Sayfa, HttpStatusCode.Forbidden);
        Assert.False(BaglantiVar(await MetinAsync(client, "/")));
    }

    [Fact]
    public async Task Bolumu_bos_baskan_bilgi_ekranini_gorur_ve_islem_yapamaz()
    {
        var factory = Fabrika();
        var baskan = await BaskanAsync(factory);
        var hoca = await HocaAsync(factory);
        var client = await GirisAsync(factory, baskan);
        var token = await TokenAsync(client, hoca.Anahtar);
        await HizmetAsync(factory, async s =>
        {
            var user = (await Kullanicilar(s).FindByIdAsync(baskan.Id))!;
            user.Bolum = null;
            return await Kullanicilar(s).UpdateAsync(user);
        });

        var html = await MetinAsync(client, Sayfa);

        Assert.Contains(BolumModel.BolumYokMesaji, html);
        Assert.DoesNotContain("<form", html);
        Assert.DoesNotContain("Deneme Hoca", html);
        var yanit = await GonderAsync(client, "Ekle", hoca.Anahtar, Roller.Danisman, token);
        Assert.Equal(HttpStatusCode.Forbidden, yanit.StatusCode);
        Assert.Equal([Roller.Akademisyen], await RollerAsync(factory, hoca.KullaniciAdi));
        await RetAsync(factory, "bolum-yok");
    }

    [Fact]
    public async Task On_bes_dakikadan_eski_dogrulama_girise_yonlendirir_ve_giristen_sonra_ekrana_donulur()
    {
        var factory = Fabrika();
        var baskan = await BaskanAsync(factory);
        var hoca = await HocaAsync(factory);
        var client = await GirisAsync(factory, baskan);
        var token = await TokenAsync(client, hoca.Anahtar);

        _zaman.Fark = TimeSpan.FromMinutes(14);
        await MetinAsync(client, Sayfa);
        _zaman.Fark = TimeSpan.FromMinutes(16);

        var yonlendirme = await client.GetAsync(KisiAdresi(hoca.Anahtar));
        Assert.Equal(HttpStatusCode.Redirect, yonlendirme.StatusCode);
        var hedef = yonlendirme.Headers.Location!;
        Assert.Equal("/Account/Login", hedef.AbsolutePath);
        var donus = QueryHelpers.ParseQuery(hedef.Query)["ReturnUrl"].ToString();
        Assert.Equal(KisiAdresi(hoca.Anahtar), donus);
        // Süresi dolmuşken gönderilen form uygulanmaz.
        var post = await GonderAsync(client, "Ekle", hoca.Anahtar, Roller.Danisman, token);
        Assert.Equal("/Account/Login", post.Headers.Location!.AbsolutePath);
        Assert.Equal([Roller.Akademisyen], await RollerAsync(factory, hoca.KullaniciAdi));
        // Bağlantı süre dolsa da durur: yeniden girişe ondan ulaşılır.
        Assert.True(BaglantiVar(await MetinAsync(client, "/")));

        var giris = await SelcukIdentityFactory.FormGonderAsync(client, hedef.PathAndQuery, new()
        {
            ["Input.KullaniciAdi"] = baskan.KullaniciAdi,
            ["Input.Sifre"] = baskan.Sifre,
        });

        Assert.Equal(HttpStatusCode.Redirect, giris.StatusCode);
        Assert.Equal(donus, giris.Headers.Location!.OriginalString);
        Assert.Contains("Deneme Hoca", await MetinAsync(client, donus));
    }

    [Fact]
    public async Task Sifre_degistirme_gibi_yeniden_imzalama_dogrulama_zamanini_yenilemez()
    {
        var factory = Fabrika();
        var baskan = await BaskanAsync(factory);
        var client = await GirisAsync(factory, baskan);
        _zaman.Fark = TimeSpan.FromMinutes(16);

        var yeni = $"Bb2{Guid.NewGuid():N}";
        var yanit = await SelcukIdentityFactory.FormGonderAsync(client, "/Account/SifreDegistir", new()
        {
            ["Input.MevcutSifre"] = baskan.Sifre,
            ["Input.YeniSifre"] = yeni,
            ["Input.YeniSifreTekrar"] = yeni,
        });
        Assert.Equal(HttpStatusCode.Redirect, yanit.StatusCode);

        Assert.Equal(HttpStatusCode.Redirect, (await client.GetAsync(Sayfa)).StatusCode);
    }

    [Fact]
    public async Task Kurumsal_baskan_suresi_dolunca_APIde_yeniden_dogrulanir()
    {
        var factory = Fabrika(kurumsal: true);
        var client = await GirisAsync(factory, BaskanEposta, _api.Sifre);
        await MetinAsync(client, Sayfa);
        _zaman.Fark = TimeSpan.FromMinutes(16);
        var yonlendirme = await client.GetAsync(Sayfa);
        Assert.Equal(HttpStatusCode.Redirect, yonlendirme.StatusCode);

        var giris = await SelcukIdentityFactory.FormGonderAsync(client, yonlendirme.Headers.Location!.PathAndQuery, new()
        {
            ["Input.KullaniciAdi"] = BaskanEposta,
            ["Input.Sifre"] = _api.Sifre,
        });

        Assert.Equal(Sayfa, giris.Headers.Location!.OriginalString);
        Assert.Contains($"Bölüm yönetimi: {Bolum}", await MetinAsync(client, Sayfa));
        Assert.Equal(2, _api.Istekler.Count(i => i.Yontem == "POST"));
    }

    // ---- Atama kuralları ----

    [Theory]
    [InlineData(Roller.BolumBaskani)]
    [InlineData(Roller.FakulteSekreteri)]
    [InlineData(Roller.Ogrenci)]
    [InlineData(Roller.Akademisyen)]
    [InlineData(Roller.Personel)]
    [InlineData("yonetici")]
    public async Task Listede_olmayan_rol_atanamaz_ve_kaldirilamaz(string rol)
    {
        var factory = Fabrika();
        var baskan = await BaskanAsync(factory);
        var hoca = await HocaAsync(factory, Bolum, Roller.BolumBaskani);
        var client = await GirisAsync(factory, baskan);
        var token = await TokenAsync(client, hoca.Anahtar);
        var once = await RollerAsync(factory, hoca.KullaniciAdi);

        foreach (var islem in new[] { "Ekle", "Kaldir" })
        {
            var html = await SonucAsync(client, await GonderAsync(client, islem, hoca.Anahtar, rol, token));
            Assert.Contains("Bu görev bu ekrandan verilemez veya kaldırılamaz.", html);
        }

        Assert.Equal(once, await RollerAsync(factory, hoca.KullaniciAdi));
        var kayit = await RetAsync(factory, "atanamaz-rol");
        Assert.Contains($"hedef=kullanici:{hoca.Id}", kayit.Ayrinti);
        if (rol == "yonetici")
        {
            Assert.DoesNotContain(rol, kayit.Ayrinti);
        }
    }

    [Fact]
    public async Task Baskan_kendi_gorevlerini_degistiremez()
    {
        var factory = Fabrika();
        var baskan = await BaskanAsync(factory);
        var hoca = await HocaAsync(factory);
        var client = await GirisAsync(factory, baskan);
        var token = await TokenAsync(client, hoca.Anahtar);

        var panel = await MetinAsync(client, KisiAdresi(baskan.Anahtar));
        Assert.DoesNotContain("<form", panel);
        foreach (var (islem, rol) in new[] { ("Ekle", Roller.Danisman), ("Kaldir", Roller.BolumBaskani) })
        {
            await SonucAsync(client, await GonderAsync(client, islem, baskan.Anahtar, rol, token));
        }

        Assert.Equal(Sirali(Roller.Akademisyen, Roller.BolumBaskani), await RollerAsync(factory, baskan.KullaniciAdi));
        await RetAsync(factory, "kendi-rolu");
    }

    [Fact]
    public async Task Baska_bolumun_kullanicisi_ogrenci_ve_uydurma_kimlik_reddedilir_ve_kaydedilir()
    {
        var factory = Fabrika();
        var baskan = await BaskanAsync(factory);
        var hoca = await HocaAsync(factory);
        var yabanci = await HocaAsync(factory, DigerBolum);
        var ogrenci = await KisiAsync(factory, "Bölüm Öğrencisi", Bolum, Roller.Ogrenci);
        var client = await GirisAsync(factory, baskan);
        var token = await TokenAsync(client, hoca.Anahtar);
        const string eposta = "birisi@test.local";

        foreach (var anahtar in new[] { yabanci.Anahtar, ogrenci.Anahtar, "y:" + eposta })
        {
            var html = await SonucAsync(client, await GonderAsync(client, "Ekle", anahtar, Roller.Danisman, token));
            Assert.Contains("Bu kişi bölümünde bulunamadı.", html);
        }

        var get = await client.GetAsync(KisiAdresi(yabanci.Anahtar));
        Assert.Equal(HttpStatusCode.Redirect, get.StatusCode);
        Assert.Equal([Roller.Akademisyen], await RollerAsync(factory, yabanci.KullaniciAdi));
        Assert.Equal([Roller.Ogrenci], await RollerAsync(factory, ogrenci.KullaniciAdi));

        var kayit = await KayitAsync(factory, DenetimOlayi.BolumYonetimReddedildi, "kullanici:" + yabanci.Id);
        Assert.Equal(baskan.Id, kayit.KullaniciId);
        Assert.Equal($"bolum={Bolum}; fakulte={Fakulte}; rol=danisman; hedef=kullanici:{yabanci.Id}; sonuc=reddedildi; "
            + "neden=hedef-bolumde-degil", kayit.Ayrinti);
        var kayitlar = await factory.DenetimKayitlariAsync(
            k => k.Count(x => x.OlayTuru == DenetimOlayi.BolumYonetimReddedildi) >= 4);
        Assert.Contains(kayitlar, x => x.Ayrinti?.Contains("hedef=gecersiz") == true);
        Assert.DoesNotContain(kayitlar, x => x.Ayrinti?.Contains(eposta) == true);
    }

    [Fact]
    public async Task Baska_bolumun_sicili_reddedilir()
    {
        var factory = Fabrika(kurumsal: true);
        var client = await GirisAsync(factory, BaskanEposta, _api.Sifre);
        var token = await TokenAsync(client, "s:" + ArasGorSicil);

        var html = await SonucAsync(client,
            await GonderAsync(client, "Ekle", "s:" + DigerBolumSicil, Roller.StajKomisyonu, token));

        Assert.Contains("Bu kişi bölümünde bulunamadı.", html);
        Assert.Empty(await AtamalarAsync(factory));
        var kayit = await RetAsync(factory, "hedef-bolumde-degil");
        Assert.Contains($"hedef=sicil:{DigerBolumSicil}", kayit.Ayrinti);
    }

    [Fact]
    public async Task Rol_dogrulayici_ihlali_kaydedilmez_ve_anlasilir_hata_verir()
    {
        var factory = Fabrika();
        var baskan = await BaskanAsync(factory);
        var hoca = await HocaAsync(factory);
        var client = await GirisAsync(factory, baskan);
        var token = await TokenAsync(client, hoca.Anahtar);
        Assert.DoesNotContain($"value=\"{Roller.BolumSekreteri}\"", await MetinAsync(client, KisiAdresi(hoca.Anahtar)));

        var html = await SonucAsync(client,
            await GonderAsync(client, "Ekle", hoca.Anahtar, Roller.BolumSekreteri, token));

        Assert.Contains("Görev verilmedi. \"Bölüm sekreteri\"", html);
        Assert.Equal([Roller.Akademisyen], await RollerAsync(factory, hoca.KullaniciAdi));
        await RetAsync(factory, "kural-ihlali");
    }

    [Fact]
    public async Task Kurumsal_kural_ihlali_tabloya_yazilmaz()
    {
        var factory = Fabrika(kurumsal: true);
        var client = await GirisAsync(factory, BaskanEposta, _api.Sifre);
        var token = await TokenAsync(client, "s:" + ArasGorSicil);

        await SonucAsync(client, await GonderAsync(client, "Ekle", "s:" + ArasGorSicil, Roller.BolumSekreteri, token));

        Assert.Empty(await AtamalarAsync(factory));
        await RetAsync(factory, "kural-ihlali");
    }

    [Theory]
    [InlineData(Roller.CapYandalKoordinatoru, Roller.Akademisyen)]
    [InlineData(Roller.IskurSorumlusu, Roller.Personel)]
    public async Task Cap_koordinatoru_ve_ISKUR_sorumlusu_gorevleri_baskan_tarafindan_verilir_ve_kaldirilir(string gorev, string tur)
    {
        var factory = Fabrika();
        var baskan = await BaskanAsync(factory);
        var kisi = await KisiAsync(factory, "Deneme Kisi", Bolum, tur);
        var client = await GirisAsync(factory, baskan);
        var token = await TokenAsync(client, kisi.Anahtar);

        Assert.Contains($"value=\"{gorev}\"", await MetinAsync(client, KisiAdresi(kisi.Anahtar)));
        await SonucAsync(client, await GonderAsync(client, "Ekle", kisi.Anahtar, gorev, token));
        Assert.Equal(Sirali(tur, gorev), await RollerAsync(factory, kisi.KullaniciAdi));
        await KayitAsync(factory, DenetimOlayi.BolumGorevAtandi, kisi.Id);

        await SonucAsync(client, await GonderAsync(client, "Kaldir", kisi.Anahtar, gorev, token));
        Assert.Equal([tur], await RollerAsync(factory, kisi.KullaniciAdi));
        await KayitAsync(factory, DenetimOlayi.BolumGorevKaldirildi, kisi.Id);
    }

    [Fact]
    public async Task Yerel_atama_ve_kaldirma_onay_adimindan_gecer_ve_denetime_yazilir()
    {
        var factory = Fabrika();
        var baskan = await BaskanAsync(factory);
        var hoca = await HocaAsync(factory);
        var client = await GirisAsync(factory, baskan);
        var token = await TokenAsync(client, hoca.Anahtar);

        var eklendi = await SonucAsync(client,
            await GonderAsync(client, "Ekle", hoca.Anahtar, Roller.StajKomisyonu, token));

        Assert.Contains("Deneme Hoca: Staj komisyonu üyesi görevi verildi.", eklendi);
        Assert.Equal(Sirali(Roller.Akademisyen, Roller.StajKomisyonu), await RollerAsync(factory, hoca.KullaniciAdi));
        var atandi = await KayitAsync(factory, DenetimOlayi.BolumGorevAtandi, hoca.Id);
        Assert.Equal(baskan.Id, atandi.KullaniciId);
        Assert.Equal($"bolum={Bolum}; fakulte={Fakulte}; rol=staj_komisyonu; hedef=kullanici:{hoca.Id}; sonuc=basarili",
            atandi.Ayrinti);

        var onay = await MetinAsync(client, KisiAdresi(hoca.Anahtar) + "&kaldir=" + Roller.StajKomisyonu);
        Assert.Contains("Görev kaldırılsın mı?", onay);
        Assert.Contains("handler=Kaldir", onay);
        // Onay ekranını açmak bir şey değiştirmez.
        Assert.Contains(Roller.StajKomisyonu, await RollerAsync(factory, hoca.KullaniciAdi));

        var kaldirildi = await SonucAsync(client,
            await GonderAsync(client, "Kaldir", hoca.Anahtar, Roller.StajKomisyonu, token));

        Assert.Contains("görevi kaldırıldı.", kaldirildi);
        Assert.Equal([Roller.Akademisyen], await RollerAsync(factory, hoca.KullaniciAdi));
        await KayitAsync(factory, DenetimOlayi.BolumGorevKaldirildi, hoca.Id);

        var liste = await MetinAsync(client, Sayfa);
        Assert.Contains("Deneme Hoca: Staj komisyonu üyesi görevi verildi", liste);
        Assert.Contains("Deneme Hoca: Staj komisyonu üyesi görevi kaldırıldı", liste);
        Assert.Contains("Deneme Başkan", liste);
    }

    [Fact]
    public async Task Son_degisiklikler_yalnizca_kendi_bolumunu_gosterir()
    {
        var factory = Fabrika();
        var baskan = await BaskanAsync(factory);
        var digerBaskan = await BaskanAsync(factory, DigerBolum);
        var hoca = await HocaAsync(factory);
        var client = await GirisAsync(factory, baskan);
        var token = await TokenAsync(client, hoca.Anahtar);
        await SonucAsync(client, await GonderAsync(client, "Ekle", hoca.Anahtar, Roller.Danisman, token));
        await KayitAsync(factory, DenetimOlayi.BolumGorevAtandi, hoca.Id);

        var diger = await GirisAsync(factory, digerBaskan);

        Assert.Contains("Henüz görev değişikliği yok.", await MetinAsync(diger, Sayfa));
    }

    [Fact]
    public async Task Yerel_atamada_hedefin_oturumu_kapanir_ve_back_channel_logout_gider()
    {
        var factory = Fabrika();
        var secret = await OidcYardimcisi.DemoObisKaydetAsync(factory);
        var baskan = await BaskanAsync(factory);
        var hoca = await HocaAsync(factory);
        var hedef = await GirisAsync(factory, hoca);
        var pkce = OidcYardimcisi.Pkce.Yeni();
        var code = await OidcYardimcisi.KodAlAsync(hedef, pkce, Istemciler.DemoObisClientId,
            Istemciler.DemoObisRedirectUri, "openid profile roles offline_access");
        var tokenYaniti = await OidcYardimcisi.TokenIsteAsync(hedef, code, pkce.Verifier, secret);
        using var json = JsonDocument.Parse(await tokenYaniti.Content.ReadAsStringAsync());
        var sid = OidcYardimcisi.JwtGovdesi(json.RootElement.GetProperty("id_token").GetString()!)
            .GetProperty("sid").GetString();
        var client = await GirisAsync(factory, baskan);
        var token = await TokenAsync(client, hoca.Anahtar);

        await SonucAsync(client, await GonderAsync(client, "Ekle", hoca.Anahtar, Roller.Danisman, token));

        Assert.Equal(HttpStatusCode.Redirect, (await hedef.GetAsync("/Account/Hesabim")).StatusCode);
        var bildirim = Assert.Single(factory.BackChannel.Istekler,
            i => i.Adres.AbsoluteUri == Istemciler.DemoObisBackChannelLogoutUri);
        Assert.Equal(sid, OidcYardimcisi.JwtGovdesi(bildirim.Form["logout_token"]).GetProperty("sid").GetString());
        // Başkanın oturumu etkilenmez.
        await MetinAsync(client, Sayfa);
    }

    // ---- Kurumsal atama ----

    [Fact]
    public async Task Hic_girmemis_kurumsal_kisiye_atama_sonraki_giriste_tokena_yansir()
    {
        var factory = Fabrika(kurumsal: true);
        var secret = await OidcYardimcisi.DemoObisKaydetAsync(factory);
        var client = await GirisAsync(factory, BaskanEposta, _api.Sifre);
        var token = await TokenAsync(client, "s:" + ArasGorSicil);

        var html = await SonucAsync(client,
            await GonderAsync(client, "Ekle", "s:" + ArasGorSicil, Roller.StajKomisyonu, token));

        Assert.Contains("Staj komisyonu üyesi · Başkan ataması", await MetinAsync(client, Sayfa));
        Assert.Contains("görevi verildi.", html);
        var atama = Assert.Single(await AtamalarAsync(factory));
        Assert.Equal((Fakulte, Bolum, ArasGorSicil, Roller.StajKomisyonu),
            (atama.Fakulte, atama.Bolum, atama.Sicil, atama.Rol));
        Assert.Equal((await factory.KullaniciAsync("ekaraca")).Id, atama.AtayanKullaniciId);
        await KayitAsync(factory, DenetimOlayi.BolumGorevAtandi, "hedef=sicil:" + ArasGorSicil);

        var hedef = await GirisAsync(factory, ArasGorEposta, _api.Sifre);
        var pkce = OidcYardimcisi.Pkce.Yeni();
        var code = await OidcYardimcisi.KodAlAsync(hedef, pkce, Istemciler.DemoObisClientId,
            Istemciler.DemoObisRedirectUri, "openid profile roles");
        var yanit = await OidcYardimcisi.TokenIsteAsync(hedef, code, pkce.Verifier, secret);
        using var json = JsonDocument.Parse(await yanit.Content.ReadAsStringAsync());
        var roller = OidcYardimcisi.JwtGovdesi(json.RootElement.GetProperty("id_token").GetString()!)
            .GetProperty("role").EnumerateArray().Select(r => r.GetString()!).ToArray();
        Assert.Equal(Sirali(Roller.Akademisyen, Roller.StajKomisyonu), Sirali(roller));
    }

    [Fact]
    public async Task Girisli_kurumsal_kisinin_oturumu_atamada_ve_kaldirmada_kapanir()
    {
        var factory = Fabrika(kurumsal: true);
        var hedef = await GirisAsync(factory, ArasGorEposta, _api.Sifre);
        var client = await GirisAsync(factory, BaskanEposta, _api.Sifre);
        var token = await TokenAsync(client, "s:" + ArasGorSicil);

        await SonucAsync(client, await GonderAsync(client, "Ekle", "s:" + ArasGorSicil, Roller.MezuniyetKomisyonu, token));

        Assert.Equal(HttpStatusCode.Redirect, (await hedef.GetAsync("/Account/Hesabim")).StatusCode);
        Assert.Equal(Sirali(Roller.Akademisyen, Roller.MezuniyetKomisyonu), await RollerAsync(factory, "abayram"));
        var yeniden = await GirisAsync(factory, ArasGorEposta, _api.Sifre);
        await MetinAsync(yeniden, "/Account/Hesabim");

        await SonucAsync(client, await GonderAsync(client, "Kaldir", "s:" + ArasGorSicil, Roller.MezuniyetKomisyonu, token));

        Assert.Equal(HttpStatusCode.Redirect, (await yeniden.GetAsync("/Account/Hesabim")).StatusCode);
        Assert.Equal([Roller.Akademisyen], await RollerAsync(factory, "abayram"));
        Assert.Empty(await AtamalarAsync(factory));
        await GirisAsync(factory, ArasGorEposta, _api.Sifre);
        Assert.Equal([Roller.Akademisyen], await RollerAsync(factory, "abayram"));
    }

    [Fact]
    public async Task Fakulte_sistemi_ve_yapilandirma_rolleri_salt_okunurdur()
    {
        var factory = Fabrika(kurumsal: true);
        _api.Veri[$"danisman/{ArasGorSicil}/ogrenciler"] =
            """{"danisman_sicil":"17947","danisman":null,"ogrenci_sayisi":1,"ogrenciler":[{}]}""";
        // Yapılandırma açılışta okunur; ikinci bir sicil için eşleme testte doğrudan eklenir.
        var ekRoller = (Dictionary<string, string[]>)factory.Services.GetRequiredService<KurumsalHesapAyarlari>().EkRoller;
        ekRoller[ArasGorSicil] = [Roller.MudekKomisyonu];
        var client = await GirisAsync(factory, BaskanEposta, _api.Sifre);
        var anahtar = "s:" + ArasGorSicil;
        var token = await TokenAsync(client, anahtar);

        var panel = await MetinAsync(client, KisiAdresi(anahtar));
        Assert.Matches(new Regex($"data-gorev=\"{Roller.Danisman}\"[\\s\\S]*?Fakülte sistemi[\\s\\S]*?Buradan değiştirilemez"), panel);
        Assert.Matches(new Regex($"data-gorev=\"{Roller.MudekKomisyonu}\"[\\s\\S]*?Yapılandırma[\\s\\S]*?Buradan değiştirilemez"), panel);
        Assert.DoesNotContain("kaldir=", panel);
        // Onay adımı da açılmaz.
        Assert.DoesNotContain("Görev kaldırılsın mı?",
            await MetinAsync(client, KisiAdresi(anahtar) + "&kaldir=" + Roller.Danisman));

        foreach (var rol in new[] { Roller.Danisman, Roller.MudekKomisyonu })
        {
            var html = await SonucAsync(client, await GonderAsync(client, "Kaldir", anahtar, rol, token));
            Assert.Contains("buradan kaldırılamaz.", html);
        }

        await factory.DenetimKayitlariAsync(k => k.Count(x => x.Ayrinti?.EndsWith("neden=salt-okunur") == true) == 2);
    }

    [Fact]
    public async Task API_kapaliyken_yalnizca_yerel_kisiler_listelenir_ve_sicille_islem_yapilmaz()
    {
        var factory = Fabrika(kurumsal: true);
        var baskan = await BaskanAsync(factory);
        var hoca = await HocaAsync(factory);
        // API baştan kapalı: bu ekranın önbelleği boştur.
        _api.Kural = (_, _) => throw new HttpRequestException("bağlantı yok");
        var client = await GirisAsync(factory, baskan);

        var html = await MetinAsync(client, Sayfa);

        Assert.Contains("yalnızca yerel hesaplar gösteriliyor", html);
        Assert.Contains("Deneme Hoca", html);
        Assert.DoesNotContain("Aleyna Bayram", html);
        var token = await TokenAsync(client, hoca.Anahtar);
        var sonuc = await SonucAsync(client,
            await GonderAsync(client, "Ekle", "s:" + ArasGorSicil, Roller.Danisman, token));
        Assert.Contains("Fakülte sistemine şu an ulaşılamıyor. İşlem yapılmadı.", sonuc);
        Assert.Empty(await AtamalarAsync(factory));
        await RetAsync(factory, "fakulte-sistemine-ulasilamiyor");
    }

    [Fact]
    public async Task Tabloya_elle_yazilmis_yetkisiz_veya_baska_bolum_atamasi_giriste_uygulanmaz()
    {
        var factory = Fabrika(kurumsal: true);
        await HizmetAsync(factory, async s =>
        {
            var db = s.GetRequiredService<ApplicationDbContext>();
            foreach (var (bolum, rol) in new[]
                     {
                         (Bolum, Roller.BolumBaskani), (Bolum, Roller.FakulteSekreteri), (Bolum, Roller.BolumSekreteri),
                         (DigerBolum, Roller.StajKomisyonu), (Bolum, Roller.EtikKurulUyesi),
                     })
            {
                db.BolumGorevAtamalari.Add(new BolumGorevAtamasi
                {
                    Fakulte = Fakulte, Bolum = bolum, Sicil = ArasGorSicil, Rol = rol,
                    AtayanKullaniciId = "deneme", AtamaZamaniUtc = DateTime.UtcNow,
                });
            }

            return await db.SaveChangesAsync();
        });

        await GirisAsync(factory, ArasGorEposta, _api.Sifre);

        Assert.Equal(Sirali(Roller.Akademisyen, Roller.EtikKurulUyesi), await RollerAsync(factory, "abayram"));
    }

    // ---- Form güvenliği ----

    [Fact]
    public async Task Antiforgery_olmayan_POST_reddedilir()
    {
        var factory = Fabrika();
        var baskan = await BaskanAsync(factory);
        var hoca = await HocaAsync(factory, Bolum, Roller.Danisman);
        var client = await GirisAsync(factory, baskan);

        foreach (var (islem, rol) in new[] { ("Ekle", Roller.StajKomisyonu), ("Kaldir", Roller.Danisman) })
        {
            var yanit = await GonderAsync(client, islem, hoca.Anahtar, rol, token: null);
            Assert.Equal(HttpStatusCode.BadRequest, yanit.StatusCode);
        }

        Assert.Equal(Sirali(Roller.Akademisyen, Roller.Danisman), await RollerAsync(factory, hoca.KullaniciAdi));
    }

    [Fact]
    public async Task Istek_siniri_bu_sayfada_da_gecerlidir()
    {
        var factory = Fabrika();
        var client = await GirisAsync(factory, await BaskanAsync(factory));
        var hoca = await HocaAsync(factory);
        var token = await TokenAsync(client, hoca.Anahtar);

        for (var i = 0; i < 10; i++)
        {
            Assert.NotEqual(HttpStatusCode.TooManyRequests,
                (await GonderAsync(client, "Ekle", hoca.Anahtar, "yok", token)).StatusCode);
        }

        Assert.Equal(HttpStatusCode.TooManyRequests,
            (await GonderAsync(client, "Ekle", hoca.Anahtar, Roller.Danisman, token)).StatusCode);
    }

    // ---- Migration ----

    [Fact]
    public async Task Migration_SQLite_uzerinde_uygulanir_ve_ayni_atama_iki_kez_yazilamaz()
    {
        await using var baglanti = new SqliteConnection("Data Source=:memory:");
        await baglanti.OpenAsync();
        await using var db = new ApplicationDbContext(
            new DbContextOptionsBuilder<ApplicationDbContext>().UseSqlite(baglanti).Options);
        // Yalnızca bu turun migration'ı: önceki migration'ların nvarchar(max) türlerini SQLite okuyamaz.
        var komutlar = db.GetService<IMigrationsSqlGenerator>().Generate(new BolumGorevAtamalari().UpOperations);
        foreach (var komut in komutlar)
        {
            await db.Database.ExecuteSqlRawAsync(komut.CommandText);
        }

        BolumGorevAtamasi Atama(int id) => new()
        {
            Id = id, Fakulte = Fakulte, Bolum = Bolum, Sicil = "1", Rol = Roller.Danisman,
            AtayanKullaniciId = "deneme", AtamaZamaniUtc = DateTime.UtcNow,
        };
        db.BolumGorevAtamalari.Add(Atama(1));
        await db.SaveChangesAsync();
        db.BolumGorevAtamalari.Add(Atama(2));
        await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
    }
}
