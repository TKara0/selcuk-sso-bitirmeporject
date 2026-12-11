using System.Security.Claims;
using Microsoft.AspNetCore.Authentication.OpenIdConnect;
using Microsoft.AspNetCore.Authentication.OAuth.Claims;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Selcuk.Istemci.Ortak;
using Selcuk.TestYardimcilari;

namespace Selcuk.Otomasyon.Ortak.Tests;

/// <summary>Fakülte API istemcisi (sahte handler), ayarları, "Melez" mod kuralları ve kurumsal kimlik claim'leri.</summary>
public sealed class FakulteApiTests : IDisposable
{
    private readonly SahteFakulteApi _api = new();
    private readonly List<ServiceProvider> _saglayicilar = [];
    private readonly LogToplayici _loglar = new();

    /// <summary>İstemcinin yazdığı log satırları (seviye ve biçimlenmiş metin).</summary>
    private sealed class LogToplayici : ILoggerProvider, ILogger
    {
        public System.Collections.Concurrent.ConcurrentQueue<(LogLevel Seviye, string Metin)> Satirlar { get; } = new();

        public ILogger CreateLogger(string categoryName) => this;

        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception,
            Func<TState, Exception?, string> formatter) => Satirlar.Enqueue((logLevel, formatter(state, exception)));

