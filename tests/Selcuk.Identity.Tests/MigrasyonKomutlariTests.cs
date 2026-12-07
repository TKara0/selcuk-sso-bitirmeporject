using Microsoft.Extensions.DependencyInjection;
using Selcuk.Identity.Data;

namespace Selcuk.Identity.Tests;

/// <summary>
/// Açılışta migration denetimi ve komut satırı seçenekleri (<c>--migration-durumu</c>, <c>--migration-uygula</c>).
/// Gerçek SQL Server'a bağlanmaz: sahte <see cref="IMigrasyonKaynagi"/> ile çıkış kodları ve mesajlar denetlenir; gerçek
/// LocalDB doğrulaması elle yapılır (docs/olcumler değil, docs/CURRENT_STATE.md).
/// </summary>
public sealed class MigrasyonKomutlariTests
{
    private sealed class SahteKaynak(IReadOnlyList<string> bekleyen, Exception? baglantiHatasi = null, Exception? uygulamaHatasi = null)
        : IMigrasyonKaynagi
    {
        public List<string> Bekleyen { get; } = [.. bekleyen];
        public int UygulamaSayisi { get; private set; }

        public Task<IReadOnlyList<string>> BekleyenleriAlAsync(CancellationToken iptal = default)
            => baglantiHatasi is not null ? throw baglantiHatasi : Task.FromResult<IReadOnlyList<string>>([.. Bekleyen]);

        public Task<IReadOnlyList<string>> UygulaAsync(CancellationToken iptal = default)
        {
            UygulamaSayisi++;
            if (uygulamaHatasi is not null)
            {
                throw uygulamaHatasi;
            }

            var uygulanan = Bekleyen.ToList();
            Bekleyen.Clear();
            return Task.FromResult<IReadOnlyList<string>>(uygulanan);
        }
    }

    private static readonly string[] IkiMigration = ["20260101000000_Baslangic", "20260102000000_BolumErisimKisitlari"];

    [Fact]
    public async Task Bekleyen_migration_varken_acilis_denetimi_3_doner_adlari_ve_cozumu_yazar()
    {
        var hata = new StringWriter();
        var kod = await MigrasyonKomutlari.AcilisDenetimiAsync(new SahteKaynak(IkiMigration), hata);

        Assert.Equal(3, kod);
        var metin = hata.ToString();
        Assert.Contains("uygulanmamış migration var", metin);
        foreach (var ad in IkiMigration)
        {
            Assert.Contains(ad, metin);
        }

        Assert.Contains("python start.py --kurulum", metin);
        Assert.Contains("dotnet run --project src/Selcuk.Identity -- --migration-uygula", metin);
    }

    [Fact]
    public async Task Bekleyen_yokken_acilis_denetimi_0_doner_ve_hicbir_sey_yazmaz()
    {
        var hata = new StringWriter();
        Assert.Equal(0, await MigrasyonKomutlari.AcilisDenetimiAsync(new SahteKaynak([]), hata));
        Assert.Equal("", hata.ToString());
    }

    [Fact]
    public async Task Veritabanina_baglanilamazsa_acilis_denetimi_4_doner_ve_ayri_mesaj_verir()
    {
        var hata = new StringWriter();
        var kod = await MigrasyonKomutlari.AcilisDenetimiAsync(
            new SahteKaynak([], baglantiHatasi: new InvalidOperationException("sunucu yok")), hata);

        Assert.Equal(4, kod);
        Assert.Contains("Veritabanına bağlanılamadı", hata.ToString());
        Assert.Contains("LocalDB", hata.ToString());
        Assert.DoesNotContain("uygulanmamış migration", hata.ToString());
    }

