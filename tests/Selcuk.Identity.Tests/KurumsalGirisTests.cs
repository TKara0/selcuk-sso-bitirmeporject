using System.Collections.Concurrent;
using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Selcuk.Identity.Data;
using Selcuk.Identity.Hesap;
using Selcuk.Identity.Kurumsal;
using Selcuk.Identity.Pages.Account;

namespace Selcuk.Identity.Tests;

/// <summary>
/// Kurumsal hesapla giriş (KurumsalHesap:Mod = TestApi). API yerine <see cref="SahteKurumsalApi"/>; ağa çıkılmaz.
/// </summary>
public sealed class KurumsalGirisTests : IDisposable
{
    private const string Personel = "ekaraca@selcuk.edu.tr";
    private static readonly string OgrenciNo = (string)SahteKurumsalApi.OrnekDugumu("ogrenci.json")["ogrenci_no"]!;
    private static readonly string Ogrenci = OgrenciNo + "@ogr.selcuk.edu.tr";

    private readonly SahteKurumsalApi _api = new();
    private readonly LogYakalayici _loglar = new();
    private readonly List<SelcukIdentityFactory> _fabrikalar = [];
    private readonly SelcukIdentityFactory _factory;

    public KurumsalGirisTests() => _factory = Fabrika();

    public void Dispose() => _fabrikalar.ForEach(f => f.Dispose());

    private static Dictionary<string, string?> Ayarlar() => new()
    {
        ["KurumsalHesap:Mod"] = "TestApi",
        ["KurumsalHesap:ApiAdresi"] = SahteKurumsalApi.Kok,
        ["KurumsalHesap:EkRoller:ekaraca@selcuk.edu.tr:0"] = Roller.BolumBaskani,
        ["KurumsalHesap:EkRoller:ekaraca@selcuk.edu.tr:1"] = Roller.BolumKuruluUyesi,
    };

    /// <summary>
    /// Öğrenci e-postasıyla giriş varsayılan kapalı; öğrenci yolunu sınayan testler açar. R27'den beri açmak iki ayar
    /// ister: OgrenciGirisi=true ve OgrenciNoKurali=EpostaYerelKismi (yalnızca biri açıkken: OgrenciNoKuraliTests).
    /// </summary>
    private SelcukIdentityFactory OgrenciAcik() => Fabrika(("KurumsalHesap:OgrenciGirisi", "true"),
        ("KurumsalHesap:OgrenciNoKurali", KurumsalHesapAyarlari.KuralEpostaYerelKismi));

    private IEnumerable<string> Yollar => _api.Istekler.Select(i => $"{i.Yontem} {i.Adres.AbsolutePath["/testapi/".Length..]}");

    private SelcukIdentityFactory Fabrika(params (string Anahtar, string? Deger)[] degisiklikler)
    {
        var ayarlar = Ayarlar();
        foreach (var (anahtar, deger) in degisiklikler)
        {
            ayarlar[anahtar] = deger;
        }

        var factory = new SelcukIdentityFactory(services =>
        {
            services.AddHttpClient(KurumsalApiIstemcisi.HttpIstemciAdi).ConfigurePrimaryHttpMessageHandler(() => _api);
            services.AddSingleton<ILoggerProvider>(_loglar);
        }, ayarlar);
        _fabrikalar.Add(factory);
        return factory;
    }

    // ---- Yardımcılar ----

    private static async Task<string> SayfaAsync(HttpResponseMessage yanit)
    {
        Assert.Equal(HttpStatusCode.OK, yanit.StatusCode);
        return WebUtility.HtmlDecode(await yanit.Content.ReadAsStringAsync());
    }

    private static Task<HttpResponseMessage> GirisAsync(SelcukIdentityFactory factory, string girilen, string sifre) =>
        SelcukIdentityFactory.GirisYapAsync(factory.HttpsIstemcisi(), girilen, sifre);

    private async Task<HttpClient> GirisliAsync(SelcukIdentityFactory factory, string eposta)
    {
        var client = factory.HttpsIstemcisi();
        var yanit = await SelcukIdentityFactory.GirisYapAsync(client, eposta, _api.Sifre);
        Assert.Equal(HttpStatusCode.Redirect, yanit.StatusCode);
        Assert.Equal("/", yanit.Headers.Location!.OriginalString);
        return client;
    }

