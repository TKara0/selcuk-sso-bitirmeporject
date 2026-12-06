using System.Security.Claims;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Selcuk.Otomasyon.TestOrtak;

namespace Selcuk.Otomasyon.Ortak.Tests;

/// <summary>
/// Bölüm şart değerlerinin okunması (R20): yalnızca Mock dışında ve secret varken, katalogla yeniden doğrulama, 5 dakikalık
/// önbellek ve bölüm bazında geçersiz kılma, ulaşılamayınca varsayılan, kayıt bazında uygulama. Ağ yoktur (sahte işleyici).
/// </summary>
public sealed class BolumSartTests
{
    private const string Fakulte = "Teknoloji Fakültesi";
    private const string Bilgisayar = "Bilgisayar Mühendisliği";
    private const string Elektrik = "Elektrik-Elektronik Mühendisliği";
    private const string Uygulama = "mezuniyet-otomasyonu";

    private sealed class SahteSaat(DateTimeOffset simdi) : TimeProvider
    {
        public DateTimeOffset Simdi { get; set; } = simdi;

        public override DateTimeOffset GetUtcNow() => Simdi;
    }

    private sealed class Sartlar : IDogrulanabilirAyar
    {
        public int GerekenAkts { get; set; } = 240;

        public decimal GnoAltSiniri { get; set; } = 2.00m;

        public string? Hata() => GerekenAkts <= 0 ? "GerekenAkts sıfırdan büyük olmalı." : null;
    }

    private sealed class Ortam
    {
        public SahteBolumSartlari Kimlik { get; } = new();

        public SahteSaat Saat { get; } = new(new DateTimeOffset(2026, 12, 7, 9, 0, 0, TimeSpan.Zero));

        public BolumSartDeposu Depo { get; }

        public Ortam(bool etkin = true, TimeSpan? onbellek = null)
        {
            var services = new ServiceCollection();
            services.AddHttpClient(BolumSartAyarlari.HttpIstemciAdi).ConfigurePrimaryHttpMessageHandler(() => Kimlik);
            var ayarlar = new BolumSartAyarlari
            {
                Kimlik = new Uri("https://kimlik.test.local/"),
                ClientId = Uygulama,
                ClientSecret = "test-secret",
                Katalog = Selcuk.Sartlar.SartKatalogu.Bul(Uygulama),
                Etkin = etkin,
                OnbellekSuresi = onbellek ?? BolumSartDeposu.Sure,
            };
            Depo = new BolumSartDeposu(ayarlar, services.BuildServiceProvider().GetRequiredService<IHttpClientFactory>(),
                Saat, NullLogger<BolumSartDeposu>.Instance);
        }
    }

    [Fact]
    public async Task Okuma_kapaliysa_hic_istek_atilmaz()
    {
        var o = new Ortam(etkin: false);
        o.Kimlik.Ayarla(Fakulte, Bilgisayar, ("GerekenAkts", "200"));

        var sonuc = await o.Depo.AlAsync(Fakulte, Bilgisayar);

        Assert.True(sonuc.Alindi);
        Assert.Empty(sonuc.Degerler);
        Assert.Empty(o.Kimlik.Istekler);
    }

    [Fact]
    public async Task Degerler_katalogla_yeniden_dogrulanir()
    {
        var o = new Ortam();
        o.Kimlik.Ayarla(Fakulte, Bilgisayar, ("GerekenAkts", "200"), ("GnoAltSiniri", "9"), ("Bilinmeyen", "1"));

        var sonuc = await o.Depo.AlAsync(Fakulte, Bilgisayar);

        Assert.Equal(new Dictionary<string, string> { ["GerekenAkts"] = "200" }, sonuc.Degerler);
    }

