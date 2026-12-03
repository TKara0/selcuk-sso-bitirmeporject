using System.Net;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.Tokens;
using OpenIddict.Abstractions;
using Selcuk.Identity.Data;
using Selcuk.Identity.Kurumsal;

namespace Selcuk.Identity.Tests;

/// <summary>
/// Gösterim hesabı ekaraca: appsettings.Development.json'daki gerçek EkRoller eşlemesiyle (sahte API, ağ yok) rolleri ve
/// Uygulamalarım kartları.
/// </summary>
public sealed class KurumsalKartTests
{
    [Fact]
    public async Task Ekaraca_gelistirme_eslemesiyle_Mezuniyet_kartini_goruyor()
    {
        var kok = new DirectoryInfo(AppContext.BaseDirectory);
        while (!File.Exists(Path.Combine(kok.FullName, "SelcukSSO.sln")))
        {
            kok = kok.Parent!;
        }

        var gelistirme = new ConfigurationBuilder()
            .AddJsonFile(Path.Combine(kok.FullName, "src", "Selcuk.Identity", "appsettings.Development.json")).Build();
        var ayarlar = gelistirme.GetSection("KurumsalHesap:EkRoller").AsEnumerable()
            .Where(a => a.Value is not null).ToDictionary(a => a.Key, a => a.Value);
        ayarlar["KurumsalHesap:Mod"] = "TestApi";
        ayarlar["KurumsalHesap:ApiAdresi"] = SahteKurumsalApi.Kok;

        var api = new SahteKurumsalApi();
        using var factory = new SelcukIdentityFactory(
            services => services.AddHttpClient(KurumsalApiIstemcisi.HttpIstemciAdi).ConfigurePrimaryHttpMessageHandler(() => api),
            ayarlar);

        // Demo uygulamalar ve on bir otomasyon (Tek Kapı yalnızca izinli kullanıcı adlarına açıktır, kaydedilmez).
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var yonetici = scope.ServiceProvider.GetRequiredService<IOpenIddictApplicationManager>();
            foreach (var tanim in new Func<string, OpenIddictApplicationDescriptor>[]
            {
                Istemciler.DemoObis, Istemciler.DemoYemekhane, Istemciler.StajOtomasyonu, Istemciler.IntibakOtomasyonu,
                Istemciler.MezuniyetOtomasyonu, Istemciler.CapYandalOtomasyonu, Istemciler.EtikKurulOtomasyonu,
                Istemciler.BolumKurulOtomasyonu, Istemciler.LisansProjeleriOtomasyonu, Istemciler.DanismanlikOtomasyonu,
                Istemciler.IskurOtomasyonu, Istemciler.MudekOtomasyonu, Istemciler.SinavAnaliziOtomasyonu,
            })
            {
                await yonetici.CreateAsync(tanim(Base64UrlEncoder.Encode(RandomNumberGenerator.GetBytes(32))));
            }
        }

        var client = factory.HttpsIstemcisi();
        var giris = await SelcukIdentityFactory.GirisYapAsync(client, "ekaraca@selcuk.edu.tr", api.Sifre);
        Assert.Equal(HttpStatusCode.Redirect, giris.StatusCode);

        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            var roller = await userManager.GetRolesAsync((await userManager.FindByNameAsync("ekaraca"))!);
            Assert.Equal(
                new[] { Roller.Akademisyen, Roller.Danisman, Roller.BolumBaskani, Roller.BolumKuruluUyesi, Roller.MezuniyetKomisyonu }
                    .Order(StringComparer.Ordinal),
                roller.Order(StringComparer.Ordinal));
        }

        var html = WebUtility.HtmlDecode(await client.GetStringAsync("/"));
        Assert.Contains("Mezuniyet Otomasyonu", html);
        Assert.DoesNotContain("İŞKUR Otomasyonu", html);
        // Mezuniyet ile 12 kart: İŞKUR (iskur_sorumlusu/öğrenci) dışındaki bütün demo ve otomasyonlar.
        Assert.Equal(12, Regex.Count(html, "class=\"uygulama-simge[ \"]"));
    }
}
