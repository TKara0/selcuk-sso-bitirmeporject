using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Selcuk.Identity.Data;
using Selcuk.Identity.Hesap;
using Selcuk.Identity.TekSifre;

namespace Selcuk.Identity.Tests;

/// <summary>
/// R25: uyum modunda, Development'ta ve DemoParola tanımlıysa açılışta var olan TekSifre demo hesaplarının parolası
/// DemoParola'ya eşitlenir. Yalnızca TekSifre demo hesapları etkilenir (bizim test/gösterim hesaplarımız, ölçüm
/// kullanıcıları, kurumsal hesaplar ve diğer kullanıcılar değil); kilit açılmaz; günlüğe yalnızca sayı yazılır.
/// </summary>
public sealed partial class TekSifreUyumTests
{
    private const string EsitlemeAyrintisi = "neden=teksifre-demo-parola-esitleme";

    private IConfiguration UyumAyari(string? dosya, bool etkin = true, bool demoParola = true)
    {
        var ayarlar = new Dictionary<string, string?> { ["TekSifreUyum:Etkin"] = etkin ? "true" : "false" };
        if (dosya is not null)
        {
            ayarlar["TekSifreUyum:IstemciDosyalari:0"] = dosya;
        }

        if (demoParola)
        {
            ayarlar[TekSifreAyarlari.DemoParolaAyari] = _demoParola;
        }

        return new ConfigurationBuilder().AddInMemoryCollection(ayarlar).Build();
    }

    /// <summary>Başlangıcı verilen ortam adı ve ayarla bir kez çalıştırır; günlük satırlarını döndürür.</summary>
    private static async Task<List<string>> BaslangiciCalistirAsync(SelcukIdentityFactory fabrika, IConfiguration ayar, string ortam)
    {
        var satirlar = new List<string>();
        var sahteOrtam = new SahteOrtam(ortam);
        var yapilandirma = TekSifreYapilandirmasi.Oku(ayar, sahteOrtam, []);
        await new TekSifreBaslangici(yapilandirma, fabrika.Services, ayar, new ListeKaydedici<TekSifreBaslangici>(satirlar), sahteOrtam)
            .StartAsync(CancellationToken.None);
        return satirlar;
    }

    private static async Task<ApplicationUser> ParolaVerAsync(UserManager<ApplicationUser> userManager, string kullaniciAdi, string parola,
        string? adSoyad = null)
    {
        var kullanici = await userManager.FindByNameAsync(kullaniciAdi);
        if (kullanici is null)
        {
            kullanici = new ApplicationUser
            {
                UserName = kullaniciAdi, Email = $"{kullaniciAdi}@test.local", EmailConfirmed = true, AdSoyad = adSoyad ?? string.Empty,
            };
            Assert.True((await userManager.CreateAsync(kullanici, parola)).Succeeded);
            return kullanici;
        }

        await userManager.RemovePasswordAsync(kullanici);
        Assert.True((await userManager.AddPasswordAsync(kullanici, parola)).Succeeded);
        return kullanici;
    }

    [Fact]
    public async Task Developmentta_eski_parolali_TekSifre_demo_hesaplari_DemoParolaya_esitlenir_gunlukte_yalnizca_sayi()
    {
        var dosya = VarsayilanDosya();
        var fabrika = Fabrika([dosya]);
        var eskiParola = $"Cc3{Guid.NewGuid():N}";
        await using (var scope = fabrika.Services.CreateAsyncScope())
        {
            var um = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            await ParolaVerAsync(um, "akademik1", eskiParola);
            await ParolaVerAsync(um, "ornek.yonetici", eskiParola);
        }

        var satirlar = await BaslangiciCalistirAsync(fabrika, UyumAyari(dosya), "Development");

        await using (var scope = fabrika.Services.CreateAsyncScope())
        {
            var um = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            foreach (var ad in new[] { "akademik1", "ornek.yonetici", "baskan1" })
            {
                var k = (await um.FindByNameAsync(ad))!;
                Assert.True(await um.CheckPasswordAsync(k, _demoParola), ad);
                Assert.False(await um.CheckPasswordAsync(k, eskiParola), ad);
            }
        }

        var esitleme = Assert.Single(satirlar, s => s.Contains("eşitlendi", StringComparison.Ordinal));
        Assert.Equal("TekSifre demo hesapları: 2 hesabın parolası eşitlendi.", esitleme);
        Assert.All(satirlar, s =>
        {
            Assert.DoesNotContain(_demoParola, s);
            Assert.DoesNotContain(eskiParola, s);
            Assert.DoesNotContain("AQAAAA", s); // Identity parola özeti öneki
        });

        // R13'teki gibi: sıfırlama denetim kaydı (şifresiz), iki hesap için.
        var kayitlar = await fabrika.DenetimKayitlariAsync(k =>
            k.Count(x => x.OlayTuru == DenetimOlayi.SifreSifirlandi && x.Ayrinti == EsitlemeAyrintisi) == 2);
        Assert.Equal(2, kayitlar.Count(x => x.OlayTuru == DenetimOlayi.SifreSifirlandi && x.Ayrinti == EsitlemeAyrintisi));
    }