    [Fact]
    public async Task Onbellek_bes_dakika_sonra_yenilenir_ve_bolum_bazinda_gecersiz_kilinir()
    {
        var o = new Ortam();
        o.Kimlik.Ayarla(Fakulte, Bilgisayar, ("GerekenAkts", "200"));

        await o.Depo.AlAsync(Fakulte, Bilgisayar);
        await o.Depo.AlAsync(Fakulte, Bilgisayar);
        Assert.Equal(1, o.Kimlik.OkumaSayisi);

        o.Saat.Simdi += BolumSartDeposu.Sure + TimeSpan.FromSeconds(1);
        await o.Depo.AlAsync(Fakulte, Bilgisayar);
        Assert.Equal(2, o.Kimlik.OkumaSayisi);

        await o.Depo.AlAsync(Fakulte, Elektrik);
        o.Depo.Gecersiz(Fakulte, Bilgisayar);
        o.Kimlik.Ayarla(Fakulte, Bilgisayar, ("GerekenAkts", "210"));
        var yeni = await o.Depo.AlAsync(Fakulte, Bilgisayar);
        Assert.Equal("210", yeni.Degerler["GerekenAkts"]);
        await o.Depo.AlAsync(Fakulte, Elektrik); // dokunulmayan bölüm önbellekte kalır
        Assert.Equal(4, o.Kimlik.OkumaSayisi);
    }

    [Fact]
    public async Task Ulasilamayinca_hata_firlatilmaz_kisa_sure_saklanir_sonra_yeniden_denenir()
    {
        var o = new Ortam();
        o.Kimlik.Ulasilamaz = true;

        var ilk = await o.Depo.AlAsync(Fakulte, Bilgisayar);
        await o.Depo.AlAsync(Fakulte, Bilgisayar);
        var istekSayisi = o.Kimlik.Istekler.Count;

        Assert.False(ilk.Alindi);
        Assert.Empty(ilk.Degerler);
        Assert.Equal(istekSayisi, o.Kimlik.Istekler.Count); // 30 sn içinde tekrar denenmez (ikinci çağrı yeni istek atmadı)

        o.Kimlik.Ulasilamaz = false;
        o.Kimlik.Ayarla(Fakulte, Bilgisayar, ("GerekenAkts", "200"));
        o.Saat.Simdi += BolumSartDeposu.UlasilamadiSuresi + TimeSpan.FromSeconds(1);
        var sonra = await o.Depo.AlAsync(Fakulte, Bilgisayar);

        Assert.True(sonra.Alindi);
        Assert.Equal("200", sonra.Degerler["GerekenAkts"]);
    }

    // ---------- Kayıt bazında uygulama ----------

