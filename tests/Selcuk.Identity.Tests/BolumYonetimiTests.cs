using System.Net;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.Caching.Memory;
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
    private const string ArasGorAnahtar = "e:" + ArasGorEposta;

    /// <summary>/ayarlar'da Bilgisayar Mühendisliği'nin başkanı (aynı zamanda danışman); yapılandırmada eşlemesi yok.</summary>
    private const string ApiBaskanEposta = "oekinci@selcuk.edu.tr";

    /// <summary>Makine Mühendisliği'nin danışman listesinde.</summary>
    private const string DigerBolumEposta = "oakin@selcuk.edu.tr";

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
            ayarlar["KurumsalHesap:EkRoller:ekaraca@selcuk.edu.tr:0"] = Roller.BolumBaskani;
            ayarlar["KurumsalHesap:EkRoller:ekaraca@selcuk.edu.tr:1"] = Roller.BolumKuruluUyesi;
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

        factory.Services.GetRequiredService<IConfiguration>()["KurumsalHesap:EkRoller:ekaraca@selcuk.edu.tr:0"] =
            Roller.MudekKomisyonu;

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
    public async Task Baska_bolumun_danismani_reddedilir()
    {
        var factory = Fabrika(kurumsal: true);
        var client = await GirisAsync(factory, BaskanEposta, _api.Sifre);
        var token = await TokenAsync(client, ArasGorAnahtar);

        var html = await SonucAsync(client,
            await GonderAsync(client, "Ekle", "e:" + DigerBolumEposta, Roller.StajKomisyonu, token));

        Assert.Contains("Bu kişi bölümünde bulunamadı.", html);
        Assert.Empty(await AtamalarAsync(factory));
        var kayit = await RetAsync(factory, "hedef-bolumde-degil");
        Assert.Contains($"hedef=eposta:{DigerBolumEposta}", kayit.Ayrinti);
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
        var token = await TokenAsync(client, ArasGorAnahtar);

        await SonucAsync(client, await GonderAsync(client, "Ekle", ArasGorAnahtar, Roller.BolumSekreteri, token));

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
        var token = await TokenAsync(client, ArasGorAnahtar);

        var html = await SonucAsync(client,
            await GonderAsync(client, "Ekle", ArasGorAnahtar, Roller.StajKomisyonu, token));

        Assert.Contains("Staj komisyonu üyesi · Başkan ataması", await MetinAsync(client, Sayfa));
        Assert.Contains("görevi verildi.", html);
        // Kurumsal kişinin anahtarı e-postadır; sicil yazılmaz.
        var atama = Assert.Single(await AtamalarAsync(factory));
        Assert.Equal((Fakulte, Bolum, ArasGorEposta, (string?)null, Roller.StajKomisyonu),
            (atama.Fakulte, atama.Bolum, atama.Eposta, atama.Sicil, atama.Rol));
        Assert.Equal((await factory.KullaniciAsync("ekaraca")).Id, atama.AtayanKullaniciId);
        await KayitAsync(factory, DenetimOlayi.BolumGorevAtandi, "hedef=eposta:" + ArasGorEposta);

        var hedef = await GirisAsync(factory, ArasGorEposta, _api.Sifre);
        var pkce = OidcYardimcisi.Pkce.Yeni();
        var code = await OidcYardimcisi.KodAlAsync(hedef, pkce, Istemciler.DemoObisClientId,
            Istemciler.DemoObisRedirectUri, "openid profile roles");
        var yanit = await OidcYardimcisi.TokenIsteAsync(hedef, code, pkce.Verifier, secret);
        using var json = JsonDocument.Parse(await yanit.Content.ReadAsStringAsync());
        var roller = OidcYardimcisi.JwtGovdesi(json.RootElement.GetProperty("id_token").GetString()!)
            .GetProperty("role").EnumerateArray().Select(r => r.GetString()!).ToArray();
        Assert.Equal(Sirali(Roller.Akademisyen, Roller.Danisman, Roller.StajKomisyonu), Sirali(roller));
    }

    [Fact]
    public async Task Girisli_kurumsal_kisinin_oturumu_atamada_ve_kaldirmada_kapanir()
    {
        var factory = Fabrika(kurumsal: true);
        var hedef = await GirisAsync(factory, ArasGorEposta, _api.Sifre);
        var client = await GirisAsync(factory, BaskanEposta, _api.Sifre);
        var token = await TokenAsync(client, ArasGorAnahtar);

        await SonucAsync(client, await GonderAsync(client, "Ekle", ArasGorAnahtar, Roller.MezuniyetKomisyonu, token));

        Assert.Equal(HttpStatusCode.Redirect, (await hedef.GetAsync("/Account/Hesabim")).StatusCode);
        Assert.Equal(Sirali(Roller.Akademisyen, Roller.Danisman, Roller.MezuniyetKomisyonu), await RollerAsync(factory, "abayram"));
        var yeniden = await GirisAsync(factory, ArasGorEposta, _api.Sifre);
        await MetinAsync(yeniden, "/Account/Hesabim");

        await SonucAsync(client, await GonderAsync(client, "Kaldir", ArasGorAnahtar, Roller.MezuniyetKomisyonu, token));

        Assert.Equal(HttpStatusCode.Redirect, (await yeniden.GetAsync("/Account/Hesabim")).StatusCode);
        Assert.Equal(Sirali(Roller.Akademisyen, Roller.Danisman), await RollerAsync(factory, "abayram"));
        Assert.Empty(await AtamalarAsync(factory));
        await GirisAsync(factory, ArasGorEposta, _api.Sifre);
        Assert.Equal(Sirali(Roller.Akademisyen, Roller.Danisman), await RollerAsync(factory, "abayram"));
    }

    [Fact]
    public async Task Fakulte_sistemi_ve_yapilandirma_rolleri_salt_okunurdur()
    {
        var factory = Fabrika(kurumsal: true);
        // Yapılandırma açılışta okunur; ikinci bir kişi için eşleme testte doğrudan eklenir.
        var ekRoller = (Dictionary<string, string[]>)factory.Services.GetRequiredService<KurumsalHesapAyarlari>().EkRoller;
        ekRoller[ArasGorEposta] = [Roller.MudekKomisyonu];
        var client = await GirisAsync(factory, BaskanEposta, _api.Sifre);
        var anahtar = ArasGorAnahtar;
        var token = await TokenAsync(client, anahtar);

        // /ayarlar'daki başkanlık da fakülte sistemi kaynağıdır (salt okunur).
        Assert.Matches(new Regex($"data-gorev=\"{Roller.BolumBaskani}\"[\\s\\S]*?Fakülte sistemi[\\s\\S]*?Buradan değiştirilemez"),
            await MetinAsync(client, KisiAdresi("e:" + ApiBaskanEposta)));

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
    public async Task API_kapaliyken_yalnizca_yerel_kisiler_listelenir_ve_epostayla_islem_yapilmaz()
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
            await GonderAsync(client, "Ekle", ArasGorAnahtar, Roller.Danisman, token));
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
                    Fakulte = Fakulte, Bolum = bolum, Eposta = ArasGorEposta, Rol = rol,
                    AtayanKullaniciId = "deneme", AtamaZamaniUtc = DateTime.UtcNow,
                });
            }

            // E-postaya taşınamamış eski sicil kaydı hiçbir kişiye uygulanmaz.
            db.BolumGorevAtamalari.Add(new BolumGorevAtamasi
            {
                Fakulte = Fakulte, Bolum = Bolum, Sicil = "17947", Rol = Roller.MudekKomisyonu,
                AtayanKullaniciId = "deneme", AtamaZamaniUtc = DateTime.UtcNow,
            });
            return await db.SaveChangesAsync();
        });

        await GirisAsync(factory, ArasGorEposta, _api.Sifre);

        Assert.Equal(Sirali(Roller.Akademisyen, Roller.Danisman, Roller.EtikKurulUyesi), await RollerAsync(factory, "abayram"));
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

    // ---- Başkanlık kaynağı: /ayarlar ve yapılandırma ----

    private static void AyarOnbelleginiBosalt(SelcukIdentityFactory factory)
    {
        var adres = factory.Services.GetRequiredService<KurumsalHesapAyarlari>().ApiAdresi;
        var onbellek = factory.Services.GetRequiredService<IMemoryCache>();
        onbellek.Remove($"kurumsal-ayarlar:{adres}");
        onbellek.Remove($"kurumsal-ayarlar-hata:{adres}");
    }

    [Fact]
    public async Task Ayarlardaki_baskan_epostasi_bolum_baskani_yapar_ve_yapilandirmayla_birlesir()
    {
        var factory = Fabrika(kurumsal: true);
        var ekRoller = (Dictionary<string, string[]>)factory.Services.GetRequiredService<KurumsalHesapAyarlari>().EkRoller;
        ekRoller[ApiBaskanEposta] = [Roller.BolumKuruluUyesi];

        var client = await GirisAsync(factory, ApiBaskanEposta, _api.Sifre);

        // API: akademisyen + danışman + başkan (/ayarlar); yapılandırma: kurul üyeliği.
        Assert.Equal(Sirali(Roller.Akademisyen, Roller.Danisman, Roller.BolumBaskani, Roller.BolumKuruluUyesi),
            await RollerAsync(factory, "oekinci"));
        Assert.True(BaglantiVar(await MetinAsync(client, "/")));
        Assert.Contains($"Bölüm yönetimi: {Bolum}", await MetinAsync(client, Sayfa));
        // /ayarlar önbellekte: girişte ve her sayfa isteğinde yeniden sorulmaz.
        Assert.Equal(1, _api.Istekler.Count(i => i.Adres.AbsolutePath.EndsWith("/ayarlar", StringComparison.Ordinal)));
    }

    [Fact]
    public async Task API_kullanilamazken_API_kaynakli_baskanlik_verilmez_yapilandirmadaki_gecerli_kalir()
    {
        var factory = Fabrika(kurumsal: true);
        var apiBaskani = await GirisAsync(factory, ApiBaskanEposta, _api.Sifre);
        var yapilandirmaBaskani = await GirisAsync(factory, BaskanEposta, _api.Sifre);
        await MetinAsync(apiBaskani, Sayfa);
        await MetinAsync(yapilandirmaBaskani, Sayfa);

        // Önbellek süresi doldu ve API'ye ulaşılamıyor (fail-closed).
        AyarOnbelleginiBosalt(factory);
        _api.Kural = (_, _) => throw new HttpRequestException("bağlantı yok");

        await MetinAsync(apiBaskani, Sayfa, HttpStatusCode.Forbidden);
        Assert.False(BaglantiVar(await MetinAsync(apiBaskani, "/")));
        Assert.Contains($"Bölüm yönetimi: {Bolum}", await MetinAsync(yapilandirmaBaskani, Sayfa));
        await RetAsync(factory, "baskan-degil");

        // Sözleşmeye uymayan yanıtta da aynı.
        AyarOnbelleginiBosalt(factory);
        _api.Kural = (_, _) => Task.FromResult<HttpResponseMessage?>(SahteKurumsalApi.Json("{}", HttpStatusCode.UnprocessableEntity));
        await MetinAsync(apiBaskani, Sayfa, HttpStatusCode.Forbidden);

        // API geri gelince başkanlık yeniden geçerli (yeniden giriş gerekmez).
        AyarOnbelleginiBosalt(factory);
        _api.Kural = null;
        Assert.Contains($"Bölüm yönetimi: {Bolum}", await MetinAsync(apiBaskani, Sayfa));
    }

    [Fact]
    public async Task Ayarlarda_baskan_degisince_eski_baskan_cerezle_403_alir()
    {
        var factory = Fabrika(kurumsal: true);
        var client = await GirisAsync(factory, ApiBaskanEposta, _api.Sifre);
        await MetinAsync(client, Sayfa);

        var ayarlar = SahteKurumsalApi.OrnekDugumu("ayarlar.json");
        ayarlar["bolumler"]![0]!["bolum_baskani_eposta"] = "yenibaskan@selcuk.edu.tr";
        _api.Veri["ayarlar"] = ayarlar.ToJsonString();
        AyarOnbelleginiBosalt(factory);

        // Kullanıcı kaydında rol hâlâ var (yeniden giriş yok); güncel kaynak yetmiyor.
        Assert.Contains(Roller.BolumBaskani, await RollerAsync(factory, "oekinci"));
        await MetinAsync(client, Sayfa, HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task Kurumsal_listede_bolum_danismanlari_ve_baskan_notla_birlikte_epostasiz_ve_baska_bolum_yok()
    {
        var factory = Fabrika(kurumsal: true);
        var client = await GirisAsync(factory, BaskanEposta, _api.Sifre);

        var html = await MetinAsync(client, Sayfa);

        Assert.Contains("data-not=\"danisman-listesi\"", html);
        Assert.Contains("yalnızca danışmanlık öğrencisi olan öğretim elemanları listelenir", html);
        Assert.Contains("Aleyna Bayram", html);
        Assert.Contains("Onur Ekinci", html);
        Assert.Contains($"data-kisi=\"{ArasGorAnahtar}\"", html);
        Assert.DoesNotContain("Epostasız", html);
        Assert.DoesNotContain("Onur Akın", html);
        Assert.Contains("GET /testapi/birim/033001/danismanlar",
            _api.Istekler.Select(i => $"{i.Yontem} {i.Adres.AbsolutePath}"));

        // Yerel (kurumsal giriş kapalı) kurulumda not yok.
        var yerel = Fabrika();
        var baskan = await BaskanAsync(yerel);
        Assert.DoesNotContain("data-not=\"danisman-listesi\"", await MetinAsync(await GirisAsync(yerel, baskan), Sayfa));
    }

    // ---- Migration ----

    /// <summary>Migration'ların SQLite'ta çalıştırılması (EnsureCreated değil): önceki ve bu turun migration'ı.</summary>
    private static async Task<ApplicationDbContext> MigrationVeritabaniAsync(SqliteConnection baglanti, Func<ApplicationDbContext, Task>? arada = null)
    {
        await baglanti.OpenAsync();
        var db = new ApplicationDbContext(new DbContextOptionsBuilder<ApplicationDbContext>().UseSqlite(baglanti).Options);
        // Taşıma SQL'inin okuduğu iki Identity tablosu (yalnızca gereken sütunlar); önceki migration'ların nvarchar(max)
        // türlerini SQLite okuyamadığı için Identity migration'ları çalıştırılmaz.
        await db.Database.ExecuteSqlRawAsync(
            "CREATE TABLE AspNetUserClaims (Id INTEGER PRIMARY KEY, UserId TEXT NOT NULL, ClaimType TEXT, ClaimValue TEXT)");
        await db.Database.ExecuteSqlRawAsync(
            "CREATE TABLE AspNetUserLogins (LoginProvider TEXT NOT NULL, ProviderKey TEXT NOT NULL, UserId TEXT NOT NULL, "
            + "PRIMARY KEY (LoginProvider, ProviderKey))");
        var uretici = db.GetService<IMigrationsSqlGenerator>();
        foreach (var komut in uretici.Generate(new BolumGorevAtamalari().UpOperations))
        {
            await db.Database.ExecuteSqlRawAsync(komut.CommandText);
        }

        if (arada is not null)
        {
            await arada(db);
        }

        foreach (var komut in uretici.Generate(new BolumGorevAtamaEpostasi().UpOperations, db.GetService<IDesignTimeModel>().Model))
        {
            await db.Database.ExecuteSqlRawAsync(komut.CommandText);
        }

        return db;
    }

    [Fact]
    public async Task Migration_SQLite_uzerinde_uygulanir_ve_ayni_atama_iki_kez_yazilamaz()
    {
        await using var baglanti = new SqliteConnection("Data Source=:memory:");
        await using var db = await MigrationVeritabaniAsync(baglanti);

        BolumGorevAtamasi Atama(int id, string? sicil, string? eposta) => new()
        {
            Id = id, Fakulte = Fakulte, Bolum = Bolum, Sicil = sicil, Eposta = eposta, Rol = Roller.Danisman,
            AtayanKullaniciId = "deneme", AtamaZamaniUtc = DateTime.UtcNow,
        };
        db.BolumGorevAtamalari.Add(Atama(1, null, ArasGorEposta));
        await db.SaveChangesAsync();
        db.BolumGorevAtamalari.Add(Atama(2, null, ArasGorEposta));
        await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
        db.ChangeTracker.Clear();

        // Eski sicil kayıtlarının tekilliği de sürer; e-postasız iki kayıt (sicil yok) birbirini engellemez.
        db.BolumGorevAtamalari.Add(Atama(3, "1", null));
        await db.SaveChangesAsync();
        db.BolumGorevAtamalari.Add(Atama(4, "1", null));
        await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
    }

    [Fact]
    public async Task Migration_eski_sicil_atamalarini_epostaya_tasir_eslenemeyenleri_silmez()
    {
        await using var baglanti = new SqliteConnection("Data Source=:memory:");
        await using var db = await MigrationVeritabaniAsync(baglanti, async eski =>
        {
            foreach (var komut in new[]
                     {
                         // u1: kurumsal (ekaraca), iki sicil claim'i; u2: sicil claim'i var, kurumsal bağlantısı yok;
                         // u3 ve u4: aynı sicil, farklı e-postalar (belirsiz).
                         "INSERT INTO AspNetUserClaims (UserId, ClaimType, ClaimValue) VALUES ('u1', 'sicil', '7121')",
                         "INSERT INTO AspNetUserClaims (UserId, ClaimType, ClaimValue) VALUES ('u1', 'sicil', '7122')",
                         "INSERT INTO AspNetUserClaims (UserId, ClaimType, ClaimValue) VALUES ('u2', 'sicil', '17947')",
                         "INSERT INTO AspNetUserClaims (UserId, ClaimType, ClaimValue) VALUES ('u3', 'sicil', '5555')",
                         "INSERT INTO AspNetUserClaims (UserId, ClaimType, ClaimValue) VALUES ('u4', 'sicil', '5555')",
                         "INSERT INTO AspNetUserLogins (LoginProvider, ProviderKey, UserId) VALUES ('KurumsalHesap', 'ekaraca@selcuk.edu.tr', 'u1')",
                         "INSERT INTO AspNetUserLogins (LoginProvider, ProviderKey, UserId) VALUES ('KurumsalHesap', 'bir@selcuk.edu.tr', 'u3')",
                         "INSERT INTO AspNetUserLogins (LoginProvider, ProviderKey, UserId) VALUES ('KurumsalHesap', 'iki@selcuk.edu.tr', 'u4')",
                         "INSERT INTO AspNetUserLogins (LoginProvider, ProviderKey, UserId) VALUES ('Baska', 'u2@test.local', 'u2')",
                     })
            {
                await eski.Database.ExecuteSqlRawAsync(komut);
            }

            // Eski şema: Eposta sütunu yok, Sicil zorunlu.
            foreach (var (id, sicil, rol) in new[]
                     {
                         (1, "7121", Roller.StajKomisyonu), (2, "7122", Roller.StajKomisyonu), (3, "7121", Roller.MudekKomisyonu),
                         (4, "17947", Roller.StajKomisyonu), (5, "999", Roller.StajKomisyonu), (6, "5555", Roller.StajKomisyonu),
                     })
            {
                await eski.Database.ExecuteSqlRawAsync(
                    "INSERT INTO BolumGorevAtamalari (Id, Fakulte, Bolum, Sicil, Rol, AtayanKullaniciId, AtamaZamaniUtc) "
                    + "VALUES ({0}, {1}, {2}, {3}, {4}, 'deneme', '2026-12-01 10:00:00')", id, Fakulte, Bolum, sicil, rol);
            }
        });

        var kayitlar = await db.BolumGorevAtamalari.AsNoTracking().OrderBy(a => a.Id).ToListAsync();

        // Hiçbir kayıt silinmez; sicil korunur.
        Assert.Equal([1, 2, 3, 4, 5, 6], kayitlar.Select(a => a.Id));
        Assert.Equal(["7121", "7122", "7121", "17947", "999", "5555"], kayitlar.Select(a => a.Sicil));
        // 1 ve 3 taşındı; 2 aynı kişiye aynı görevin tekrarı (en eski kalır); 4 kurumsal değil; 5 eşleşmiyor; 6 belirsiz.
        Assert.Equal(["ekaraca@selcuk.edu.tr", null, "ekaraca@selcuk.edu.tr", null, null, null], kayitlar.Select(a => a.Eposta));
        Assert.Equal(4, kayitlar.Count(a => a.Eposta is null));
    }
}
