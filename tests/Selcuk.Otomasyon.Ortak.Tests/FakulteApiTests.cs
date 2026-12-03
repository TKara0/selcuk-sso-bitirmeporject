using System.Security.Claims;
using Microsoft.AspNetCore.Authentication.OpenIdConnect;
using Microsoft.AspNetCore.Authentication.OAuth.Claims;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using Selcuk.Istemci.Ortak;
using Selcuk.TestYardimcilari;

namespace Selcuk.Otomasyon.Ortak.Tests;

/// <summary>Fakülte API istemcisi (sahte handler), ayarları, "Melez" mod kuralları ve kurumsal kimlik claim'leri.</summary>
public sealed class FakulteApiTests : IDisposable
{
    private readonly SahteFakulteApi _api = new();
    private readonly List<ServiceProvider> _saglayicilar = [];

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
        services.AddLogging();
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
            Assert.Equal(3, (await istemci.GetDanismanOgrencileriAsync("7121")).Veri!.Ogrenciler.Count);
            Assert.Equal(3, (await istemci.GetBirimlerAsync()).Veri!.Count);
            Assert.Equal(3, (await istemci.GetBirimPersoneliAsync("033001")).Veri!.Personel!.Count);
        }

        Assert.Equal([$"ogrenci/{SahteFakulteApi.Ogrenci1}", "danisman/7121/ogrenciler", "birimler", "birim/033001/personel"],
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
        Assert.Equal(FakulteDurumu.Yok, (await istemci.GetDanismanOgrencileriAsync("7121?x=1")).Durum);
        Assert.Single(_api.Istekler);
    }

    [Theory]
    [InlineData("500")]
    [InlineData("yonlendirme")]
    [InlineData("bozuk")]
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

        Assert.Equal(FakulteDurumu.Ulasilamiyor, (await istemci.GetBirimlerAsync()).Durum);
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
        Assert.Null(yerel.Sicil);
        Assert.Null(yerel.OgrenciNo);

        var personel = KullaniciKapsami.Oku(Kullanici(new Claim("sicil", "7121")));
        Assert.Equal(("7121", (string?)null), (personel.Sicil, personel.OgrenciNo));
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
    }

    [Fact]
    public void Fakulte_bolum_ve_unvan_kurallari()
    {
        Assert.Equal("Bilgisayar Mühendisliği", Selcuk.FakulteKurallari.BolumAdi(" Bilgisayar Mühendisliği Bölümü "));
        Assert.Null(Selcuk.FakulteKurallari.BirimdenBolum("Teknoloji Fakültesi Dekanlığı"));
        Assert.True(Selcuk.FakulteKurallari.AkademikMi("Dr. Öğr. Üyesi"));
        Assert.False(Selcuk.FakulteKurallari.AkademikMi("Memur"));
    }
}
