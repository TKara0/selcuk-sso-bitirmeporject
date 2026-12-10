using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Selcuk.Otomasyon.TestOrtak;

namespace Selcuk.Otomasyon.Ortak.Tests;

/// <summary>
/// R25: TekSifre uyum modunda kimlik sunucusu http://localhost:5000'de çalışır; otomasyonun ortamı Development ise bölüm
/// şartları bu loopback http adresten okunur. Loopback olmayan http ve Development dışı ortam okumayı açmaz (ağ yok;
/// sahte işleyici).
/// </summary>
public sealed class YerelHttpSartTests
{
    private const string Fakulte = "Teknoloji Fakültesi";
    private const string Bilgisayar = "Bilgisayar Mühendisliği";
    private const string Uygulama = "mezuniyet-otomasyonu";

    private static IConfiguration Ayar(string authority) => new ConfigurationBuilder().AddInMemoryCollection(
        new Dictionary<string, string?>
        {
            ["Kimlik:Authority"] = authority,
            ["Kimlik:ClientId"] = Uygulama,
            ["Kimlik:ClientSecret"] = "test-secret",
        }).Build();

    [Theory]
    [InlineData("http://localhost:5000", "http://localhost:5000/")]
    [InlineData("http://127.0.0.1:5000", "http://127.0.0.1:5000/")]
    [InlineData("http://[::1]:5000", "http://[::1]:5000/")]
    public async Task Loopback_http_Authorityde_Developmentta_sartlar_okunur(string authority, string kok)
    {
        var ayarlar = BolumSartAyarlari.Oku(Ayar(authority), "Development");
        Assert.True(ayarlar.Etkin);
        Assert.Equal(new Uri(kok), ayarlar.Kimlik);

        var kimlik = new SahteBolumSartlari();
        kimlik.Ayarla(Fakulte, Bilgisayar, ("GerekenAkts", "200"));
        var services = new ServiceCollection();
        services.AddHttpClient(BolumSartAyarlari.HttpIstemciAdi).ConfigurePrimaryHttpMessageHandler(() => kimlik);
        var depo = new BolumSartDeposu(ayarlar, services.BuildServiceProvider().GetRequiredService<IHttpClientFactory>(),
            TimeProvider.System, NullLogger<BolumSartDeposu>.Instance);

        var sonuc = await depo.AlAsync(Fakulte, Bilgisayar);

        Assert.True(sonuc.Alindi);
        Assert.Equal("200", sonuc.Degerler["GerekenAkts"]);
        Assert.Equal(1, kimlik.TokenSayisi);
        Assert.Equal(1, kimlik.OkumaSayisi);
    }

    [Theory]
    [InlineData("http://kimlik.test.local:5000", "Development")]
    [InlineData("http://10.0.0.5:5000", "Development")]
    [InlineData("http://localhost:5000", "Production")]
    [InlineData("http://localhost:5000", "Testing")]
    [InlineData("http://localhost:5000", null)]
    public void Loopback_olmayan_http_veya_Development_disi_ortamda_okuma_kapalidir(string authority, string? ortam)
    {
        var ayarlar = BolumSartAyarlari.Oku(Ayar(authority), ortam);

        Assert.False(ayarlar.Etkin);
        Assert.Null(ayarlar.Kimlik);
    }

    [Theory]
    [InlineData("Development")]
    [InlineData("Production")]
    public void Https_Authorityde_okuma_ortamdan_bagimsiz_aciktir(string ortam)
    {
        Assert.True(BolumSartAyarlari.Oku(Ayar("https://localhost:5001"), ortam).Etkin);
    }
}
