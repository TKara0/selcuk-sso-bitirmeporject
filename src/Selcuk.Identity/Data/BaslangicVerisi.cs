using Microsoft.AspNetCore.Identity;
using OpenIddict.Abstractions;
using Selcuk.Identity.Hesap;

namespace Selcuk.Identity.Data;

/// <summary>
/// Uygulama açılışında rol kataloğundaki (Selcuk.Roller) bütün rolleri oluşturur. Yalnızca Development ortamında,
/// şifreleri user-secrets'tan okunan test kullanıcılarını (rolleri <see cref="RolDogrulayici"/>'dan geçer; var olan
/// kullanıcıya yalnızca eksik rolleri eklenir; <see cref="GosterimHesaplari"/>'nın şifresi user-secrets değerine
/// eşitlenir), ölçüm kullanıcılarını (<see cref="OlcumKullanicilari"/>), demo
/// istemcileri (demo-obis, demo-yemekhane), on bir bölüm otomasyonunu (intibak-, staj-, etik-kurul-, mezuniyet-,
/// bolum-kurul-, danismanlik-, iskur-, mudek-, lisans-projeleri-, sinav-analizi- ve cap-yandal-otomasyonu) ve Tek Kapı'yı (public istemci,
/// izinli kullanıcılar Istemciler:TekKapi:IzinliKullaniciAdlari ayarından) ekler veya günceller.
/// TekSifre uyum modunda bir istemci dosyası bizim otomasyonlarımızdan biriyle aynı client_id'yi taşıyorsa o otomasyon bu
/// açılışta kaydedilmez (dosyadaki istemci onu devralır: <see cref="TekSifre.TekSifreBaslangici"/>); mod kapalıyken veya
/// dosya çıkarılınca bir sonraki açılışta tanım koddaki hâline birebir eşitlenir.
/// </summary>
/// <param name="tekSifre">Verilmezse uygulamanın kayıtlı uyum yapılandırması (yoksa kapalı) kullanılır.</param>
public sealed class BaslangicVerisi(
    IServiceProvider services,
    IHostEnvironment environment,
    IConfiguration configuration,
    ILogger<BaslangicVerisi> logger,
    TekSifre.TekSifreYapilandirmasi? tekSifre = null) : IHostedService
{
    private readonly IReadOnlySet<string> _devralinan =
        (tekSifre ?? services.GetService<TekSifre.TekSifreYapilandirmasi>() ?? TekSifre.TekSifreYapilandirmasi.Kapali).IstemciKimlikleri;

    /// <summary>Development test kullanıcısı; şifresi TestKullanicilari:{AyarAnahtari}:Sifre (user-secrets).</summary>
    public sealed record TestKullanicisi(
        string AyarAnahtari, string KullaniciAdi, string AdSoyad, string? Fakulte, string? Bolum,
        params string[] Roller)
    {
        public string Email => $"{KullaniciAdi}@test.local";
    }

    private const string Teknoloji = "Teknoloji Fakültesi";
    private const string Bilgisayar = "Bilgisayar Mühendisliği";

    /// <summary>Uydurma test kullanıcıları (yalnızca Development). Roller açılışta <see cref="RolDogrulayici"/>'dan geçer.</summary>
    public static readonly IReadOnlyList<TestKullanicisi> TestKullanicilari =
    [
        new("Ogrenci", "203011001", "Test Öğrenci", Teknoloji, Bilgisayar, Roller.Ogrenci),
        new("Ogrenci2", "203011002", "Test Öğrenci İki", Teknoloji, Bilgisayar, Roller.Ogrenci),
        new("Ogrenci3", "203011003", "Test Öğrenci Üç", Teknoloji, Bilgisayar, Roller.Ogrenci),
        new("Akademisyen", "hoca.test", "Test Akademisyen", Teknoloji, Bilgisayar, Roller.Akademisyen, Roller.Danisman),
        new("Personel", "personel.test", "Test Personel", Teknoloji, null, Roller.Personel),
        new("BolumBaskani", "baskan.test", "Test Bölüm Başkanı", Teknoloji, Bilgisayar,
            Roller.Akademisyen, Roller.BolumBaskani, Roller.BolumKuruluUyesi),
        new("BolumSekreteri", "sekreter.test", "Test Bölüm Sekreteri", Teknoloji, Bilgisayar,
            Roller.Personel, Roller.BolumSekreteri),
        new("FakulteSekreteri", "fakultesekreter.test", "Test Fakülte Sekreteri", Teknoloji, null,
            Roller.Personel, Roller.FakulteSekreteri),
        new("Komisyon", "komisyon.test", "Test Komisyon Üyesi", Teknoloji, Bilgisayar,
            Roller.Akademisyen, Roller.IntibakKomisyonu, Roller.StajKomisyonu, Roller.MezuniyetKomisyonu,
            Roller.BolumKuruluUyesi),
        new("Mudek", "mudek.test", "Test MÜDEK Üyesi", Teknoloji, Bilgisayar,
            Roller.Akademisyen, Roller.MudekKomisyonu, Roller.BolumKuruluUyesi),
        new("Etik", "etik.test", "Test Etik Kurul Üyesi", Teknoloji, Bilgisayar, Roller.Akademisyen, Roller.EtikKurulUyesi),
        new("Koordinator", "koordinator.test", "Test ÇAP-Yandal Koordinatörü", Teknoloji, Bilgisayar,
            Roller.Akademisyen, Roller.CapYandalKoordinatoru, Roller.Danisman),
        new("Iskur", "iskur.test", "Test İŞKUR Sorumlusu", Teknoloji, Bilgisayar, Roller.Personel, Roller.IskurSorumlusu),
    ];

    /// <summary>
    /// Gösterim hesapları (her kullanıcı kategorisinden bir tane; <see cref="TestKullanicilari"/> alt kümesi, start.py
    /// GOSTERIM_HESAPLARI ile aynı). Yalnızca bunların veritabanındaki şifresi Development açılışında user-secrets'taki
    /// değere eşitlenir; diğer test kullanıcılarının şifresine dokunulmaz.
    /// </summary>
    public static readonly IReadOnlySet<string> GosterimHesaplari = new HashSet<string>(StringComparer.Ordinal)
    {
        "203011002", "baskan.test", "hoca.test", "sekreter.test", "fakultesekreter.test", "komisyon.test",
    };

    /// <summary>Seed tanımlarının rolleri kurallara uymuyorsa açılış bu hatayla durur.</summary>
    public static void TanimlariDogrula(IEnumerable<TestKullanicisi> tanimlar)
    {
        foreach (var tanim in tanimlar)
        {
            RolDogrulayici.Dogrula(tanim.KullaniciAdi, tanim.Roller, tanim.Fakulte, tanim.Bolum);
        }
    }

    public async Task StartAsync(CancellationToken cancellationToken)
    {
        TanimlariDogrula(TestKullanicilari);

        await using var scope = services.CreateAsyncScope();

        var roleManager = scope.ServiceProvider.GetRequiredService<RoleManager<IdentityRole>>();
        foreach (var rol in Roller.Tumu)
        {
            if (await roleManager.RoleExistsAsync(rol))
            {
                continue;
            }

            var sonuc = await roleManager.CreateAsync(new IdentityRole(rol));
            if (!sonuc.Succeeded)
            {
                throw new InvalidOperationException(
                    $"'{rol}' rolü oluşturulamadı: {string.Join("; ", sonuc.Errors.Select(e => e.Description))}");
            }
        }

        // Demo API kapsamı (notlar.oku -> aud demo-api) her ortamda tanımlı olmalı: authorize kaynakları buradan okur.
        // Bölüm otomasyonlarının API kapsamları (<ad>.oku, <ad>.yaz -> aud <ad>-api) da aynı şekilde.
        var scopeManager = scope.ServiceProvider.GetRequiredService<IOpenIddictScopeManager>();
        foreach (var kapsam in (IEnumerable<OpenIddictScopeDescriptor>)[Istemciler.NotlarOku(), Istemciler.BolumAyarlari(), .. Istemciler.StajKapsamlari(), .. Istemciler.OtomasyonKapsamlari()])
        {
            if (await scopeManager.FindByNameAsync(kapsam.Name!) is { } mevcutKapsam)
            {
                await scopeManager.UpdateAsync(mevcutKapsam, kapsam);
            }
            else
            {
                await scopeManager.CreateAsync(kapsam);
            }
        }

        if (environment.IsDevelopment())
        {
            var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            // Var olan kullanıcıya eksik rol eklenirse oturumları kapatma ve denetim tek serviste (RolDegisikligiIslemi).
            var rolDegisikligi = scope.ServiceProvider.GetRequiredService<RolDegisikligiIslemi>();
            var sifreDegisikligi = scope.ServiceProvider.GetRequiredService<SifreDegisikligi>();
            foreach (var kullanici in TestKullanicilari)
            {
                var sifre = configuration[$"TestKullanicilari:{kullanici.AyarAnahtari}:Sifre"];
                await TestKullanicisiOlusturAsync(userManager, kullanici, sifre, logger, rolDegisikligi);
                if (GosterimHesaplari.Contains(kullanici.KullaniciAdi))
                {
                    await SifreyiEsitleAsync(userManager, sifreDegisikligi, kullanici.KullaniciAdi, sifre);
                }
            }

            await OlcumKullanicilariniOlusturAsync(userManager);

            var applicationManager = scope.ServiceProvider.GetRequiredService<IOpenIddictApplicationManager>();
            await IstemciKaydetAsync(applicationManager, "Istemciler:DemoObis:ClientSecret", Istemciler.DemoObis);
            await IstemciKaydetAsync(applicationManager, "Istemciler:DemoYemekhane:ClientSecret", Istemciler.DemoYemekhane);
            await IstemciKaydetAsync(applicationManager, "Istemciler:StajOtomasyonu:ClientSecret", Istemciler.StajOtomasyonu);
            await IstemciKaydetAsync(applicationManager, "Istemciler:IntibakOtomasyonu:ClientSecret", Istemciler.IntibakOtomasyonu);
            await IstemciKaydetAsync(applicationManager, "Istemciler:MezuniyetOtomasyonu:ClientSecret", Istemciler.MezuniyetOtomasyonu);
            await IstemciKaydetAsync(applicationManager, "Istemciler:CapYandalOtomasyonu:ClientSecret", Istemciler.CapYandalOtomasyonu);
            await IstemciKaydetAsync(applicationManager, "Istemciler:EtikKurulOtomasyonu:ClientSecret", Istemciler.EtikKurulOtomasyonu);
            await IstemciKaydetAsync(applicationManager, "Istemciler:BolumKurulOtomasyonu:ClientSecret", Istemciler.BolumKurulOtomasyonu);
            await IstemciKaydetAsync(applicationManager, "Istemciler:LisansProjeleriOtomasyonu:ClientSecret", Istemciler.LisansProjeleriOtomasyonu);
            await IstemciKaydetAsync(applicationManager, "Istemciler:DanismanlikOtomasyonu:ClientSecret", Istemciler.DanismanlikOtomasyonu);
            await IstemciKaydetAsync(applicationManager, "Istemciler:IskurOtomasyonu:ClientSecret", Istemciler.IskurOtomasyonu);
            await IstemciKaydetAsync(applicationManager, "Istemciler:MudekOtomasyonu:ClientSecret", Istemciler.MudekOtomasyonu);
            await IstemciKaydetAsync(applicationManager, "Istemciler:SinavAnaliziOtomasyonu:ClientSecret", Istemciler.SinavAnaliziOtomasyonu);

            // Public istemci: secret yok. Liste yoksa veya boşsa varsayılan izinli kullanıcı (herkese açılmaz).
            var izinliler = configuration.GetSection(Istemciler.TekKapiAyarlari + ":IzinliKullaniciAdlari").Get<string[]>() ?? [];
            await KaydetVeyaGuncelleAsync(applicationManager, Istemciler.TekKapi(izinliler));
        }
    }

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    private async Task IstemciKaydetAsync(
        IOpenIddictApplicationManager applicationManager,
        string secretAnahtari,
        Func<string, OpenIddictApplicationDescriptor> tanim)
    {
        var secret = configuration[secretAnahtari];
        if (string.IsNullOrEmpty(secret))
        {
            logger.LogWarning("İstemci kaydedilmedi: '{Anahtar}' user-secrets'ta tanımlı değil.", secretAnahtari);
            return;
        }

        await KaydetVeyaGuncelleAsync(applicationManager, tanim(secret));
    }

    private async Task KaydetVeyaGuncelleAsync(
        IOpenIddictApplicationManager applicationManager, OpenIddictApplicationDescriptor descriptor)
    {
        if (_devralinan.Contains(descriptor.ClientId!) && TekSifre.TekSifreBaslangici.DevralinabilirMi(descriptor.ClientId!))
        {
            // Uyum modunda aynı client_id'li TekSifre istemci dosyası var: kayıt TekSifreBaslangici'nda dosyadan yapılır.
            return;
        }

        // http yalnızca 127.0.0.1 loopback adreslerinde kabul edilir; aksi hâlde açılış durur.
        Istemciler.AdresleriDogrula(descriptor);
        var mevcut = await applicationManager.FindByClientIdAsync(descriptor.ClientId!);
        if (mevcut is null)
        {
            await applicationManager.CreateAsync(descriptor);
            logger.LogInformation("İstemci kaydedildi: {ClientId}", descriptor.ClientId);
        }
        else
        {
            // Tanım (izinler, adresler, özel ayarlar, secret) her açılışta user-secrets, ayarlar ve koddaki hâliyle
            // eşitlenir.
            await applicationManager.UpdateAsync(mevcut, descriptor);
            logger.LogInformation("İstemci güncellendi: {ClientId}", descriptor.ClientId);
        }
    }

    /// <summary>
    /// olcum.kullanici.01 … 50 (ogrenci, 2FA kapalı); hepsinin şifresi OlcumKullanicilari:Sifre (user-secrets). Şifre
    /// tanımlı değilse atlanır. Var olan hesaba dokunulmaz.
    /// </summary>
    private async Task OlcumKullanicilariniOlusturAsync(UserManager<ApplicationUser> userManager)
    {
        var sifre = configuration[OlcumKullanicilari.SifreAyari];
        if (string.IsNullOrEmpty(sifre))
        {
            logger.LogInformation("Ölçüm kullanıcıları atlandı: '{Anahtar}' user-secrets'ta tanımlı değil.",
                OlcumKullanicilari.SifreAyari);
            return;
        }

        var olusturulan = 0;
        for (var no = 1; no <= OlcumKullanicilari.Sayi; no++)
        {
            var kullaniciAdi = OlcumKullanicilari.KullaniciAdi(no);
            if (await userManager.FindByNameAsync(kullaniciAdi) is not null)
            {
                continue;
            }

            var kullanici = new ApplicationUser
            {
                UserName = kullaniciAdi,
                Email = $"{kullaniciAdi}@test.local",
                EmailConfirmed = true,
                AdSoyad = $"Ölçüm Kullanıcısı {no:00}",
                Fakulte = "Teknoloji Fakültesi",
                Bolum = "Bilgisayar Mühendisliği",
            };
            var sonuc = await userManager.CreateAsync(kullanici, sifre);
            if (sonuc.Succeeded)
            {
                sonuc = await userManager.AddToRoleAsync(kullanici, Roller.Ogrenci);
            }

            if (!sonuc.Succeeded)
            {
                logger.LogError("Ölçüm kullanıcısı {KullaniciAdi} oluşturulamadı: {Hatalar}",
                    kullaniciAdi, string.Join("; ", sonuc.Errors.Select(e => e.Description)));
                return;
            }

            olusturulan++;
        }

        if (olusturulan > 0)
        {
            logger.LogInformation("{Adet} ölçüm kullanıcısı oluşturuldu.", olusturulan);
        }
    }

    /// <summary>
    /// Yalnızca Development açılışında ve yalnızca <see cref="GosterimHesaplari"/> için çağrılır. Veritabanındaki şifre
    /// user-secrets'taki değerle uyuşmuyorsa Identity'nin şifre sıfırlama akışıyla (politika denetlenir, özet Identity'ye
    /// aittir) o değere sıfırlar ve şifre sıfırlamadaki ortak işleri yapar (<see cref="SifreDegisikligi.SifirlandiAsync"/>:
    /// kilit ve sayaç sıfırlanır, bütün oturumlar ve token'lar kapanır, denetim kaydı, bilgilendirme e-postası). 2FA
    /// ayarlarına dokunmaz. Değer yoksa, kullanıcı yoksa veya şifre aynıysa hiçbir şey yapmaz. Şifre loglanmaz.
    /// </summary>
    private async Task SifreyiEsitleAsync(
        UserManager<ApplicationUser> userManager, SifreDegisikligi sifreDegisikligi, string kullaniciAdi, string? sifre)
    {
        if (string.IsNullOrEmpty(sifre)
            || await userManager.FindByNameAsync(kullaniciAdi) is not { } kullanici
            || await userManager.CheckPasswordAsync(kullanici, sifre))
        {
            return;
        }

        var token = await userManager.GeneratePasswordResetTokenAsync(kullanici);
        var sonuc = await userManager.ResetPasswordAsync(kullanici, token, sifre);
        if (!sonuc.Succeeded)
        {
            logger.LogError("Test kullanıcısı {KullaniciAdi} için şifre eşitlenemedi: {Hatalar}",
                kullaniciAdi, string.Join("; ", sonuc.Errors.Select(e => e.Description)));
            return;
        }

        await sifreDegisikligi.SifirlandiAsync(kullanici, "neden=test-sifresi-esitleme");
        logger.LogInformation("Test kullanıcısının şifresi user-secrets değerine eşitlendi, açık oturumları kapatıldı: {KullaniciAdi}",
            kullaniciAdi);
    }

    /// <summary>
    /// Kullanıcı yoksa verilen şifreyle oluşturur (şifre yoksa atlar). Varsa şifresine, 2FA ayarlarına ve diğer
    /// bilgilerine dokunmaz; yalnızca tanımdaki eksik rolleri ekler (sonuç kümesi kurallara uymuyorsa eklemez).
    /// <paramref name="rolDegisikligi"/> verilirse (açılışta verilir) eksik roller onun üzerinden eklenir: rol kümesi
    /// değişen kullanıcının açık oturumları kapatılır ve "RolDegisti" denetim kaydı yazılır; küme değişmiyorsa hiçbir
    /// şey yapılmaz. Verilmezse (yalnızca testler) roller doğrudan eklenir.
    /// </summary>
    public static async Task TestKullanicisiOlusturAsync(
        UserManager<ApplicationUser> userManager, TestKullanicisi bilgi, string? sifre, ILogger logger,
        RolDegisikligiIslemi? rolDegisikligi = null)
    {
        if (await userManager.FindByNameAsync(bilgi.KullaniciAdi) is { } mevcut)
        {
            var roller = await userManager.GetRolesAsync(mevcut);
            var eksik = bilgi.Roller.Except(roller, StringComparer.Ordinal).ToArray();
            if (eksik.Length == 0)
            {
                return;
            }

            if (rolDegisikligi is not null)
            {
                var degisiklik = await rolDegisikligi.UygulaAsync(mevcut, eksik, []);
                if (degisiklik.Degisti)
                {
                    logger.LogInformation("Test kullanıcısına roller eklendi, açık oturumları kapatıldı: {KullaniciAdi} ({Roller})",
                        bilgi.KullaniciAdi, string.Join(", ", eksik));
                }

                if (degisiklik.Hatalar.Count > 0)
                {
                    logger.LogError("Test kullanıcısı {KullaniciAdi} için roller eklenmedi: {Hatalar}",
                        bilgi.KullaniciAdi, string.Join(" ", degisiklik.Hatalar));
                }

                return;
            }

            var hatalar = RolDogrulayici.Hatalar([.. roller, .. eksik], mevcut.Fakulte, mevcut.Bolum);
            if (hatalar.Count > 0)
            {
                logger.LogError("Test kullanıcısı {KullaniciAdi} için roller eklenmedi: {Hatalar}",
                    bilgi.KullaniciAdi, string.Join(" ", hatalar));
                return;
            }

            var ekleme = await userManager.AddToRolesAsync(mevcut, eksik);
            if (ekleme.Succeeded)
            {
                logger.LogInformation("Test kullanıcısına roller eklendi: {KullaniciAdi} ({Roller})",
                    bilgi.KullaniciAdi, string.Join(", ", eksik));
            }
            else
            {
                logger.LogError("Test kullanıcısı {KullaniciAdi} için roller eklenemedi: {Hatalar}",
                    bilgi.KullaniciAdi, string.Join("; ", ekleme.Errors.Select(e => e.Description)));
            }

            return;
        }

        if (string.IsNullOrEmpty(sifre))
        {
            logger.LogWarning(
                "Test kullanıcısı {KullaniciAdi} atlandı: 'TestKullanicilari:{Anahtar}:Sifre' user-secrets'ta tanımlı değil.",
                bilgi.KullaniciAdi, bilgi.AyarAnahtari);
            return;
        }

        var kullanici = new ApplicationUser
        {
            UserName = bilgi.KullaniciAdi,
            Email = bilgi.Email,
            EmailConfirmed = true,
            AdSoyad = bilgi.AdSoyad,
            Fakulte = bilgi.Fakulte,
            Bolum = bilgi.Bolum,
        };

        var sonuc = await userManager.CreateAsync(kullanici, sifre);
        if (sonuc.Succeeded)
        {
            sonuc = await userManager.AddToRolesAsync(kullanici, bilgi.Roller);
        }

        if (sonuc.Succeeded)
        {
            logger.LogInformation("Test kullanıcısı oluşturuldu: {KullaniciAdi} ({Roller})",
                bilgi.KullaniciAdi, string.Join(", ", bilgi.Roller));
        }
        else
        {
            logger.LogError("Test kullanıcısı {KullaniciAdi} oluşturulamadı: {Hatalar}",
                bilgi.KullaniciAdi, string.Join("; ", sonuc.Errors.Select(e => e.Description)));
        }
    }
}
