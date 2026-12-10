using Microsoft.AspNetCore.Authentication.OpenIdConnect;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace Selcuk.Istemci.Ortak.Tests;

/// <summary>
/// Discovery ve JWKS için https şartı (RequireHttpsMetadata) yalnızca Authority yerel makinede http olduğunda kalkar
/// (kimlik sunucusu TekSifre uyum modunda http://localhost:5000'de çalışır); başka her Authority'de sürer ve http
/// Authority yapılandırmada reddedilir.
/// </summary>
public sealed class HttpsMetadataTests
{
    private static OpenIdConnectOptions Secenekler(string authority)
    {
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Kimlik:ClientId"] = "test-istemci",
            ["Kimlik:Authority"] = authority,
        }).Build();
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton<IConfiguration>(configuration);
        services.AddSelcukSSO(configuration);
        var servisler = services.BuildServiceProvider();
        return servisler.GetRequiredService<IOptionsMonitor<OpenIdConnectOptions>>().Get(OpenIdConnectDefaults.AuthenticationScheme);
    }

    [Theory]
    [InlineData("https://localhost:5001")]
    [InlineData("https://kimlik.example.edu.tr")]
    public void Https_Authorityde_sart_surer(string authority)
    {
        Assert.True(Secenekler(authority).RequireHttpsMetadata);
        Assert.False(SelcukSsoUzantilari.HttpLoopbackMi(authority));
    }

    [Theory]
    [InlineData("http://localhost:5000")]
    [InlineData("http://127.0.0.1:5000")]
    [InlineData("http://[::1]:5000")]
    public void Loopback_http_Authorityde_sart_kalkar(string authority)
    {
        Assert.False(Secenekler(authority).RequireHttpsMetadata);
        Assert.True(SelcukSsoUzantilari.HttpLoopbackMi(authority));
    }

    [Theory]
    [InlineData("http://kimlik.example.edu.tr")]
    [InlineData("http://10.0.0.5:5000")]
    [InlineData("http://kisi:parola@localhost:5000")]
    public void Loopback_olmayan_http_Authority_reddedilir(string authority)
    {
        Assert.False(SelcukSsoUzantilari.HttpLoopbackMi(authority));
        var hata = Assert.Throws<InvalidOperationException>(() => Secenekler(authority));
        Assert.Contains("HTTPS", hata.Message);
    }
}