    private static async Task<ApplicationUser?> BulAsync(SelcukIdentityFactory factory, string kullaniciAdi)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>().FindByNameAsync(kullaniciAdi);
    }

    private static async Task<string[]> RollerAsync(SelcukIdentityFactory factory, string kullaniciAdi)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var roller = await userManager.GetRolesAsync((await userManager.FindByNameAsync(kullaniciAdi))!);
        return [.. roller.Order(StringComparer.Ordinal)];
    }

    private static string[] Sirali(params string[] roller) => [.. roller.Order(StringComparer.Ordinal)];

    private int DogrulamaSayisi => _api.Istekler.Count(i => i.Yontem == "POST");

    // ---- Kapalı mod ve yerel hesaplar ----

    [Fact]
    public async Task Mod_kapaliyken_kurumsal_adresle_bile_APIye_istek_gitmez()
    {
        var factory = Fabrika(("KurumsalHesap:Mod", "Kapali"));

        var yanit = await GirisAsync(factory, Personel, _api.Sifre);

        Assert.Contains(LoginModel.GenelHataMesaji, await SayfaAsync(yanit));
        Assert.Empty(_api.Istekler);
        Assert.Null(await BulAsync(factory, "ekaraca"));
    }

    [Fact]
    public async Task TestApi_modunda_yerel_test_hesaplari_aynen_giriyor_ve_APIye_istek_gitmiyor()
    {
        var sifre = $"Aa1{Guid.NewGuid():N}";
        // Giriş sayfasının istek sınırı gevşetilmez: hesaplar sınır büyüklüğünde gruplara bölünür, her grup ayrı sunucuda.
        foreach (var grup in BaslangicVerisi.TestKullanicilari.Chunk(HizSiniri.VarsayilanDakikadaIstek))
        {
            var factory = Fabrika();
            await using (var scope = factory.Services.CreateAsyncScope())
            {
                var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
                foreach (var tanim in grup)
                {
                    await BaslangicVerisi.TestKullanicisiOlusturAsync(userManager, tanim, sifre, NullLogger.Instance);
                }
            }

            foreach (var tanim in grup)
            {
                var yanit = await GirisAsync(factory, tanim.KullaniciAdi, sifre);
                Assert.Equal(HttpStatusCode.Redirect, yanit.StatusCode);
            }
        }

        Assert.Empty(_api.Istekler);
    }

    [Fact]
    public async Task Giris_alaninin_etiketi_universite_epostasini_da_soyler()
    {
        var html = WebUtility.HtmlDecode(await _factory.HttpsIstemcisi().GetStringAsync("/Account/Login"));

        Assert.Contains("Kullanıcı adı veya üniversite e-postası", html);
    }

    // ---- Başarılı giriş ve profil ----

    [Fact]
    public async Task Ogrenci_ilk_giriste_sifresiz_olusturulur_profil_APIden_gelir()
    {
        var factory = OgrenciAcik();
        await GirisliAsync(factory, Ogrenci.ToUpperInvariant());

        var kullanici = (await BulAsync(factory, OgrenciNo))!;
        var ornek = SahteKurumsalApi.OrnekDugumu("ogrenci.json");
        Assert.Null(kullanici.PasswordHash);
        Assert.Equal(Ogrenci, kullanici.Email);
        Assert.Equal($"{(string)ornek["ad"]!} {(string)ornek["soyad"]!}", kullanici.AdSoyad);
        Assert.Equal("Teknoloji Fakültesi", kullanici.Fakulte);
        Assert.Equal("Bilgisayar Mühendisliği", kullanici.Bolum);
        Assert.Equal([Roller.Ogrenci], await RollerAsync(factory, OgrenciNo));

        await using var scope = factory.Services.CreateAsyncScope();
        var baglanti = Assert.Single(await scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>()
            .GetLoginsAsync(kullanici));
        Assert.Equal((KurumsalGiris.Saglayici, Ogrenci), (baglanti.LoginProvider, baglanti.ProviderKey));

        Assert.Equal(["POST /testapi/hesap/dogrula", $"GET /testapi/ogrenci/{OgrenciNo}"],
            _api.Istekler.Select(i => $"{i.Yontem} {i.Adres.AbsolutePath}"));
        await factory.DenetimKayitlariAsync(k => k.Any(x =>
            x.OlayTuru == DenetimOlayi.KurumsalGirisBasarili && x.KullaniciId == kullanici.Id));
    }

    [Fact]
    public async Task Ogrenci_epostasiyla_giris_varsayilan_kapali_APIye_istek_gitmez_ayri_mesaj()
    {
        var yanit = await GirisAsync(_factory, Ogrenci, _api.Sifre);

        var html = await SayfaAsync(yanit);
        Assert.Contains(KurumsalGiris.OgrenciGirisiKapaliMesaji, html);
        Assert.DoesNotContain(KurumsalGiris.ServisHataMesaji, html);
        Assert.Empty(_api.Istekler);
        Assert.Null(await BulAsync(_factory, OgrenciNo));
        await _factory.DenetimKayitlariAsync(k => k.Any(x => x.OlayTuru == DenetimOlayi.KurumsalGirisBasarisiz
            && x.Ayrinti!.StartsWith("neden=ogrenci-girisi-kapali; ", StringComparison.Ordinal)));
    }

    [Fact]
    public async Task Personel_danisman_listesinden_bulunur_akademisyen_danisman_ve_yapilandirmadan_bolum_baskani_olur()
    {
        var client = await GirisliAsync(_factory, Personel);

        var kullanici = (await BulAsync(_factory, "ekaraca"))!;
        Assert.Null(kullanici.PasswordHash);
        Assert.Equal(Personel, kullanici.Email);
        Assert.Equal("Ecrin Karaca", kullanici.AdSoyad);
        Assert.Equal("Teknoloji Fakültesi", kullanici.Fakulte);
        Assert.Equal("Bilgisayar Mühendisliği", kullanici.Bolum);
        Assert.Equal(Sirali(Roller.Akademisyen, Roller.Danisman, Roller.BolumBaskani, Roller.BolumKuruluUyesi),
            await RollerAsync(_factory, "ekaraca"));

        var hesabim = WebUtility.HtmlDecode(await client.GetStringAsync("/Account/Hesabim"));
        Assert.Contains("Ecrin Karaca", hesabim);
        Assert.Contains("Bölüm başkanı (Bilgisayar Mühendisliği)", hesabim);
        Assert.DoesNotContain("Şifreyi değiştir", hesabim);
        // Sırayla: doğrulama, bölümler (/ayarlar), danışmanlık, danışmansa bölüm danışman listeleri.
        Assert.Equal(["POST hesap/dogrula", "GET ayarlar", $"GET danisman/{Personel}", "GET birim/033001/danismanlar",
            "GET birim/033002/danismanlar", "GET birim/033003/danismanlar"], Yollar);
    }

    [Theory]
    [InlineData("abayram", "akademisyen,danisman", "Bilgisayar Mühendisliği", true)]
    [InlineData("oekinci", "akademisyen,danisman,bolum_baskani", "Bilgisayar Mühendisliği", true)] // danışman ve başkan
    [InlineData("sari", "akademisyen,bolum_baskani", "Elektrik-Elektronik Mühendisliği", false)] // yalnızca /ayarlar'da
    public async Task Unvana_gore_rol_ve_APIdeki_bolume_gore_bolum(string yerel, string roller, string bolum, bool danisman)
    {
        await GirisliAsync(_factory, yerel + "@selcuk.edu.tr");

        Assert.Equal(Sirali(roller.Split(',')), await RollerAsync(_factory, yerel));
        Assert.Equal(bolum, (await BulAsync(_factory, yerel))!.Bolum);
        // Danışman değilse (GET danisman/{eposta} 404) bölüm danışman listeleri istenmez.
        Assert.Equal(danisman, Yollar.Any(y => y.StartsWith("GET birim/", StringComparison.Ordinal)));
    }

    [Fact]
    public async Task Kurala_uymayan_ek_rol_eslemesi_hic_uygulanmaz()
    {
        // Akademisyene yalnızca idari personele verilebilen görev eşlenmiş: yalnızca API'den gelen roller kalır.
        var factory = Fabrika(("KurumsalHesap:EkRoller:abayram@selcuk.edu.tr:0", Roller.FakulteSekreteri));

        await GirisliAsync(factory, "abayram@selcuk.edu.tr");

        Assert.Equal(Sirali(Roller.Akademisyen, Roller.Danisman), await RollerAsync(factory, "abayram"));
    }

    [Theory]
    [InlineData("ekaraca@selcuk.edu.tr")]
    [InlineData("EKaraca@Selcuk.Edu.Tr")]
    [InlineData("  EKARACA@SELCUK.EDU.TR ")]
    public async Task Personelin_kimligi_kucuk_harfli_eposta_kullanici_adi_yerel_kisim(string girilen)
    {
        await GirisliAsync(_factory, girilen);

        var kullanici = (await BulAsync(_factory, "ekaraca"))!;
        Assert.Equal(Personel, kullanici.Email);
        await using var scope = _factory.Services.CreateAsyncScope();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        Assert.Equal(kullanici.Id, (await userManager.FindByLoginAsync(KurumsalGiris.Saglayici, Personel))!.Id);
        var claimler = await userManager.GetClaimsAsync(kullanici);
        Assert.Equal(Personel, Assert.Single(claimler, c => c.Type == "personel_eposta").Value);
        // Sicil artık yazılmaz ve e-postadan türetilmez.
        Assert.DoesNotContain(claimler, c => c.Type == "sicil");
        Assert.Contains($"GET danisman/{Personel}", Yollar);
    }

    [Theory]
    [InlineData("Prof. Dr.", true)]
    [InlineData("Doç. Dr.", true)]
    [InlineData("Dr. Öğr. Üyesi", true)]
    [InlineData("Öğr. Gör.", true)]
    [InlineData("Öğr. Gör. Dr.", true)]
    [InlineData("Arş. Gör.", true)]
    [InlineData("Arş. Gör. Dr.", true)]
    [InlineData("Fakülte Sekreteri", false)]
    [InlineData("Memur", false)]
    [InlineData("Şef", false)]
    [InlineData("Teknisyen", false)]
    [InlineData("Bilgisayar İşletmeni", false)]
    public void Unvandan_kullanici_turu(string unvan, bool akademik)
    {
        Assert.Equal(akademik ? [Roller.Akademisyen] : [Roller.Personel], KurumsalKurallar.PersonelRolleri(unvan, false));
        Assert.Equal(akademik ? [Roller.Akademisyen, Roller.Danisman] : [Roller.Personel],
            KurumsalKurallar.PersonelRolleri(unvan, true));
    }

    [Fact]
    public async Task Ikinci_giriste_profil_ve_roller_yenilenir_eski_oturum_kapanir()
    {
        var ilk = await GirisliAsync(_factory, Personel);
        var kimlik = (await BulAsync(_factory, "ekaraca"))!.Id;

        // Kişi Makine Mühendisliği'nin danışman listesine geçti, adı değişti, öğrencisi kalmadı.
        var bilgisayar = SahteKurumsalApi.OrnekDugumu("birim_033001_danismanlar.json");
        var danismanlar = bilgisayar["danismanlar"]!.AsArray();
        var satir = danismanlar[0]!;
        danismanlar.RemoveAt(0);
        _api.Veri["birim/033001/danismanlar"] = bilgisayar.ToJsonString();
        var makine = SahteKurumsalApi.OrnekDugumu("birim_033003_danismanlar.json");
        satir["unvan_ad_soyad"] = "Doç. Dr. Ecrin Yeni Karaca";
        satir["ogrenci_sayisi"] = 0;
        makine["danismanlar"]!.AsArray().Add(satir.DeepClone());
        _api.Veri["birim/033003/danismanlar"] = makine.ToJsonString();
        _api.Veri[$"danisman/{Personel}"] =
            $$"""{"unvan_ad_soyad":"Doç. Dr. Ecrin Yeni Karaca","eposta":"{{Personel}}","ogrenci_sayisi":0,"ogrenciler":[]}""";

        await GirisliAsync(_factory, Personel);

        var kullanici = (await BulAsync(_factory, "ekaraca"))!;
        Assert.Equal(kimlik, kullanici.Id);
        Assert.Equal("Ecrin Yeni Karaca", kullanici.AdSoyad);
        Assert.Equal("Makine Mühendisliği", kullanici.Bolum);
        Assert.Null(kullanici.PasswordHash);
        Assert.Equal(Sirali(Roller.Akademisyen, Roller.BolumBaskani, Roller.BolumKuruluUyesi),
            await RollerAsync(_factory, "ekaraca"));
        // RolDegisikligiIslemi: eski oturum kapanır ve denetim kaydı yazılır.
        Assert.Equal(HttpStatusCode.Redirect, (await ilk.GetAsync("/Account/Hesabim")).StatusCode);
        await _factory.DenetimKayitlariAsync(k => k.Any(x => x.OlayTuru == DenetimOlayi.RolDegisti && x.KullaniciId == kimlik));
        // Şifre her girişte yeniden sorulur.
        Assert.Equal(2, DogrulamaSayisi);
    }

    // ---- Ret durumları ----

    [Theory]
    [InlineData("ekaraca@selcuk.edu.tr", true, "dogrulanmadi")]
    [InlineData("olmayan@selcuk.edu.tr", true, "dogrulanmadi")]
    [InlineData("olmayan@selcuk.edu.tr", false, "kisi-bulunamadi")]
    [InlineData("ekartal@selcuk.edu.tr", false, "kisi-bulunamadi")] // danışman ve başkan olmayan personel API'de yok
    [InlineData("999999999@ogr.selcuk.edu.tr", false, "kisi-bulunamadi")] // GET /ogrenci 404
    [InlineData("harfli@ogr.selcuk.edu.tr", false, "kisi-bulunamadi")]
    [InlineData("abelirsiz@selcuk.edu.tr", false, "kisi-belirsiz")] // iki bölümün danışman listesinde
    public async Task Reddedilen_giris_genel_mesaj_verir_kullanici_olusmaz_eposta_ozetle_yazilir(
        string eposta, bool yanlisSifre, string neden)
    {
        var factory = OgrenciAcik();
        var yanit = await GirisAsync(factory, eposta, yanlisSifre ? "YanlisSifre123" : _api.Sifre);

        var html = await SayfaAsync(yanit);
        Assert.Contains(LoginModel.GenelHataMesaji, html);
        Assert.DoesNotContain(KurumsalGiris.ServisHataMesaji, html);
        Assert.DoesNotContain(KurumsalGiris.SozlesmeHataMesaji, html);
        Assert.Null(await BulAsync(factory, eposta.Split('@')[0]));
        var kayitlar = await factory.DenetimKayitlariAsync(
            k => k.Any(x => x.OlayTuru == DenetimOlayi.KurumsalGirisBasarisiz));
        var kayit = Assert.Single(kayitlar, x => x.OlayTuru == DenetimOlayi.KurumsalGirisBasarisiz);
        Assert.Matches($"^neden={neden}; kullanici_adi_ozeti=h1:[0-9a-f]{{64}}$", kayit.Ayrinti!);
    }

    [Fact]
    public async Task Cok_uzun_sifre_ve_gecersiz_adres_APIye_gonderilmez()
    {
        var uzun = await GirisAsync(_factory, Personel, new string('a', 257));
        // Öğrenci girişi açıkken de geçersiz yerel kısım gönderilmez.
        var bozuk = await GirisAsync(OgrenciAcik(), "a/../b@ogr.selcuk.edu.tr", _api.Sifre);

        Assert.Contains(LoginModel.GenelHataMesaji, await SayfaAsync(uzun));
        Assert.Contains(LoginModel.GenelHataMesaji, await SayfaAsync(bozuk));
        Assert.Empty(_api.Istekler);
    }

    /// <summary>Yol, gövde, durum kodu, neden ve sözleşme uyuşmazlığı mı (değilse ulaşılamıyor: 5xx).</summary>
    public static TheoryData<string, string, int, string, bool> ServisHatalari() => new()
    {
        { "hesap/dogrula", "{}", 500, "http-500", false },
        { "hesap/dogrula", "{}", 503, "http-503", false },
        { "hesap/dogrula", "{}", 422, "http-422", true },
        { "hesap/dogrula", "{}", 404, "http-404", true }, // kayıt sorgusu olmayan uçta 404 sözleşme dışıdır
        { "hesap/dogrula", "bozuk{", 200, "beklenmeyen-yanit", true },
        { "hesap/dogrula", "<html></html>", 200, "beklenmeyen-yanit", true },
        { "hesap/dogrula", """{"eposta":"ekaraca@selcuk.edu.tr"}""", 200, "beklenmeyen-yanit", true },
        { "hesap/dogrula", """{"eposta":"baskasi@selcuk.edu.tr","dogrulandi":true}""", 200, "beklenmeyen-yanit", true },
        { "ayarlar", "{}", 503, "http-503", false },
        { "ayarlar", "bozuk[", 200, "beklenmeyen-yanit", true },
        { "ayarlar", "{}", 404, "http-404", true },
        { "birim/033001/danismanlar", """{"fakulte":"Teknoloji Fakültesi"}""", 200, "beklenmeyen-yanit", true },
        { "birim/033002/danismanlar", "{}", 422, "http-422", true },
        { "danisman/ekaraca@selcuk.edu.tr", "{}", 500, "http-500", false },
        { "danisman/ekaraca@selcuk.edu.tr", "{}", 422, "http-422", true },
    };

    [Theory]
    [MemberData(nameof(ServisHatalari))]
    public async Task Servis_hatasinda_giris_reddedilir_ulasilamiyor_ve_sozlesme_uyusmazligi_ayri(
        string yol, string govde, int durum, string neden, bool sozlesme)
    {
        _api.Kural = (istenen, _) => Task.FromResult(istenen == yol
            ? SahteKurumsalApi.Json(govde, (HttpStatusCode)durum)
            : null);

        await ServisHatasiBekleAsync(_factory, neden, sozlesme);
    }

    [Fact]
    public async Task Sorgu_ucunda_404_kayit_yok_sayilir_servis_hatasi_sayilmaz()
    {
        // Danışman değil (404): bölüm danışman listelerine bakılmaz; başkan da değilse kişi bulunamadı (genel mesaj).
        _api.Kural = (istenen, _) => Task.FromResult(istenen == "danisman/oakin@selcuk.edu.tr"
            ? SahteKurumsalApi.Json("""{"detail":"Bu e-posta adresiyle eşleştirilmiş danışman bulunamadı."}""", HttpStatusCode.NotFound)
            : null);
        var html = await SayfaAsync(await GirisAsync(_factory, "oakin@selcuk.edu.tr", _api.Sifre));
        Assert.Contains(LoginModel.GenelHataMesaji, html);
        Assert.DoesNotContain(KurumsalGiris.ServisHataMesaji, html);
        Assert.DoesNotContain(Yollar, y => y.StartsWith("GET birim/", StringComparison.Ordinal));

        // Tanımsız birim (404) atlanır; giriş sürer.
        _api.Kural = (istenen, _) => Task.FromResult(istenen == "birim/033002/danismanlar"
            ? SahteKurumsalApi.Json("""{"detail":"Birim bulunamadı."}""", HttpStatusCode.NotFound)
            : null);
        await GirisliAsync(_factory, Personel);
        Assert.Equal(Sirali(Roller.Akademisyen, Roller.Danisman, Roller.BolumBaskani, Roller.BolumKuruluUyesi),
            await RollerAsync(_factory, "ekaraca"));

        await _factory.DenetimKayitlariAsync(k => k.Any(x => x.OlayTuru == DenetimOlayi.KurumsalGirisBasarili));
        Assert.DoesNotContain(await _factory.DenetimKayitlariAsync(k => true), x => x.OlayTuru == DenetimOlayi.KurumsalServisHatasi);
        Assert.DoesNotContain(_loglar.Satirlar, m => m.Contains("sözleşmesi uyuşmuyor"));
    }

    [Fact]
    public async Task Zaman_asiminda_ve_baglanti_hatasinda_giris_reddedilir()
    {
        _api.Kural = async (_, iptal) =>
        {
            await Task.Delay(TimeSpan.FromSeconds(30), iptal);
            return null;
        };
        await ServisHatasiBekleAsync(Fabrika(("KurumsalHesap:ZamanAsimi", "00:00:00.3")), "zaman-asimi");

        _api.Kural = (_, _) => throw new HttpRequestException("bağlantı yok");
        await ServisHatasiBekleAsync(_factory, "ulasilamiyor");
    }

    private async Task ServisHatasiBekleAsync(SelcukIdentityFactory factory, string neden, bool sozlesme = false)
    {
        var (yerelAd, yerelSifre) = await factory.KullaniciOlusturAsync(Roller.Ogrenci);
        var client = factory.HttpsIstemcisi();

        var yanit = await SelcukIdentityFactory.GirisYapAsync(client, Personel, _api.Sifre);

        var html = await SayfaAsync(yanit);
        Assert.Contains(sozlesme ? KurumsalGiris.SozlesmeHataMesaji : KurumsalGiris.ServisHataMesaji, html);
        Assert.DoesNotContain(sozlesme ? KurumsalGiris.ServisHataMesaji : KurumsalGiris.SozlesmeHataMesaji, html);
        // Kullanıcıya durum kodu veya ayrıntı gösterilmez.
        Assert.DoesNotContain(neden, html);
        Assert.Null(await BulAsync(factory, "ekaraca"));
        Assert.Equal(HttpStatusCode.Redirect, (await client.GetAsync("/Account/Hesabim")).StatusCode);
        var tur = sozlesme ? "sozlesme-uyusmuyor" : "ulasilamiyor";
        await factory.DenetimKayitlariAsync(k => k.Any(x => x.OlayTuru == DenetimOlayi.KurumsalServisHatasi
            && x.Ayrinti!.StartsWith($"neden={neden}; tur={tur}", StringComparison.Ordinal)));
        // "Sözleşme uyuşmuyor" ayrı ve yalnızca uyuşmazlıkta loglanır (neden koduyla, içerik olmadan).
        Assert.Equal(sozlesme, _loglar.Satirlar.Any(m => m.Contains($"Fakülte API sözleşmesi uyuşmuyor: {neden}")));
        // Yerel giriş etkilenmez.
        Assert.Equal(HttpStatusCode.Redirect, (await GirisAsync(factory, yerelAd, yerelSifre)).StatusCode);
    }

    [Fact]
    public async Task Yonlendirme_izlenmez_ve_istemci_baska_sunucuya_istek_atamaz()
    {
        _api.Kural = (_, _) =>
        {
            var yonlendirme = new HttpResponseMessage(HttpStatusCode.TemporaryRedirect);
            yonlendirme.Headers.Location = new Uri("https://baska.test.local/testapi/hesap/dogrula");
            return Task.FromResult<HttpResponseMessage?>(yonlendirme);
        };
        var yanit = await GirisAsync(_factory, Personel, _api.Sifre);
        // Yönlendirme beklenmeyen bir koddur: sözleşme uyuşmuyor (genel mesaj).
        Assert.Contains(KurumsalGiris.SozlesmeHataMesaji, await SayfaAsync(yanit));
        Assert.Equal("kurumsal.test.local", Assert.Single(_api.Istekler).Adres.Host);

        var istemci = _factory.Services.GetRequiredService<IHttpClientFactory>()
            .CreateClient(KurumsalApiIstemcisi.HttpIstemciAdi);
        foreach (var adres in new[]
        {
            "https://baska.test.local/x", "http://kurumsal.test.local/testapi/health",
            "https://kurumsal.test.local:8443/testapi/health",
        })
        {
            await Assert.ThrowsAsync<HttpRequestException>(() => istemci.GetAsync(adres));
        }

        Assert.Single(_api.Istekler);

        // Gerçek (sahte olmayan) birincil handler yönlendirme izlemez.
        using var gercek = new SelcukIdentityFactory(ayarlar: Ayarlar());
        HttpMessageHandler? handler = gercek.Services.GetRequiredService<IHttpMessageHandlerFactory>()
            .CreateHandler(KurumsalApiIstemcisi.HttpIstemciAdi);
        while (handler is DelegatingHandler ara)
        {
            handler = ara.InnerHandler;
        }

        Assert.False(Assert.IsType<SocketsHttpHandler>(handler).AllowAutoRedirect);
    }

    // ---- Güvenlik kuralları ----

    [Fact]
    public async Task Basarisizlik_mesaji_hesap_var_yok_ayirt_etmez()
    {
        await GirisliAsync(_factory, Personel);
        var (yerelAd, _) = await _factory.KullaniciOlusturAsync(Roller.Ogrenci);

        var mesajlar = new List<string>();
        foreach (var girilen in new[] { Personel, "olmayan@selcuk.edu.tr", yerelAd, "olmayan.kullanici", "ekaraca" })
        {
            var html = await SayfaAsync(await GirisAsync(_factory, girilen, "YanlisSifre123"));
            Assert.Contains(LoginModel.GenelHataMesaji, html);
            // Başlıktan forma kadar (hata özeti dahil) bütün metin aynı olmalı.
            mesajlar.Add(Regex.Match(html, "(?s)<h1.*?<form").Value);
        }

        Assert.NotEmpty(mesajlar[0]);
        Assert.Single(mesajlar.Distinct());
    }

    [Fact]
    public async Task Hatali_denemeler_kilitler_ve_kilitli_hesapta_APIye_sorulmaz()
    {
        await GirisliAsync(_factory, Personel);
        for (var i = 0; i < 5; i++)
        {
            await GirisAsync(_factory, Personel, "YanlisSifre123");
        }

        var kullanici = (await BulAsync(_factory, "ekaraca"))!;
        Assert.True(kullanici.LockoutEnd > DateTimeOffset.UtcNow);
        var once = _api.Istekler.Count;

        var yanit = await GirisAsync(_factory, Personel, _api.Sifre);

        Assert.Contains(LoginModel.GenelHataMesaji, await SayfaAsync(yanit));
        Assert.Equal(once, _api.Istekler.Count);
        await _factory.DenetimKayitlariAsync(k => k.Any(x => x.OlayTuru == DenetimOlayi.HesapKilitlendi)
            && k.Any(x => x.Ayrinti == "neden=hesap-kilitli" && x.KullaniciId == kullanici.Id));
    }

    [Fact]
    public async Task Basarili_giris_hatali_deneme_sayacini_sifirlar()
    {
        await GirisliAsync(_factory, Personel);
        await GirisAsync(_factory, Personel, "YanlisSifre123");
        Assert.Equal(1, (await BulAsync(_factory, "ekaraca"))!.AccessFailedCount);

        await GirisliAsync(_factory, Personel);

        Assert.Equal(0, (await BulAsync(_factory, "ekaraca"))!.AccessFailedCount);
    }

    [Fact]
    public async Task Istek_siniri_API_cagrisindan_once_uygulanir()
    {
        var client = _factory.HttpsIstemcisi();
        for (var i = 0; i < HizSiniri.VarsayilanDakikadaIstek; i++)
        {
            await SelcukIdentityFactory.GirisYapAsync(client, "olmayan@selcuk.edu.tr", "YanlisSifre123");
        }

        Assert.Equal(HizSiniri.VarsayilanDakikadaIstek, _api.Istekler.Count);

        var yanit = await SelcukIdentityFactory.GirisYapAsync(client, Personel, _api.Sifre);

        Assert.Equal(HttpStatusCode.TooManyRequests, yanit.StatusCode);
        Assert.Equal(HizSiniri.VarsayilanDakikadaIstek, _api.Istekler.Count);
    }

    [Fact]
    public async Task Iki_adimli_dogrulama_kurumsal_giriste_de_istenir_ve_kurumsal_sifreyle_kapatilabilir()
    {
        var secret = await OidcYardimcisi.DemoObisKaydetAsync(_factory);
        await GirisliAsync(_factory, Personel);
        var (anahtar, _) = await _factory.IkiAdimAcAsync("ekaraca");
        var kodlar = Totp.Kodlar(anahtar, 0, 1, -1);

        var client = _factory.HttpsIstemcisi();
        var sifreAdimi = await SelcukIdentityFactory.GirisYapAsync(client, Personel, _api.Sifre);
        Assert.StartsWith("/Account/IkiAdim", sifreAdimi.Headers.Location!.OriginalString);
        Assert.Equal(HttpStatusCode.Redirect, (await client.GetAsync("/Account/Hesabim")).StatusCode);

        var ikinci = await SelcukIdentityFactory.IkinciAdimAsync(client, kodlar[0]);
        Assert.Equal(HttpStatusCode.Redirect, ikinci.StatusCode);
        var token = await OidcYardimcisi.TokenAlAsync(client, secret);
        var idToken = OidcYardimcisi.JwtGovdesi(token.GetProperty("id_token").GetString()!);
        Assert.Equal(["pwd", "mfa"], idToken.GetProperty("amr").EnumerateArray().Select(e => e.GetString()!));

        const string sayfa = "/Account/IkiAdimDogrulama";
        Task<HttpResponseMessage> OnayliAsync(string islem, string sifre, string kod) => SelcukIdentityFactory.FormGonderAsync(
            client, sayfa, new() { ["Onay.Sifre"] = sifre, ["Onay.Kod"] = kod }, $"{sayfa}?handler={islem}");
        Task<HttpResponseMessage> KapatAsync(string sifre, string kod) => OnayliAsync("Kapat", sifre, kod);

        // Kurtarma kodlarını yenileme de kurumsal şifreyi API'ye sorar.
        var oncekiSorgu = DogrulamaSayisi;
        Assert.Contains(IkiAdimDogrulamaModel.OnayHatasiMesaji,
            await SayfaAsync(await OnayliAsync("KodlariYenile", "YanlisSifre123", kodlar[2])));
        var yenile = await OnayliAsync("KodlariYenile", _api.Sifre, kodlar[2]);
        Assert.Equal(HttpStatusCode.OK, yenile.StatusCode);
        Assert.Equal(oncekiSorgu + 2, DogrulamaSayisi);
        await _factory.DenetimKayitlariAsync(k => k.Any(x => x.OlayTuru == DenetimOlayi.KurtarmaKodlariYenilendi
            && x.Sonuc == DenetimSonucu.Basarili));

        // Başarılı onay hatalı deneme sayacını sıfırlamaz; yukarıdaki yanlış şifre 1 deneme olarak durur.
        var sayac = (await BulAsync(_factory, "ekaraca"))!.AccessFailedCount;
        // Servis yokken kapatılmaz ve deneme sayılmaz.
        _api.Kural = (_, _) => throw new HttpRequestException("bağlantı yok");
        Assert.Contains(IkiAdimDogrulamaModel.KurumsalServisYokMesaji, await SayfaAsync(await KapatAsync(_api.Sifre, kodlar[1])));
        Assert.Equal(sayac, (await BulAsync(_factory, "ekaraca"))!.AccessFailedCount);

        _api.Kural = null;
        Assert.Equal(HttpStatusCode.Redirect, (await KapatAsync(_api.Sifre, kodlar[1])).StatusCode);
        Assert.False((await BulAsync(_factory, "ekaraca"))!.TwoFactorEnabled);
    }

    [Fact]
    public async Task Kurumsal_hesaba_yerel_sifre_atanamaz_ve_yerel_yoldan_girilemez()
    {
        var client = await GirisliAsync(_factory, Personel);
        var once = _api.Istekler.Count;

        // Yerel yol (kullanıcı adıyla) kurumsal şifreyi kabul etmez ve API'ye sormaz.
        var yerel = await GirisAsync(_factory, "ekaraca", _api.Sifre);
        Assert.Contains(LoginModel.GenelHataMesaji, await SayfaAsync(yerel));
        Assert.Equal(once, _api.Istekler.Count);

        // Şifremi unuttum: aynı yanıt, e-posta gitmez.
        var unuttum = await SelcukIdentityFactory.FormGonderAsync(_factory.HttpsIstemcisi(), "/Account/SifremiUnuttum",
            new() { ["Input.KullaniciAdiVeyaEposta"] = Personel });
        Assert.Contains(SifremiUnuttumModel.GonderildiMesaji, await SayfaAsync(unuttum));
        await _factory.DenetimKayitlariAsync(k => k.Any(x => x.OlayTuru == DenetimOlayi.SifreSifirlamaIstendi
            && x.Ayrinti == "eposta=gonderilmedi; neden=yerel-sifre-yok"));
        Assert.Empty(_factory.Eposta.Gonderilenler);

        // Elle üretilmiş geçerli bir sıfırlama token'ı bile kabul edilmez.
        string kimlik, kod;
        await using (var scope = _factory.Services.CreateAsyncScope())
        {
            var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            var kullanici = (await userManager.FindByNameAsync("ekaraca"))!;
            kimlik = kullanici.Id;
            kod = WebEncoders.Base64UrlEncode(
                Encoding.UTF8.GetBytes(await userManager.GeneratePasswordResetTokenAsync(kullanici)));
        }

        var yeni = $"Aa1{Guid.NewGuid():N}";
        var sifirla = await SelcukIdentityFactory.FormGonderAsync(_factory.HttpsIstemcisi(),
            $"/Account/SifreSifirla?kullanici={kimlik}&kod={kod}",
            new()
            {
                ["Input.Kullanici"] = kimlik,
                ["Input.Kod"] = kod,
                ["Input.YeniSifre"] = yeni,
                ["Input.YeniSifreTekrar"] = yeni,
            },
            "/Account/SifreSifirla");
        Assert.Contains(SifreSifirlaModel.GecersizBaglantiMesaji, await SayfaAsync(sifirla));

        // Şifre değiştir: form ve menü bağlantısı yok; elle gönderilen POST da şifre atamaz.
        var sayfa = WebUtility.HtmlDecode(await client.GetStringAsync("/Account/SifreDegistir"));
        Assert.Contains("Şifren burada saklanmaz", sayfa);
        Assert.DoesNotContain("Input.YeniSifre", sayfa);
        Assert.DoesNotContain("href=\"/Account/SifreDegistir\"", sayfa);
        var degistir = await client.PostAsync("/Account/SifreDegistir", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["Input.MevcutSifre"] = _api.Sifre,
            ["Input.YeniSifre"] = yeni,
            ["Input.YeniSifreTekrar"] = yeni,
            ["__RequestVerificationToken"] = SelcukIdentityFactory.AntiforgeryTokenAl(
                await client.GetStringAsync("/Account/IkiAdimDogrulama")),
        }));
        Assert.Equal(HttpStatusCode.OK, degistir.StatusCode);

        Assert.Null((await BulAsync(_factory, "ekaraca"))!.PasswordHash);
    }

    [Fact]
    public async Task Ayni_adli_yerel_hesap_devralinmaz()
    {
        await using (var scope = _factory.Services.CreateAsyncScope())
        {
            var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            var yerel = new ApplicationUser { UserName = "ekaraca", Email = "ekaraca@test.local", AdSoyad = "Yerel Hesap" };
            Assert.True((await userManager.CreateAsync(yerel, $"Aa1{Guid.NewGuid():N}")).Succeeded);
        }

        var yanit = await GirisAsync(_factory, Personel, _api.Sifre);

        Assert.Contains(LoginModel.GenelHataMesaji, await SayfaAsync(yanit));
        var kullanici = (await BulAsync(_factory, "ekaraca"))!;
        Assert.Equal(("Yerel Hesap", "ekaraca@test.local"), (kullanici.AdSoyad, kullanici.Email));
        Assert.NotNull(kullanici.PasswordHash);
        Assert.Empty(await RollerAsync(_factory, "ekaraca"));
    }

    [Fact]
    public async Task Sifre_loglarda_denetim_kaydinda_ve_veritabaninda_bulunmaz()
    {
        var factory = OgrenciAcik();
        await GirisliAsync(factory, Personel);
        await GirisliAsync(factory, Ogrenci);
        const string yanlis = "BilerekYanlisSifre987";
        await GirisAsync(factory, Personel, yanlis);
        _api.Kural = (_, _) => Task.FromResult<HttpResponseMessage?>(SahteKurumsalApi.Json("bozuk{"));
        await GirisAsync(factory, Personel, _api.Sifre);
        await factory.DenetimKayitlariAsync(k => k.Any(x => x.OlayTuru == DenetimOlayi.KurumsalServisHatasi));

        var metinler = _loglar.Satirlar.ToList();
        Assert.Contains(metinler, m => m.Contains("Kurumsal hesap doğrulama servisi hatası"));
        Assert.Contains(metinler, m => m.Contains("Fakülte API sözleşmesi uyuşmuyor"));
        foreach (var tablo in new[] { "AspNetUsers", "AspNetUserLogins", "AspNetUserTokens", "AspNetUserClaims", "DenetimKayitlari" })
        {
            metinler.AddRange((await factory.TabloAsync(tablo)).SelectMany(s => s).OfType<string>());
        }

        foreach (var sifre in new[] { _api.Sifre, yanlis })
        {
            Assert.DoesNotContain(metinler, m => m.Contains(sifre, StringComparison.Ordinal));
        }

        // Kurumsal istemcinin istek günlüğü kapalı.
        Assert.DoesNotContain(metinler, m => m.StartsWith("System.Net.Http.HttpClient.KurumsalHesap", StringComparison.Ordinal));
        // Şifre yalnızca doğrulama isteğinin gövdesinde; adreste ve başlıklarda yok.
        Assert.All(_api.Istekler, i =>
        {
            Assert.DoesNotContain(_api.Sifre, i.Adres.OriginalString + i.Basliklar);
            Assert.Equal(i.Yontem == "POST", i.Govde.Length > 0);
        });
    }

    [Fact]
    public async Task Kurumsal_kullanicinin_tokeninda_dogru_rol_ve_preferred_username_var()
    {
        var secret = await OidcYardimcisi.DemoObisKaydetAsync(_factory);
        var client = await GirisliAsync(_factory, Personel);

        var token = await OidcYardimcisi.TokenAlAsync(client, secret);

        var beklenen = Sirali(Roller.Akademisyen, Roller.Danisman, Roller.BolumBaskani, Roller.BolumKuruluUyesi);
        static string[] RolOku(JsonElement govde) =>
            [.. govde.GetProperty("role").EnumerateArray().Select(e => e.GetString()!).Order(StringComparer.Ordinal)];
        var idToken = OidcYardimcisi.JwtGovdesi(token.GetProperty("id_token").GetString()!);
        Assert.Equal(beklenen, RolOku(idToken));
        Assert.Equal(beklenen, RolOku(OidcYardimcisi.JwtGovdesi(token.GetProperty("access_token").GetString()!)));
        Assert.Equal("ekaraca", idToken.GetProperty("preferred_username").GetString());
        Assert.Equal("Bilgisayar Mühendisliği", idToken.GetProperty("bolum").GetString());
        Assert.Equal(["pwd"], idToken.GetProperty("amr").EnumerateArray().Select(e => e.GetString()!));
    }

    // ---- Yapılandırma ----

    private sealed class Ortam(string ad) : IHostEnvironment
    {
        public string EnvironmentName { get; set; } = ad;
        public string ApplicationName { get; set; } = "test";
        public string ContentRootPath { get; set; } = AppContext.BaseDirectory;
        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }

    [Theory]
    [InlineData("KurumsalHesap:ApiAdresi", "http://kurumsal.test.local/testapi", "Development", "https")]
    [InlineData("KurumsalHesap:ApiAdresi", "", "Development", "https")]
    [InlineData("KurumsalHesap:ZamanAsimi", "00:00:00", "Development", "ZamanAsimi")]
    [InlineData("KurumsalHesap:ZamanAsimi", "-00:00:05", "Development", "ZamanAsimi")]
    [InlineData("KurumsalHesap:ZamanAsimi", "beş saniye", "Development", "ZamanAsimi")]
    [InlineData("KurumsalHesap:Mod", "Acik", "Development", "Mod")]
    [InlineData("KurumsalHesap:Mod", "TestApi", "Production", "yalnızca Development")]
    [InlineData("KurumsalHesap:PersonelAlanAdi", "ogr.selcuk.edu.tr", "Development", "farklı")]
    [InlineData("KurumsalHesap:EkRoller:1:0", "akademisyen", "Development", "EkRoller")]
    [InlineData("KurumsalHesap:EkRoller:abayram@selcuk.edu.tr:0", "yok_boyle_rol", "Development", "EkRoller")]
    [InlineData("KurumsalHesap:EkRoller:7121:0", "bolum_baskani", "Development", "sicil kullanılamaz")]
    [InlineData("KurumsalHesap:EkRoller:biri@ogr.selcuk.edu.tr:0", "bolum_baskani", "Development", "personel e-postası")]
    [InlineData("KurumsalHesap:OgrenciGirisi", "evet", "Development", "OgrenciGirisi")]
    [InlineData("KurumsalHesap:OgrenciNoKurali", "Tahmin", "Development", "OgrenciNoKurali")]
    [InlineData("KurumsalHesap:OgrenciNoKurali", "epostayerelkismi", "Development", "OgrenciNoKurali")]
    public void Gecersiz_ayar_Turkce_hatayla_reddedilir(string anahtar, string deger, string ortam, string beklenen)
    {
        var ayarlar = Ayarlar();
        ayarlar[anahtar] = deger;
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(ayarlar).Build();

        var hata = Assert.Throws<InvalidOperationException>(() => KurumsalHesapAyarlari.Oku(configuration, new Ortam(ortam)));

        Assert.StartsWith("'KurumsalHesap' ayarı geçersiz:", hata.Message);
        Assert.Contains(beklenen, hata.Message);
    }

    [Fact]
    public void Gecersiz_ayarla_uygulama_baslamaz()
    {
        var factory = Fabrika(("KurumsalHesap:ApiAdresi", "http://kurumsal.test.local/testapi"));

        var hata = Record.Exception(() => factory.CreateClient());

        Assert.Contains("'KurumsalHesap' ayarı geçersiz", hata?.ToString());
    }

    [Fact]
    public void Varsayilan_kapali_yalnizca_Development_ayarinda_TestApi_ve_tek_esleme()
    {
        var kok = new DirectoryInfo(AppContext.BaseDirectory);
        while (!File.Exists(Path.Combine(kok.FullName, "SelcukSSO.sln")))
        {
            kok = kok.Parent!;
        }

        var proje = Path.Combine(kok.FullName, "src", "Selcuk.Identity");
        var genel = new ConfigurationBuilder().AddJsonFile(Path.Combine(proje, "appsettings.json")).Build();
        var gelistirme = new ConfigurationBuilder().AddJsonFile(Path.Combine(proje, "appsettings.json"))
            .AddJsonFile(Path.Combine(proje, "appsettings.Development.json")).Build();

        Assert.False(KurumsalHesapAyarlari.Oku(genel, new Ortam("Production")).Etkin);
        Assert.False(KurumsalHesapAyarlari.Oku(genel, new Ortam("Production")).OgrenciGirisi);
        var ayarlar = KurumsalHesapAyarlari.Oku(gelistirme, new Ortam("Development"));
        Assert.True(ayarlar.Etkin);
        Assert.False(ayarlar.OgrenciGirisi);
        Assert.Equal("https://tf.selcuk.edu.tr/testapi/", ayarlar.ApiAdresi!.AbsoluteUri);
        Assert.Equal(TimeSpan.FromSeconds(5), ayarlar.ZamanAsimi);
        var (eposta, roller) = Assert.Single(ayarlar.EkRoller);
        Assert.Equal("ekaraca@selcuk.edu.tr", eposta);
        Assert.Equal([Roller.BolumBaskani, Roller.BolumKuruluUyesi, Roller.MezuniyetKomisyonu], roller);
        // Testing ortamında ayar verilmezse kapalı.
        using var testOrtami = new SelcukIdentityFactory();
        Assert.False(testOrtami.Services.GetRequiredService<KurumsalHesapAyarlari>().Etkin);
    }

    private sealed class LogYakalayici : ILoggerProvider
    {
        public ConcurrentQueue<string> Satirlar { get; } = new();

        public ILogger CreateLogger(string categoryName) => new Kaydedici(this, categoryName);

        public void Dispose()
        {
        }

        private sealed class Kaydedici(LogYakalayici sahip, string kategori) : ILogger
        {
            public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

            public bool IsEnabled(LogLevel logLevel) => true;

            public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception,
                Func<TState, Exception?, string> formatter) =>
                sahip.Satirlar.Enqueue($"{kategori}: {formatter(state, exception)} {exception}");
        }
    }
}
