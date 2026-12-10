using System.Text.Json;
using Microsoft.AspNetCore.Identity;
using OpenIddict.Abstractions;
using Selcuk.Identity.Data;
using Selcuk.Identity.Hesap;
using Selcuk.Identity.Oidc;
using static OpenIddict.Abstractions.OpenIddictConstants;

namespace Selcuk.Identity.TekSifre;

/// <summary>
/// TekSifre uyum modunda açılışta: dosyalardaki istemcileri OpenIddict'e idempotent kaydeder (<see cref="KaynakOzelligi"/>
/// = "teksifre-istemci") ve (yalnızca <c>TekSifreUyum:DemoParola</c> user-secrets'ta varsa) demo kullanıcıları oluşturur.
/// Kapalı modda hiçbir şey yapmaz. <see cref="BaslangicVerisi"/>'ndan sonra çalışır (roller ve kapsamlar hazırdır).
/// Dosyadan çıkarılan istemci silinmez. Sırlar ve parola loglanmaz. Development'ta var olan TekSifre demo hesaplarının
/// parolası DemoParola'ya eşitlenir (<see cref="DemoParolalariniEsitleAsync"/>).
/// </summary>
public sealed class TekSifreBaslangici(
    TekSifreYapilandirmasi yapilandirma,
    IServiceProvider services,
    IConfiguration configuration,
    ILogger<TekSifreBaslangici> logger,
    IHostEnvironment? ortam = null) : IHostedService
{
    /// <summary>İstemcinin kaynağı: bu işaretli istemciler TekSifre sözleşmesine göre davranır (roller, claim'ler, 403).</summary>
    public const string KaynakOzelligi = "kaynak";
    public const string KaynakDegeri = "teksifre-istemci";
    public const string IkonOzelligi = "ikon";
    public const string GrupFakulte = "Fakülte otomasyonları";

    private const string Fakulte = "Teknoloji Fakültesi";
    private const string Bilgisayar = "Bilgisayar Mühendisliği";

    /// <summary>Yerleşik demo kullanıcıların sabit kümesi (TekSifre kitinin demo kullanıcılarıyla aynı kullanıcı adları).</summary>
    public static readonly IReadOnlyList<DemoHesap> YerlesikDemoHesaplar =
    [
        new("yonetici", "Sistem Yöneticisi", null, [], [TekSifreRolleri.SistemYoneticisi], null, null, null, null),
        new("231101001", "Ayşe Demir", null, [Selcuk.Roller.Ogrenci], [], Bilgisayar, "231101001", null, null),
        new("231101002", "Mehmet Kaya", null, [Selcuk.Roller.Ogrenci], [], Bilgisayar, "231101002", null, null),
        new("akademik1", "Zeynep Arslan", "Doç. Dr.", [Selcuk.Roller.Akademisyen], [], Bilgisayar, null, "9001", null),
        new("idari1", "Fatma Çelik", null, [Selcuk.Roller.Personel], [], null, null, "9002", null),
        new("baskan1", "Hasan Öztürk", "Prof. Dr.", [Selcuk.Roller.Akademisyen, Selcuk.Roller.BolumBaskani], [], Bilgisayar, null, "9003", null),
    ];

    /// <param name="KatalogRolleri">Bu sunucunun rol kataloğundaki roller (kullanıcı türü, BolumBaskani).</param>
    /// <param name="EkRoller">Katalogda olmayan TekSifre rolleri (teksifre_rol claim'i olur).</param>
    public sealed record DemoHesap(
        string KullaniciAdi, string AdSoyad, string? Unvan, string[] KatalogRolleri, string[] EkRoller, string? Bolum,
        string? OgrenciNo, string? Sicil, string? Eposta);

    public static IReadOnlyList<string> YerlesikKullaniciAdlari => [.. YerlesikDemoHesaplar.Select(h => h.KullaniciAdi)];

    public async Task StartAsync(CancellationToken cancellationToken)
    {
        if (!yapilandirma.Etkin)
        {
            return;
        }

        var devralinan = yapilandirma.Dosyalar.Select(d => d.Istemci.ClientId).Where(DevralinabilirMi).ToList();
        if (devralinan.Count > 0)
        {
            logger.LogWarning("TekSifre istemci dosyaları şu istemcilerimizi bu açılışta devraldı: {Istemciler}", string.Join(", ", devralinan));
        }

        await using var scope = services.CreateAsyncScope();
        var applicationManager = scope.ServiceProvider.GetRequiredService<IOpenIddictApplicationManager>();
        foreach (var dosya in yapilandirma.Dosyalar)
        {
            await IstemciKaydetAsync(applicationManager, dosya.Istemci, cancellationToken);
            if (dosya.Istemci.CorsKaynaklari.Count > 0)
            {
                logger.LogWarning("'{ClientId}' istemcisinin corsKaynaklari yok sayıldı: bu sunucu token ucunda CORS açmaz " +
                                  "(açık istemci tarayıcıdan doğrudan token isteyemez).", dosya.Istemci.ClientId);
            }
        }

        var parola = configuration[TekSifreAyarlari.DemoParolaAyari];
        if (string.IsNullOrEmpty(parola))
        {
            logger.LogWarning("TekSifre demo kullanıcıları oluşturulmadı: '{Anahtar}' user-secrets'ta tanımlı değil.",
                TekSifreAyarlari.DemoParolaAyari);
            return;
        }

        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var hesaplar = YerlesikDemoHesaplar
            .Concat(yapilandirma.Dosyalar.SelectMany(d => d.DemoKullanicilar).Select(DosyadanHesap))
            .ToList();
        foreach (var hesap in hesaplar)
        {
            await DemoKullaniciOlusturAsync(userManager, hesap, parola);
        }

        if ((ortam ?? services.GetService<IHostEnvironment>())?.IsDevelopment() == true)
        {
            await DemoParolalariniEsitleAsync(scope.ServiceProvider, hesaplar, parola);
        }
    }

    /// <summary>
    /// R25: DemoParola sonradan değiştiyse önceden oluşmuş TekSifre demo hesaplarının (yerleşik altı hesap ve dosyalardaki
    /// demoKullanicilar) parolasını Identity'nin sıfırlama akışıyla DemoParola'ya eşitler (R13'teki gösterim hesabı
    /// eşitlemesi gibi: oturumlar ve token'lar kapanır, denetim kaydı yazılır). Yalnızca uyum modunda, Development'ta ve
    /// DemoParola varken çağrılır. Hesap, kullanıcı adı ve ad soyadı demo tanımıyla aynıysa TekSifre demo hesabı sayılır
    /// (aynı adla elle açılmış başka bir hesap etkilenmez). Bizim test ve gösterim hesaplarımız, ölçüm kullanıcıları, yerel
    /// şifresi olmayan veya dış girişi (kurumsal hesap) olan kullanıcılar atlanır. Kilit ve hatalı deneme sayacı değişmez. Günlüğe yalnızca
    /// sayı yazılır; parola veya özeti yazılmaz. Eşitlenen hesap sayısını döndürür.
    /// </summary>
    public async Task<int> DemoParolalariniEsitleAsync(IServiceProvider kapsam, IEnumerable<DemoHesap> hesaplar, string parola)
    {
        var userManager = kapsam.GetRequiredService<UserManager<ApplicationUser>>();
        var sifreDegisikligi = kapsam.GetRequiredService<SifreDegisikligi>();
        var bizimHesaplar = BaslangicVerisi.TestKullanicilari.Select(k => k.KullaniciAdi).ToHashSet(StringComparer.OrdinalIgnoreCase);
        int esitlenen = 0, basarisiz = 0;
        foreach (var hesap in hesaplar.DistinctBy(h => h.KullaniciAdi, StringComparer.OrdinalIgnoreCase))
        {
            var ad = hesap.KullaniciAdi;
            if (bizimHesaplar.Contains(ad) || BaslangicVerisi.GosterimHesaplari.Contains(ad)
                || OlcumKullanicilari.OlcumKullanicisiMi(ad)
                || await userManager.FindByNameAsync(ad) is not { } kullanici
                || !string.Equals(kullanici.AdSoyad, hesap.AdSoyad, StringComparison.Ordinal)
                || string.IsNullOrEmpty(kullanici.PasswordHash)
                || (await userManager.GetLoginsAsync(kullanici)).Count > 0
                || await userManager.CheckPasswordAsync(kullanici, parola))
            {
                continue;
            }

            var token = await userManager.GeneratePasswordResetTokenAsync(kullanici);
            if (!(await userManager.ResetPasswordAsync(kullanici, token, parola)).Succeeded)
            {
                basarisiz++;
                continue;
            }

            await sifreDegisikligi.SifirlandiAsync(kullanici, "neden=teksifre-demo-parola-esitleme", kilidiAc: false);
            esitlenen++;
        }

        if (esitlenen > 0)
        {
            logger.LogInformation("TekSifre demo hesapları: {Sayi} hesabın parolası eşitlendi.", esitlenen);
        }

        if (basarisiz > 0)
        {
            logger.LogError("TekSifre demo hesapları: {Sayi} hesabın parolası eşitlenemedi (DemoParola şifre politikasına uymuyor olabilir).", basarisiz);
        }

        return esitlenen;
    }

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    /// <summary>
    /// Bir TekSifre istemci dosyasının devralabileceği istemcilerimiz: on bir bölüm otomasyonu (kitin port tablosu aynı
    /// adları kullanır: staj-otomasyonu, intibak-otomasyonu, ...). Demo OBİS, Demo Yemekhane ve Tek Kapı devralınmaz.
    /// </summary>
    public static bool DevralinabilirMi(string clientId) =>
        Yonetim.BolumErisimi.OtomasyonKimlikleri.Contains(clientId, StringComparer.Ordinal);

    /// <summary>
    /// İstemci kaydı: yoksa oluşturulur, varsa güncellenir; aynı dosya iki kez okunsa tek istemci kalır. Aynı kimlikte
    /// bizim bir otomasyon istemcimiz varsa dosyadaki tanımla değiştirilir (devralma; bir sonraki uyum modsuz açılışta
    /// <see cref="BaslangicVerisi"/> geri yükler). Başka bir istemcimizin (ör. demo-obis) kimliği dosyada geçerse açılış durur.
    /// </summary>
    public async Task IstemciKaydetAsync(IOpenIddictApplicationManager applicationManager, TekSifreIstemci istemci,
        CancellationToken cancellationToken = default)
    {
        var tanim = Tanim(istemci);
        if (await applicationManager.FindByClientIdAsync(istemci.ClientId, cancellationToken) is { } mevcut)
        {
            var ozellikler = await applicationManager.GetPropertiesAsync(mevcut, cancellationToken);
            if ((!ozellikler.TryGetValue(KaynakOzelligi, out var kaynak) || kaynak.GetString() != KaynakDegeri)
                && !DevralinabilirMi(istemci.ClientId))
            {
                throw new InvalidOperationException(
                    $"'{istemci.ClientId}' istemci kimliği bu sunucudaki başka bir istemciye ait; dosyadaki clientId değiştirilmeli.");
            }

            await applicationManager.UpdateAsync(mevcut, tanim, cancellationToken);
            logger.LogInformation("TekSifre istemcisi güncellendi: {ClientId}", istemci.ClientId);
        }
        else
        {
            await applicationManager.CreateAsync(tanim, cancellationToken);
            logger.LogInformation("TekSifre istemcisi kaydedildi: {ClientId}", istemci.ClientId);
        }
    }

    public static OpenIddictApplicationDescriptor Tanim(TekSifreIstemci istemci)
    {
        var tanim = new OpenIddictApplicationDescriptor
        {
            ClientId = istemci.ClientId,
            ClientSecret = istemci.Gizli ? istemci.Sir : null,
            ClientType = istemci.Gizli ? ClientTypes.Confidential : ClientTypes.Public,
            ApplicationType = ApplicationTypes.Web,
            // TekSifre sözleşmesi: onay ekranı yok.
            ConsentType = ConsentTypes.Implicit,
            DisplayName = istemci.Ad,
            Permissions =
            {
                Permissions.Endpoints.Authorization,
                Permissions.Endpoints.Token,
                Permissions.Endpoints.EndSession,
                Permissions.Endpoints.Revocation,
                Permissions.GrantTypes.AuthorizationCode,
                Permissions.GrantTypes.RefreshToken,
                Permissions.ResponseTypes.Code,
            },
            Requirements = { Requirements.Features.ProofKeyForCodeExchange },
        };

        foreach (var kapsam in istemci.Kapsamlar.Where(k => k != Scopes.OpenId))
        {
            tanim.Permissions.Add(Permissions.Prefixes.Scope + kapsam);
        }

        foreach (var adres in istemci.GirisDonusAdresleri)
        {
            tanim.RedirectUris.Add(adres);
        }

        foreach (var adres in istemci.CikisDonusAdresleri)
        {
            tanim.PostLogoutRedirectUris.Add(adres);
        }

        var anaSayfa = istemci.AnaSayfa ?? new Uri(istemci.GirisDonusAdresleri[0].GetLeftPart(UriPartial.Authority) + "/");
        tanim.Properties[KaynakOzelligi] = JsonSerializer.SerializeToElement(KaynakDegeri);
        tanim.Properties[Istemciler.ClientUriOzelligi] = JsonSerializer.SerializeToElement(anaSayfa.AbsoluteUri);
        tanim.Properties[Istemciler.GrupOzelligi] = JsonSerializer.SerializeToElement(GrupFakulte);
        tanim.Properties[Istemciler.MfaZorunluOzelligi] = JsonSerializer.SerializeToElement(false);
        tanim.Properties[Istemciler.IzinliRollerOzelligi] = JsonSerializer.SerializeToElement(istemci.IzinliRoller);
        if (istemci.BackChannelAdresi is not null)
        {
            tanim.Properties[Istemciler.BackChannelLogoutUriOzelligi] = JsonSerializer.SerializeToElement(istemci.BackChannelAdresi.AbsoluteUri);
        }

        if (istemci.Aciklama is not null)
        {
            tanim.Properties[Istemciler.AciklamaOzelligi] = JsonSerializer.SerializeToElement(istemci.Aciklama);
        }

        if (istemci.Ikon is not null)
        {
            tanim.Properties[IkonOzelligi] = JsonSerializer.SerializeToElement(istemci.Ikon);
        }

        return tanim;
    }

    /// <summary>Kayıt kaynağı TekSifre istemcisi mi (özel ayarlardaki işaretten).</summary>
    public static bool TekSifreIstemcisi(System.Collections.Immutable.ImmutableDictionary<string, JsonElement> ozellikler) =>
        ozellikler.TryGetValue(KaynakOzelligi, out var kaynak) && kaynak.ValueKind == JsonValueKind.String
        && kaynak.GetString() == KaynakDegeri;

    private static DemoHesap DosyadanHesap(TekSifreDemoKullanici demo)
    {
        var katalog = new List<string>
        {
            demo.Tur switch
            {
                TekSifreRolleri.Ogrenci => Selcuk.Roller.Ogrenci,
                TekSifreRolleri.AkademikPersonel => Selcuk.Roller.Akademisyen,
                _ => Selcuk.Roller.Personel,
            },
        };
        if (demo.Roller.Contains(TekSifreRolleri.BolumBaskani))
        {
            katalog.Add(Selcuk.Roller.BolumBaskani);
        }

        var ek = demo.Roller.Where(r => r is not (TekSifreRolleri.Ogrenci or TekSifreRolleri.AkademikPersonel
            or TekSifreRolleri.IdariPersonel or TekSifreRolleri.BolumBaskani)).ToArray();
        return new DemoHesap(demo.KullaniciAdi, $"{demo.Ad} {demo.Soyad}", demo.Unvan, [.. katalog], ek,
            BolumAdi(demo.Bolum), demo.OgrenciNo, demo.PersonelNo, demo.Eposta);
    }

    /// <summary>Dosyadaki bölüm KODU (ör. BM) → bölümün adı; bilinmeyen değer olduğu gibi (ad olarak) kullanılır.</summary>
    private static string? BolumAdi(string? kod) => kod switch
    {
        null => null,
        "BM" => Bilgisayar,
        "EEM" => "Elektrik-Elektronik Mühendisliği",
        _ => kod,
    };

    private async Task DemoKullaniciOlusturAsync(UserManager<ApplicationUser> userManager, DemoHesap hesap, string parola)
    {
        // Var olan hesaba (ve parolasına) dokunulmaz.
        if (await userManager.FindByNameAsync(hesap.KullaniciAdi) is not null)
        {
            return;
        }

        var kullanici = new ApplicationUser
        {
            UserName = hesap.KullaniciAdi,
            Email = hesap.Eposta ?? $"{hesap.KullaniciAdi}@test.local",
            EmailConfirmed = true,
            AdSoyad = hesap.AdSoyad,
            Fakulte = hesap.Bolum is null && hesap.KatalogRolleri.Length == 0 ? null : Fakulte,
            Bolum = hesap.Bolum,
        };

        var sonuc = await userManager.CreateAsync(kullanici, parola);
        if (sonuc.Succeeded && hesap.KatalogRolleri.Length > 0)
        {
            sonuc = await userManager.AddToRolesAsync(kullanici, hesap.KatalogRolleri);
        }

        if (sonuc.Succeeded)
        {
            var claimler = hesap.EkRoller.Select(r => new System.Security.Claims.Claim(TekSifreRolleri.RolClaimi, r)).ToList();
            AddIfNotNull(claimler, TekSifreRolleri.UnvanClaimi, hesap.Unvan);
            AddIfNotNull(claimler, OidcKimlik.OgrenciNoClaim, hesap.OgrenciNo);
            AddIfNotNull(claimler, OidcKimlik.SicilClaim, hesap.Sicil);
            sonuc = await userManager.AddClaimsAsync(kullanici, claimler);
        }

        if (sonuc.Succeeded)
        {
            logger.LogInformation("TekSifre demo kullanıcısı oluşturuldu: {KullaniciAdi}", hesap.KullaniciAdi);
        }
        else
        {
            logger.LogError("TekSifre demo kullanıcısı {KullaniciAdi} oluşturulamadı: {Hatalar}",
                hesap.KullaniciAdi, string.Join("; ", sonuc.Errors.Select(e => e.Description)));
        }
    }

    private static void AddIfNotNull(List<System.Security.Claims.Claim> liste, string tur, string? deger)
    {
        if (!string.IsNullOrEmpty(deger))
        {
            liste.Add(new System.Security.Claims.Claim(tur, deger));
        }
    }
}
