using System.Net;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Selcuk.Otomasyon.Ortak;
using Selcuk.Otomasyon.TestOrtak;

namespace Selcuk.TestYardimcilari;

/// <summary>"Melez" (veya verilen) modda bir otomasyon; fakülte API'si <see cref="SahteFakulteApi"/> (ağ yok).</summary>
public sealed class MelezFabrika<TProgram>(SahteFakulteApi api, string mod = "Melez")
    : OtomasyonFactory<TProgram>(ayarlar: new Dictionary<string, string?>
    {
        ["VeriKaynagi:Mod"] = mod,
        ["FakulteApi:Adres"] = SahteFakulteApi.Kok,
        ["FakulteApi:ZamanAsimi"] = "00:00:00.5",
    })
    where TProgram : class
{
    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        base.ConfigureWebHost(builder);
        builder.ConfigureTestServices(services => services.AddHttpClient(FakulteApiIstemcisi.HttpIstemciAdi)
            .ConfigurePrimaryHttpMessageHandler(() => api));
    }

    /// <summary>personel_eposta veya öğrenci numarası claim'i olan (kurumsal) kullanıcı.</summary>
    public HttpClient Kurumsal(string kullaniciAdi, string roller, string? eposta = null, string? ogrenciNo = null,
        string? bolum = OtomasyonFactory.Bilgisayar)
    {
        var client = Istemci(kullaniciAdi, bolum, OtomasyonFactory.Teknoloji, roller.Split(','));
        if (eposta is not null)
        {
            client.DefaultRequestHeaders.Add(OtomasyonFactory.PersonelEpostaBasligi, eposta);
        }

        if (ogrenciNo is not null)
        {
            client.DefaultRequestHeaders.Add(OtomasyonFactory.OgrenciNoBasligi, ogrenciNo);
        }

        return client;
    }

    public static async Task<string> HtmlAsync(HttpClient client, string sayfa)
    {
        var yanit = await client.GetAsync(sayfa);
        Assert.Equal(HttpStatusCode.OK, yanit.StatusCode);
        return await OtomasyonFactory.MetinAsync(yanit);
    }
}