    [Fact]
    public async Task Durum_secenegi_0_3_ve_4_kodlariyla_cikar_ve_hicbir_sey_uygulamaz()
    {
        var guncel = new SahteKaynak([]);
        var cikti = new StringWriter();
        Assert.Equal(0, await MigrasyonKomutlari.CalistirAsync("durum", guncel, cikti));
        Assert.Contains("bekleyen migration yok", cikti.ToString());

        var bekleyen = new SahteKaynak(IkiMigration);
        cikti = new StringWriter();
        Assert.Equal(3, await MigrasyonKomutlari.CalistirAsync("durum", bekleyen, cikti));
        Assert.All(IkiMigration, ad => Assert.Contains(ad, cikti.ToString()));
        Assert.Equal(0, bekleyen.UygulamaSayisi); // yalnızca listeler

        cikti = new StringWriter();
        Assert.Equal(4, await MigrasyonKomutlari.CalistirAsync("durum",
            new SahteKaynak([], baglantiHatasi: new TimeoutException()), cikti));
        Assert.Contains("Veritabanına bağlanılamadı", cikti.ToString());
    }

    [Fact]
    public async Task Uygula_secenegi_bekleyenleri_uygular_listeler_ve_0_doner()
    {
        var kaynak = new SahteKaynak(IkiMigration);
        var cikti = new StringWriter();

        Assert.Equal(0, await MigrasyonKomutlari.CalistirAsync("uygula", kaynak, cikti));
        Assert.Equal(1, kaynak.UygulamaSayisi);
        Assert.Empty(kaynak.Bekleyen);
        Assert.Contains("2 migration uygulandı", cikti.ToString());
        Assert.All(IkiMigration, ad => Assert.Contains(ad, cikti.ToString()));

        // İkinci çalıştırma: yapılacak iş yok, uygulama çağrılmaz.
        cikti = new StringWriter();
        Assert.Equal(0, await MigrasyonKomutlari.CalistirAsync("uygula", kaynak, cikti));
        Assert.Equal(1, kaynak.UygulamaSayisi);
        Assert.Contains("zaten güncel", cikti.ToString());
    }

    [Fact]
    public async Task Uygula_secenegi_hata_olursa_sifirdan_farkli_kodla_cikar()
    {
        var cikti = new StringWriter();
        Assert.Equal(5, await MigrasyonKomutlari.CalistirAsync("uygula",
            new SahteKaynak(IkiMigration, uygulamaHatasi: new InvalidOperationException("tablo var")), cikti));
        Assert.Contains("Migration uygulanamadı", cikti.ToString());

        cikti = new StringWriter();
        Assert.Equal(4, await MigrasyonKomutlari.CalistirAsync("uygula",
            new SahteKaynak([], baglantiHatasi: new TimeoutException()), cikti));
    }

    [Fact]
    public async Task Secenekler_taninir_ve_birlikte_verilemez()
    {
        Assert.Null(MigrasyonKomutlari.Secenek([]));
        Assert.Null(MigrasyonKomutlari.Secenek(["--teksifre", "x.json"]));
        Assert.Equal("durum", MigrasyonKomutlari.Secenek(["--migration-durumu"]));
        Assert.Equal("uygula", MigrasyonKomutlari.Secenek(["--migration-uygula"]));
        Assert.Equal("hata", MigrasyonKomutlari.Secenek(["--migration-durumu", "--migration-uygula"]));
        Assert.Equal(2, await MigrasyonKomutlari.CalistirAsync("hata", new SahteKaynak([]), new StringWriter()));
    }

    [Fact]
    public async Task Test_fabrikalari_denetimden_etkilenmez_SQLite_ve_EnsureCreated_icin_denetim_calismaz()
    {
        using var fabrika = new SelcukIdentityFactory();
        using var istemci = fabrika.CreateClient(); // uygulama açılışı denetimden geçti (açılmasaydı istisna olurdu)
        await using var kapsam = fabrika.Services.CreateAsyncScope();
        var db = kapsam.ServiceProvider.GetRequiredService<ApplicationDbContext>();

        // Denetim yalnızca SQL Server'da çalışır; test fabrikası SQLite'tır.
        Assert.False(MigrasyonKomutlari.Gerekli(db));

        // Denetim çalışsaydı bu veritabanı (EnsureCreated; migration geçmişi yok) "bekleyen var" derdi: ayrım gerekli.
        var bekleyen = await new EfMigrasyonKaynagi(db).BekleyenleriAlAsync();
        Assert.NotEmpty(bekleyen);
        Assert.Contains(bekleyen, ad => ad.EndsWith("_BolumErisimKisitlari", StringComparison.Ordinal));
    }
}