        public void Dispose()
        {
        }
    }

    public void Dispose() => _saglayicilar.ForEach(s => s.Dispose());

    private sealed class Ortam(string ad) : IHostEnvironment
    {
        public string EnvironmentName { get; set; } = ad;
        public string ApplicationName { get; set; } = "test";
        public string ContentRootPath { get; set; } = AppContext.BaseDirectory;
        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }

    private static IConfiguration Ayar(params (string, string?)[] degerler) =>
        new ConfigurationBuilder().AddInMemoryCollection(degerler.Select(d => KeyValuePair.Create(d.Item1, d.Item2))).Build();

    private ServiceProvider Servisler(string? adres = SahteFakulteApi.Kok, string? zamanAsimi = null)
    {
        var services = new ServiceCollection();
        services.AddLogging(l => l.AddProvider(_loglar));
        services.AddSingleton(Ayar(("FakulteApi:Adres", adres), ("FakulteApi:ZamanAsimi", zamanAsimi)));
        services.AddSingleton<IHostEnvironment>(new Ortam("Testing"));
        services.AddFakulteApi();
        services.AddHttpClient(FakulteApiIstemcisi.HttpIstemciAdi).ConfigurePrimaryHttpMessageHandler(() => _api);
        var saglayici = services.BuildServiceProvider();
        _saglayicilar.Add(saglayici);
        return saglayici;
    }

    private FakulteApiIstemcisi Istemci(string? adres = SahteFakulteApi.Kok, string? zamanAsimi = null) =>
        Servisler(adres, zamanAsimi).GetRequiredService<FakulteApiIstemcisi>();

    [Fact]
    public async Task Dort_ucu_GET_ile_okuyor_ve_ayni_veriye_ikinci_kez_gitmiyor()
    {
        var istemci = Istemci();

        for (var tur = 0; tur < 2; tur++)
        {
            Assert.Equal(3.40m, (await istemci.GetOgrenciAsync(SahteFakulteApi.Ogrenci1)).Veri!.Gano);
            Assert.Equal(3, (await istemci.GetDanismanAsync(SahteFakulteApi.Karaca)).Veri!.Ogrenciler.Count);
            Assert.Equal(2, (await istemci.GetAyarlarAsync()).Veri!.Bolumler.Count);
            Assert.Single((await istemci.GetBirimDanismanlariAsync("033001")).Veri!.Danismanlar);
        }

        Assert.Equal([$"ogrenci/{SahteFakulteApi.Ogrenci1}", $"danisman/{SahteFakulteApi.Karaca}", "ayarlar", "birim/033001/danismanlar"],
            _api.Yollar);
        Assert.All(_api.Istekler, i => Assert.Equal("GET", i.Yontem));
    }

    [Fact]
    public async Task Kayit_yok_404_Yok_doner_ve_onbellege_alinir_gecersiz_kimlik_gonderilmez()
    {
        var istemci = Istemci();

        Assert.Equal(FakulteDurumu.Yok, (await istemci.GetOgrenciAsync("999999999")).Durum);
        Assert.Equal(FakulteDurumu.Yok, (await istemci.GetOgrenciAsync("999999999")).Durum);
        Assert.Single(_api.Istekler);

        Assert.Equal(FakulteDurumu.Yok, (await istemci.GetOgrenciAsync("../health")).Durum);
        Assert.Equal(FakulteDurumu.Yok, (await istemci.GetDanismanAsync(SahteFakulteApi.Karaca + "?x=1")).Durum);
        Assert.Single(_api.Istekler);
    }

    [Fact]
    public async Task Sorgu_ucunda_404_kayit_yok_sayilir_ulasilamiyor_sayilmaz_ve_sozlesme_logu_yazilmaz()
    {
        var istemci = Istemci();

        // Danışman olmayan personel: 404 → "kayıt yok" (hata değil).
        var sonuc = await istemci.GetDanismanAsync(SahteFakulteApi.Memur);
        Assert.Equal(FakulteDurumu.Yok, sonuc.Durum);
        Assert.False(sonuc.Basarisiz);
        Assert.Equal(FakulteDurumu.Yok, (await istemci.GetBirimDanismanlariAsync("099999")).Durum);
        Assert.Equal($"danisman/{SahteFakulteApi.Memur}", _api.Yollar.First());
        Assert.DoesNotContain(_loglar.Satirlar, s => s.Metin.Contains("sözleşmesi uyuşmuyor"));
        Assert.DoesNotContain(_loglar.Satirlar, s => s.Metin.Contains("ulaşılamadı"));
    }

    [Theory]
    [InlineData("422", "HTTP 422")]
    [InlineData("yonlendirme", "HTTP 302")]
    [InlineData("bozuk", "JsonException")]
    public async Task Beklenmeyen_kod_ve_govde_sozlesme_uyusmuyor_olarak_loglanir_ulasilamiyor_sayilmaz(string tur, string ayrinti)
    {
        var istemci = Istemci();
        _api.Kes(tur);

        var sonuc = await istemci.GetDanismanAsync(SahteFakulteApi.Karaca);

        Assert.Equal(FakulteDurumu.SozlesmeUyusmuyor, sonuc.Durum);
        Assert.True(sonuc.Basarisiz);
        Assert.Null(sonuc.Veri);
        var satir = Assert.Single(_loglar.Satirlar, s => s.Metin.Contains("Fakülte API sözleşmesi uyuşmuyor"));
        Assert.Equal(LogLevel.Error, satir.Seviye);
        Assert.Contains(ayrinti, satir.Metin);
        // Log adres, e-posta veya gövde içermez.
        Assert.All(_loglar.Satirlar, s => Assert.DoesNotContain("ekaraca", s.Metin));
        Assert.DoesNotContain(_loglar.Satirlar, s => s.Metin.Contains("ulaşılamadı"));

        // Hata önbelleğe alınmaz.
        _api.Kural = null;
        Assert.Equal(FakulteDurumu.Var, (await istemci.GetDanismanAsync(SahteFakulteApi.Karaca)).Durum);
    }

    [Theory]
    [InlineData("500")]
    [InlineData("503")]
    [InlineData("baglanti")]
    [InlineData("zaman-asimi")]
    public async Task Hata_firlatmaz_Ulasilamiyor_doner_ve_hata_onbellege_alinmaz(string tur)
    {
        var istemci = Istemci(zamanAsimi: "00:00:00.3");
        _api.Kes(tur);

        var sonuc = await istemci.GetOgrenciAsync(SahteFakulteApi.Ogrenci1);

        Assert.Equal(FakulteDurumu.Ulasilamiyor, sonuc.Durum);
        Assert.Null(sonuc.Veri);
        Assert.Equal("fakulte.test.local", Assert.Single(_api.Istekler).Adres.Host);
        Assert.DoesNotContain(_loglar.Satirlar, s => s.Metin.Contains("sözleşmesi uyuşmuyor"));

        _api.Kural = null;
        Assert.Equal(FakulteDurumu.Var, (await istemci.GetOgrenciAsync(SahteFakulteApi.Ogrenci1)).Durum);
    }

    [Fact]
    public async Task Baska_sunucuya_http_adrese_ve_GET_disi_istege_izin_yok_gercek_handler_yonlendirme_izlemez()
    {
        var servisler = Servisler();
        var istemci = servisler.GetRequiredService<IHttpClientFactory>().CreateClient(FakulteApiIstemcisi.HttpIstemciAdi);

        await Assert.ThrowsAsync<HttpRequestException>(() => istemci.GetAsync("https://baska.test.local/testapi/birimler"));
        await Assert.ThrowsAsync<HttpRequestException>(() => istemci.GetAsync("http://fakulte.test.local/testapi/birimler"));
        await Assert.ThrowsAsync<HttpRequestException>(() => istemci.PostAsync("hesap/dogrula", new StringContent("{}")));
        Assert.Empty(_api.Istekler);

        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton(Ayar(("FakulteApi:Adres", SahteFakulteApi.Kok)));
        services.AddSingleton<IHostEnvironment>(new Ortam("Testing"));
        services.AddFakulteApi();
        using var gercek = services.BuildServiceProvider();
        HttpMessageHandler? handler = gercek.GetRequiredService<IHttpMessageHandlerFactory>()
            .CreateHandler(FakulteApiIstemcisi.HttpIstemciAdi);
        while (handler is DelegatingHandler ara)
        {
            handler = ara.InnerHandler;
        }

        Assert.False(Assert.IsType<SocketsHttpHandler>(handler).AllowAutoRedirect);
    }

    [Fact]
    public async Task Adres_bossa_ozellik_kapali_istek_yok()
    {
        var istemci = Istemci(adres: "");

        Assert.Equal(FakulteDurumu.Ulasilamiyor, (await istemci.GetAyarlarAsync()).Durum);
        Assert.Empty(_api.Istekler);
        Assert.False(FakulteApiAyarlari.Oku(Ayar(), new Ortam("Production")).Etkin);
    }

    [Theory]
    [InlineData("http://fakulte.test.local/testapi", null, "Development", "https")]
    [InlineData("goreli/yol", null, "Development", "https")]
    [InlineData(SahteFakulteApi.Kok, "00:00:00", "Development", "ZamanAsimi")]
    [InlineData(SahteFakulteApi.Kok, "uzun", "Development", "ZamanAsimi")]
    [InlineData(SahteFakulteApi.Kok, null, "Production", "yalnızca Development")]
    public void Gecersiz_FakulteApi_ayari_Turkce_hata_verir(string adres, string? zamanAsimi, string ortam, string beklenen)
    {
        var hata = Assert.Throws<InvalidOperationException>(() => FakulteApiAyarlari.Oku(
            Ayar(("FakulteApi:Adres", adres), ("FakulteApi:ZamanAsimi", zamanAsimi)), new Ortam(ortam)));

        Assert.StartsWith("'FakulteApi' ayarı geçersiz:", hata.Message);
        Assert.Contains(beklenen, hata.Message);
    }

    [Fact]
    public void Melez_gecerli_bir_moddur_Mock_ve_Api_degismez()
    {
        Assert.Null(new VeriKaynagiAyarlari { Mod = "Melez" }.Hata());
        Assert.True(new VeriKaynagiAyarlari { Mod = "Melez" }.MelezMi);
        Assert.False(new VeriKaynagiAyarlari { Mod = "Melez" }.ApiMi);
        Assert.NotNull(new VeriKaynagiAyarlari { Mod = "melez" }.Hata());
    }

    [Fact]
    public void Kurumsal_claimler_okunuyor_yoksa_null()
    {
        static ClaimsPrincipal Kullanici(params Claim[] claimler) => new(new ClaimsIdentity(claimler, "test"));

        var yerel = KullaniciKapsami.Oku(Kullanici(new Claim("preferred_username", "203011001")));
        Assert.Null(yerel.PersonelEposta);
        Assert.Null(yerel.OgrenciNo);

        var personel = KullaniciKapsami.Oku(Kullanici(new Claim("personel_eposta", SahteFakulteApi.Karaca)));
        Assert.Equal((SahteFakulteApi.Karaca, (string?)null), (personel.PersonelEposta, personel.OgrenciNo));
        // Fakülte API 2.1.0 öncesinden kalan sicil artık kimlik değildir: yalnızca sicili olan kullanıcı yerel sayılır.
        Assert.Null(KullaniciKapsami.Oku(Kullanici(new Claim("sicil", "7121"))).PersonelEposta);
        Assert.Equal("240000001", KullaniciKapsami.Oku(Kullanici(new Claim("ogrenci_no", "240000001"))).OgrenciNo);
    }

    [Fact]
    public void Istemci_userinfo_yanitindan_sicil_ve_ogrenci_no_claimlerini_esliyor()
    {
        var services = new ServiceCollection();
        services.AddLogging();
        var ayar = Ayar(("Kimlik:Authority", "https://localhost:5001"), ("Kimlik:ClientId", "deneme"), ("Kimlik:ClientSecret", "x"));
        services.AddSingleton(ayar);
        services.AddSelcukSSO(ayar);
        using var saglayici = services.BuildServiceProvider();

        var eslemeler = saglayici.GetRequiredService<IOptionsMonitor<OpenIdConnectOptions>>()
            .Get(OpenIdConnectDefaults.AuthenticationScheme).ClaimActions.Select((ClaimAction a) => a.ClaimType).ToList();

        Assert.Contains(KurumsalKimlik.SicilClaim, eslemeler);
        Assert.Contains(KurumsalKimlik.OgrenciNoClaim, eslemeler);
        Assert.Contains(KurumsalKimlik.PersonelEpostaClaim, eslemeler);
    }

    [Fact]
    public void Fakulte_bolum_ve_unvan_kurallari()
    {
        Assert.Equal("Bilgisayar Mühendisliği", Selcuk.FakulteKurallari.BolumAdi(" Bilgisayar Mühendisliği Bölümü "));
        Assert.Equal("Bilgisayar Mühendisliği", Selcuk.FakulteKurallari.BolumAdi("Bilgisayar Mühendisliği"));
        Assert.True(Selcuk.FakulteKurallari.AkademikMi("Dr. Öğr. Üyesi"));
        Assert.False(Selcuk.FakulteKurallari.AkademikMi("Memur"));
        // API 2.1.0 unvanı ve adı tek alanda verir; en uzun unvan ayrılır.
        Assert.Equal(("Doç. Dr.", "Ecrin Karaca"), Selcuk.FakulteKurallari.UnvanAyir("Doç. Dr. Ecrin Karaca"));
        Assert.Equal(("Dr. Öğr. Üyesi", "Ahmet Doğan"), Selcuk.FakulteKurallari.UnvanAyir(" Dr.  Öğr. Üyesi Ahmet Doğan"));
        Assert.Equal(("Öğr. Gör. Dr.", "Ayşe Kaya"), Selcuk.FakulteKurallari.UnvanAyir("Öğr. Gör. Dr. Ayşe Kaya"));
        Assert.Equal(((string?)null, "Memur Eren Kartal"), Selcuk.FakulteKurallari.UnvanAyir("Memur Eren Kartal"));
    }
}