    private static BolumSartlari<Sartlar> KayitBazli(Ortam o, BolumSartDurumu durum, string kullaniciBolum = Bilgisayar)
    {
        var yapilandirma = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["MezuniyetSartlari:GerekenAkts"] = "240", ["MezuniyetSartlari:GnoAltSiniri"] = "2.00",
        }).Build();
        var kullanici = new ClaimsPrincipal(new ClaimsIdentity(
            [new Claim("preferred_username", "komisyon.test"), new Claim("bolum", kullaniciBolum), new Claim("fakulte", Fakulte)], "Test"));
        return new BolumSartlari<Sartlar>(Options.Create(new Sartlar()), "MezuniyetSartlari", yapilandirma, o.Depo, durum,
            new HttpContextAccessor { HttpContext = new DefaultHttpContext { User = kullanici } },
            NullLogger<BolumSartlari<Sartlar>>.Instance);
    }

    [Fact]
    public async Task Her_kayit_kendi_bolumunun_degeriyle_degerlendirilir_ve_yalnizca_degisen_isaretlenir()
    {
        var o = new Ortam();
        o.Kimlik.Ayarla(Fakulte, Bilgisayar, ("GerekenAkts", "200"), ("GnoAltSiniri", "2.50"));
        var durum = new BolumSartDurumu();
        var sartlar = KayitBazli(o, durum);

        await sartlar.YukleAsync([(Fakulte, Bilgisayar), (Fakulte, Elektrik)]);

        Assert.Equal(200, sartlar.Icin(Fakulte, Bilgisayar).GerekenAkts);
        Assert.Equal(2.50m, sartlar.Icin(Fakulte, Bilgisayar).GnoAltSiniri);
        Assert.Equal(240, sartlar.Icin(Fakulte, Elektrik).GerekenAkts);       // değeri olmayan bölüm: varsayılan
        Assert.Equal(240, sartlar.Icin(Fakulte, "Yüklenmemiş Bölüm").GerekenAkts);
        Assert.Equal(200, sartlar.Sayfa.GerekenAkts);                          // sayfa: kullanıcının kendi bölümü
        Assert.True(sartlar.Ozel(Fakulte, Bilgisayar, "GerekenAkts"));
        Assert.False(sartlar.Ozel(Fakulte, Elektrik, "GerekenAkts", "GnoAltSiniri"));
        Assert.True(sartlar.SayfaOzel("GnoAltSiniri"));
        // Satır etiketi yalnızca kullanıcının kendi bölümünden olmayan kayıtlarda (kendi bölümünde not bir kez gösterir).
        Assert.False(sartlar.OzelKayit(Fakulte, Bilgisayar, "GerekenAkts"));
        Assert.False(sartlar.OzelKayit(Fakulte, Elektrik, "GerekenAkts"));
        Assert.False(durum.VarsayilanaDusuldu);
    }

    [Fact]
    public async Task Baska_bolumun_degeri_satir_etiketi_alir()
    {
        var o = new Ortam();
        o.Kimlik.Ayarla(Fakulte, Elektrik, ("GerekenAkts", "200"));
        var sartlar = KayitBazli(o, new BolumSartDurumu(), kullaniciBolum: Bilgisayar);

        await sartlar.YukleAsync([(Fakulte, Elektrik)]);

        Assert.True(sartlar.OzelKayit(Fakulte, Elektrik, "GerekenAkts"));
        Assert.False(sartlar.SayfaOzel("GerekenAkts"));
    }

    [Fact]
    public async Task Ulasilamayan_bolum_varsayilana_duser_ve_durum_isaretlenir()
    {
        var o = new Ortam();
        o.Kimlik.Ulasilamaz = true;
        var durum = new BolumSartDurumu();
        var sartlar = KayitBazli(o, durum);

        await sartlar.YukleAsync([(Fakulte, Bilgisayar)]);

        Assert.Equal(240, sartlar.Icin(Fakulte, Bilgisayar).GerekenAkts);
        Assert.True(durum.VarsayilanaDusuldu);
        Assert.False(sartlar.Ozel(Fakulte, Bilgisayar, "GerekenAkts"));
    }

    [Fact]
    public async Task Okuma_kapaliyken_yukleme_hicbir_sey_yapmaz()
    {
        var o = new Ortam(etkin: false);
        var durum = new BolumSartDurumu();
        var sartlar = KayitBazli(o, durum);

        await sartlar.YukleAsync([(Fakulte, Bilgisayar)]);

        Assert.Empty(o.Kimlik.Istekler);
        Assert.False(durum.VarsayilanaDusuldu);
        Assert.Equal(240, sartlar.Sayfa.GerekenAkts);
    }

    // ---------- R20b: Mock modunda okuma ve ayarlanabilir önbellek ----------

    private static IConfiguration Ayar(params (string Anahtar, string? Deger)[] degerler) =>
        new ConfigurationBuilder().AddInMemoryCollection(degerler.Select(d => new KeyValuePair<string, string?>(d.Anahtar, d.Deger))).Build();

    private static IConfiguration KimlikAyari(string mod, string? secret, string? onbellek = null) => Ayar(
        ("VeriKaynagi:Mod", mod), ("Kimlik:Authority", "https://localhost:5001"), ("Kimlik:ClientId", Uygulama),
        ("Kimlik:ClientSecret", secret), (BolumSartAyarlari.OnbellekAyari, onbellek));

    [Theory]
    [InlineData("Mock")]
    [InlineData("Api")]
    [InlineData("Melez")]
    public void Okuma_veri_kaynagi_modundan_bagimsiz_secret_varsa_etkindir(string mod)
    {
        Assert.True(BolumSartAyarlari.Oku(KimlikAyari(mod, "test-secret")).Etkin);
    }

    [Theory]
    [InlineData("Mock", null)]
    [InlineData("Mock", "")]
    [InlineData("Api", null)]
    public void Secret_yoksa_okuma_etkin_degildir(string mod, string? secret)
    {
        Assert.False(BolumSartAyarlari.Oku(KimlikAyari(mod, secret)).Etkin);
    }

    [Fact]
    public async Task Mock_modundaki_kayitlar_da_kendi_bolumunun_degeriyle_degerlendirilir()
    {
        // Mock modunun kendi ayarı etkin okuma ayarını kapatmaz; kayıt bazında uygulama aynıdır.
        var ayarlar = BolumSartAyarlari.Oku(KimlikAyari("Mock", "test-secret"));
        var o = new Ortam();
        o.Kimlik.Ayarla(Fakulte, Bilgisayar, ("GerekenAkts", "200"));
        var sartlar = KayitBazli(o, new BolumSartDurumu());

        await sartlar.YukleAsync([(Fakulte, Bilgisayar), (Fakulte, Elektrik)]);

        Assert.True(ayarlar.Etkin);
        Assert.Equal(200, sartlar.Icin(Fakulte, Bilgisayar).GerekenAkts);
        Assert.Equal(240, sartlar.Icin(Fakulte, Elektrik).GerekenAkts);
    }

    [Fact]
    public void Onbellek_suresi_ayar_yoksa_bes_dakikadir()
    {
        Assert.Equal(TimeSpan.FromMinutes(5), BolumSartAyarlari.Oku(KimlikAyari("Mock", "s")).OnbellekSuresi);
        Assert.Equal(TimeSpan.FromMinutes(5), BolumSartAyarlari.Oku(KimlikAyari("Mock", "s", onbellek: "")).OnbellekSuresi);
    }

    [Theory]
    [InlineData("00:00:15", 15)]
    [InlineData("00:01:00", 60)]
    [InlineData("00:10:00", 600)]
    public void Onbellek_suresi_ayardan_okunur(string deger, int saniye)
    {
        Assert.Equal(TimeSpan.FromSeconds(saniye), BolumSartAyarlari.Oku(KimlikAyari("Mock", "s", deger)).OnbellekSuresi);
    }

    [Theory]
    [InlineData("0")]
    [InlineData("00:00:00")]
    [InlineData("-00:00:05")]
    [InlineData("on beş saniye")]
    public void Gecersiz_onbellek_suresi_anlasilir_hatayla_reddedilir(string deger)
    {
        var hata = Assert.Throws<InvalidOperationException>(() => BolumSartAyarlari.Oku(KimlikAyari("Mock", "s", deger)));
        Assert.Contains(BolumSartAyarlari.OnbellekAyari, hata.Message);
        Assert.Contains("sıfırdan büyük", hata.Message);
    }

    [Fact]
    public async Task Depo_onbellegi_ayarlanan_sureden_sonra_yeniler()
    {
        var o = new Ortam(onbellek: TimeSpan.FromSeconds(15));
        o.Kimlik.Ayarla(Fakulte, Bilgisayar, ("GerekenAkts", "200"));

        await o.Depo.AlAsync(Fakulte, Bilgisayar);
        o.Saat.Simdi += TimeSpan.FromSeconds(14);
        await o.Depo.AlAsync(Fakulte, Bilgisayar);
        Assert.Equal(1, o.Kimlik.OkumaSayisi);

        o.Kimlik.Ayarla(Fakulte, Bilgisayar, ("GerekenAkts", "210"));
        o.Saat.Simdi += TimeSpan.FromSeconds(2);
        var yeni = await o.Depo.AlAsync(Fakulte, Bilgisayar);

        Assert.Equal(2, o.Kimlik.OkumaSayisi);
        Assert.Equal("210", yeni.Degerler["GerekenAkts"]);
    }

    [Theory]
    [InlineData(300, 30)]   // varsayılan 5 dk: 30 sn
    [InlineData(30, 30)]
    [InlineData(15, 15)]    // önbellek süresinden uzun olamaz
    [InlineData(5, 5)]
    public async Task Ulasilamayan_okuma_en_cok_otuz_saniye_ve_onbellek_suresinden_uzun_saklanmaz(int onbellekSaniye, int beklenenSaniye)
    {
        var o = new Ortam(onbellek: TimeSpan.FromSeconds(onbellekSaniye));
        o.Kimlik.Ulasilamaz = true;
        Assert.Equal(TimeSpan.FromSeconds(beklenenSaniye), o.Depo.UlasilamadiSaklama);

        await o.Depo.AlAsync(Fakulte, Bilgisayar);
        var istek = o.Kimlik.Istekler.Count;
        o.Saat.Simdi += TimeSpan.FromSeconds(beklenenSaniye - 1);
        await o.Depo.AlAsync(Fakulte, Bilgisayar);
        Assert.Equal(istek, o.Kimlik.Istekler.Count); // süre dolmadan yeniden denenmez

        o.Saat.Simdi += TimeSpan.FromSeconds(2);
        await o.Depo.AlAsync(Fakulte, Bilgisayar);
        Assert.True(o.Kimlik.Istekler.Count > istek); // süre dolunca yeniden denenir
    }
}
