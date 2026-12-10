using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;

namespace Selcuk.Istemci.Ortak.Tests;

/// <summary>
/// R25: kimlik sunucusu TekSifre uyum modunda http://localhost:5000'de çalışırken "Uygulamalarım" bağlantısı yalnızca
/// loopback http Authority'de ve uygulamanın kendi ortamı Development iken üretilir; loopback olmayan http her yerde
/// reddedilir, Development dışında eski kural (https veya http://127.0.0.1) aynen sürer.
/// </summary>
public sealed class YerelHttpAdresiTests
{
    [Theory]
    [InlineData("http://localhost:5000")]
    [InlineData("http://127.0.0.1:5000")]
    [InlineData("http://[::1]:5000")]
    [InlineData("http://LOCALHOST:5000/yol")]
    public void Loopback_http_Developmentta_kabul_edilir(string adres)
    {
        Assert.True(YerelHttpAdresi.LoopbackMi(adres));
        Assert.True(YerelHttpAdresi.GelistirmedeKabulMu(adres, "Development"));
    }

    [Theory]
    [InlineData("http://kimlik.test.local:5000")]
    [InlineData("http://10.0.0.5:5000")]
    [InlineData("http://localhost.kimlik.test.local:5000")]
    [InlineData("http://kisi:parola@localhost:5000")]
    [InlineData("https://localhost:5001")]
    [InlineData("ftp://localhost:5000")]
    [InlineData("")]
    [InlineData(null)]
    public void Loopback_http_olmayan_adres_her_ortamda_reddedilir(string? adres)
    {
        Assert.False(YerelHttpAdresi.LoopbackMi(adres));
        Assert.False(YerelHttpAdresi.GelistirmedeKabulMu(adres, "Development"));
    }

    [Theory]
    [InlineData("Production")]
    [InlineData("Staging")]
    [InlineData("Testing")]
    [InlineData("")]
    [InlineData(null)]
    public void Development_disindaki_ortamda_loopback_http_reddedilir(string? ortam)
    {
        Assert.False(YerelHttpAdresi.GelistirmedeKabulMu("http://localhost:5000", ortam));
    }

    [Theory]
    [InlineData("Development", "http://localhost:5000", "http://localhost:5000/")]
    [InlineData("Development", "http://[::1]:5000", "http://[::1]:5000/")]
    [InlineData("Development", "http://kimlik.test.local:5000", null)]
    [InlineData("Production", "http://localhost:5000", null)]
    [InlineData("Testing", "http://localhost:5000", null)]
    [InlineData("Production", "https://localhost:5001", "https://localhost:5001/")]
    [InlineData("Production", "http://127.0.0.1:5001", "http://127.0.0.1:5001/")]
    public void Uyum_modunda_Uygulamalarim_baglantisi_uretilir_baska_durumda_kural_aynidir(
        string ortam, string authority, string? beklenen)
    {
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Kimlik:ClientId"] = "test-istemci",
            ["Kimlik:Authority"] = authority,
        }).Build();
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton<IConfiguration>(configuration);
        services.AddSingleton<IHostEnvironment>(new Ortam(ortam));
        services.AddSelcukSSO(configuration);
        using var servisler = services.BuildServiceProvider();

        Assert.Equal(beklenen, servisler.GetRequiredService<KimlikSunucusuBilgisi>().Adres);
        Assert.Equal(beklenen, KimlikSunucusuBilgisi.Koku(authority, ortam));
    }

    [Fact]
    public void Ortamsiz_eski_kural_degismez()
    {
        Assert.Null(KimlikSunucusuBilgisi.Koku("http://localhost:5000"));
        Assert.Equal("http://127.0.0.1:5000/", KimlikSunucusuBilgisi.Koku("http://127.0.0.1:5000"));
    }

    private sealed class Ortam(string ad) : IHostEnvironment
    {
        public string EnvironmentName { get; set; } = ad;

        public string ApplicationName { get; set; } = "test";

        public string ContentRootPath { get; set; } = AppContext.BaseDirectory;

        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }
}