    [Fact]
    public async Task Esitleme_bizim_hesaplarimiza_olcum_ve_kurumsal_hesaplara_ve_diger_kullanicilara_dokunmaz()
    {
        var fabrika = Fabrika([VarsayilanDosya()]);
        var baskaParola = $"Dd4{Guid.NewGuid():N}";
        const string AdSoyad = "Örnek Kişi";
        string[] dokunulmayacak = ["baskan.test", "203011001", OlcumKullanicilari.KullaniciAdi(1)];
        await using var scope = fabrika.Services.CreateAsyncScope();
        var um = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        foreach (var ad in dokunulmayacak)
        {
            await ParolaVerAsync(um, ad, baskaParola, AdSoyad);
        }

        // Demo tanımıyla aynı kullanıcı adı ama başka ad soyad: TekSifre'nin oluşturmadığı, elle açılmış hesap.
        await ParolaVerAsync(um, "diger.kullanici", baskaParola, "Başka Kişi");

        // Şifreli ama dış girişi (kurumsal hesap) olan kullanıcı ve yerel şifresi hiç olmayan kurumsal kullanıcı.
        var disGirisli = await ParolaVerAsync(um, "kurumsal.sifreli", baskaParola, AdSoyad);
        Assert.True((await um.AddLoginAsync(disGirisli, new UserLoginInfo("KurumsalHesap", "kurumsal.sifreli@test.local", "Kurumsal"))).Succeeded);
        var sifresiz = new ApplicationUser { UserName = "kurumsal.sifresiz", Email = "kurumsal.sifresiz@test.local", AdSoyad = AdSoyad };
        Assert.True((await um.CreateAsync(sifresiz)).Succeeded);
        Assert.True((await um.AddLoginAsync(sifresiz, new UserLoginInfo("KurumsalHesap", "kurumsal.sifresiz@test.local", "Kurumsal"))).Succeeded);

        // Bir dosya bu adları demoKullanicilar olarak verse bile (tanımlar doğrudan verilir) hiçbiri değişmez.
        static TekSifreBaslangici.DemoHesap Tanim(string ad) => new(ad, AdSoyad, null, [], [], null, null, null, null);
        var baslatici = new TekSifreBaslangici(TekSifreYapilandirmasi.Kapali, fabrika.Services, UyumAyari(null),
            new ListeKaydedici<TekSifreBaslangici>([]), new SahteOrtam("Development"));
        var sayi = await baslatici.DemoParolalariniEsitleAsync(scope.ServiceProvider,
            [.. dokunulmayacak.Append("diger.kullanici").Append("kurumsal.sifreli").Append("kurumsal.sifresiz").Select(Tanim)], _demoParola);

        Assert.Equal(0, sayi);
        foreach (var ad in dokunulmayacak.Append("diger.kullanici").Append("kurumsal.sifreli"))
        {
            var k = (await um.FindByNameAsync(ad))!;
            Assert.True(await um.CheckPasswordAsync(k, baskaParola), ad);
        }

        Assert.Null((await um.FindByNameAsync("kurumsal.sifresiz"))!.PasswordHash);
    }

    [Fact]
    public async Task Esitleme_kilitli_hesabin_kilidini_ve_hatali_deneme_sayacini_degistirmez()
    {
        var dosya = VarsayilanDosya();
        var fabrika = Fabrika([dosya]);
        var kilitBitisi = DateTimeOffset.UtcNow.AddMinutes(10);
        await using (var scope = fabrika.Services.CreateAsyncScope())
        {
            var um = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            var k = await ParolaVerAsync(um, "idari1", $"Ee5{Guid.NewGuid():N}");
            await um.SetLockoutEndDateAsync(k, kilitBitisi);
            await um.AccessFailedAsync(k);
        }

        await BaslangiciCalistirAsync(fabrika, UyumAyari(dosya), "Development");

        await using (var scope = fabrika.Services.CreateAsyncScope())
        {
            var um = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            var k = (await um.FindByNameAsync("idari1"))!;
            Assert.True(await um.CheckPasswordAsync(k, _demoParola));
            Assert.True(await um.IsLockedOutAsync(k));
            Assert.Equal(kilitBitisi.ToUnixTimeSeconds(), (await um.GetLockoutEndDateAsync(k))!.Value.ToUnixTimeSeconds());
            Assert.Equal(1, await um.GetAccessFailedCountAsync(k));
        }
    }

    [Theory]
    [InlineData("Development", false, true)]  // mod kapalı
    [InlineData("Development", true, false)]  // DemoParola yok
    [InlineData("Testing", true, true)]       // Development değil
    [InlineData("Production", true, true)]    // Development değil (uyum modu zaten açılmaz)
    public async Task Mod_kapaliysa_DemoParola_yoksa_veya_Development_degilse_hicbir_sey_yapmaz(string ortam, bool etkin, bool demoParola)
    {
        var dosya = VarsayilanDosya();
        var fabrika = Fabrika([dosya]);
        var eskiParola = $"Ff6{Guid.NewGuid():N}";
        await using (var scope = fabrika.Services.CreateAsyncScope())
        {
            await ParolaVerAsync(scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>(), "231101001", eskiParola);
        }

        var ayar = UyumAyari(dosya, etkin, demoParola);
        var satirlar = new List<string>();
        var sahteOrtam = new SahteOrtam(ortam);
        // Production'da uyum modu açılmaz (Oku hata verir); orada kapalı yapılandırmayla, Development dışı ortam denenir.
        var yapilandirma = ortam == "Production" ? TekSifreYapilandirmasi.Kapali : TekSifreYapilandirmasi.Oku(ayar, sahteOrtam, []);
        await new TekSifreBaslangici(yapilandirma, fabrika.Services, ayar, new ListeKaydedici<TekSifreBaslangici>(satirlar), sahteOrtam)
            .StartAsync(CancellationToken.None);

        await using (var scope = fabrika.Services.CreateAsyncScope())
        {
            var um = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            Assert.True(await um.CheckPasswordAsync((await um.FindByNameAsync("231101001"))!, eskiParola));
        }

        Assert.DoesNotContain(satirlar, s => s.Contains("eşitlendi", StringComparison.Ordinal));
    }
}
