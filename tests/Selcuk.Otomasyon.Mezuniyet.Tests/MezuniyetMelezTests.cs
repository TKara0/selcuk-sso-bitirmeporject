using System.Net;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Selcuk.Otomasyon.Ortak;
using Selcuk.Otomasyon.TestOrtak;
using Selcuk.TestYardimcilari;

namespace Selcuk.Otomasyon.Mezuniyet.Tests;

/// <summary>"Melez" mod: yalnızca "Mezuniyet durumum"da GNO ve uygunluk sahte fakülte API'sinden. Ağa çıkılmaz.</summary>
public sealed class MezuniyetMelezTests : IDisposable
{
    private const string Sayfa = "/Ogrenci/Durumum";
    private const string KaynakNotu = "GANO ve mezuniyet uygunluğu: fakülte API'si";
    private readonly SahteFakulteApi _api = new();
    private readonly MelezFabrika _fabrika;

    public MezuniyetMelezTests() => _fabrika = new MelezFabrika(_api);

    public void Dispose() => _fabrika.Dispose();

    private sealed class MelezFabrika(SahteFakulteApi api) : OtomasyonFactory<Program>(ayarlar: new Dictionary<string, string?>
    {
        ["VeriKaynagi:Mod"] = "Melez",
        ["FakulteApi:Adres"] = SahteFakulteApi.Kok,
    })
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            base.ConfigureWebHost(builder);
            builder.ConfigureTestServices(services => services.AddHttpClient(FakulteApiIstemcisi.HttpIstemciAdi)
                .ConfigurePrimaryHttpMessageHandler(() => api));
        }
    }

    private HttpClient Ogrenci(string kullaniciAdi, bool kurumsal = true)
    {
        var client = _fabrika.Istemci(kullaniciAdi, roller: "ogrenci");
        if (kurumsal)
        {
            client.DefaultRequestHeaders.Add(OtomasyonFactory.OgrenciNoBasligi, kullaniciAdi);
        }

        return client;
    }

    private static async Task<string> Html(HttpClient client, string sayfa)
    {
        var yanit = await client.GetAsync(sayfa);
        Assert.Equal(HttpStatusCode.OK, yanit.StatusCode);
        return await OtomasyonFactory.MetinAsync(yanit);
    }

    [Fact]
    public async Task Kurumsal_ogrencide_GNO_ve_uygunluk_APIden_AKTS_ornek_veride_kayit_yok()
    {
        var html = await Html(Ogrenci(SahteFakulteApi.Ogrenci1), Sayfa);

        Assert.Contains("<dd data-fakulte=\"gno\">3,40</dd>", html);
        Assert.Contains("Mezun olabilir", html);
        Assert.Contains(KaynakNotu, html);
        Assert.Contains("AKTS ve zorunlu ders ayrıntısı: Kayıt yok.", html);
        Assert.Contains("Veri: fakülte API + örnek veri", html);
        Assert.Equal([$"ogrenci/{SahteFakulteApi.Ogrenci1}"], _api.Yollar);
    }

    [Fact]
    public async Task Ornek_kaydi_olan_ogrencide_GNO_APIden_AKTS_ornek_veriden()
    {
        // 203011001'in örnek kaydında GNO 3,12 ve 242 AKTS; sahte API 1,50 ve "mezun olamaz" veriyor.
        var html = await Html(Ogrenci("203011001"), Sayfa);

        Assert.Contains("<dd data-fakulte=\"gno\">1,50</dd>", html);
        Assert.Contains("Henüz mezun olamaz", html);
        Assert.Contains("242 / 240", html);
        Assert.Contains("1,50", html);
        Assert.DoesNotContain("3,12", html);
        Assert.Contains(KaynakNotu, html);
    }

    [Fact]
    public async Task Kayit_yoksa_Kayit_yok_API_kapaliyken_not_ve_ornek_veri()
    {
        var yok = await Html(Ogrenci("999999999"), Sayfa);
        Assert.Contains("data-fakulte=\"kayit-yok\">Kayıt yok.", yok);
        Assert.DoesNotContain(KaynakNotu, yok);

        _api.Kes("500");
        var kesik = await Html(Ogrenci("203011001"), Sayfa);
        Assert.Contains(FakulteVeriBildirimi.UlasilamiyorMetni, kesik);
        Assert.Contains("3,12", kesik);
        Assert.Contains("242 / 240", kesik);
        Assert.DoesNotContain(KaynakNotu, kesik);
    }

    [Fact]
    public async Task Yerel_ogrenci_ve_diger_ekranlar_APIye_gitmiyor()
    {
        var yerel = await Html(Ogrenci("203011001", kurumsal: false), Sayfa);
        Assert.Contains("3,12", yerel);
        Assert.DoesNotContain("data-kaynak=\"fakulte\"", yerel);

        var kurumsal = Ogrenci(SahteFakulteApi.Ogrenci1);
        await Html(kurumsal, "/Ogrenci/Basvuru");
        await Html(kurumsal, "/Ogrenci/IlisikKesme");
        Assert.Empty(_api.Istekler);
    }
}
