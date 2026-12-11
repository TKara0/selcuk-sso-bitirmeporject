using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using Selcuk.TestYardimcilari;

namespace Selcuk.Otomasyon.Ortak.Tests;

/// <summary>Bölüm ve fakülte yardımcıları: birleştirme, tekilleştirme, kapsam, önbellek, hata. Ağ yok.</summary>
public sealed class FakulteYardimciTests : IDisposable
{
    private const string Bilgisayar = "Bilgisayar Mühendisliği";
    private const string Teknoloji = "Teknoloji Fakültesi";

    private readonly SahteFakulteApi _api = new() { EkOgrenciler = true };
    private readonly ServiceProvider _servisler;

    public FakulteYardimciTests()
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton<IConfiguration>(new ConfigurationBuilder()
            .AddInMemoryCollection([KeyValuePair.Create("FakulteApi:Adres", (string?)SahteFakulteApi.Kok)]).Build());
        services.AddSingleton<IHostEnvironment>(new Ortam());
        services.AddFakulteApi();
        services.AddHttpClient(FakulteApiIstemcisi.HttpIstemciAdi).ConfigurePrimaryHttpMessageHandler(() => _api);
        _servisler = services.BuildServiceProvider();
    }

    private sealed class Ortam : IHostEnvironment
    {
        public string EnvironmentName { get; set; } = "Testing";
        public string ApplicationName { get; set; } = "test";
        public string ContentRootPath { get; set; } = AppContext.BaseDirectory;
        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }

    private FakulteApiIstemcisi Istemci => _servisler.GetRequiredService<FakulteApiIstemcisi>();

    public void Dispose() => _servisler.Dispose();

    [Fact]
    public async Task Bolum_ogrencileri_birlestiriliyor_numaraya_gore_tekil_ve_danismanli()
    {
        var sonuc = await Istemci.GetBolumOgrencileriAsync(Bilgisayar, Teknoloji);

        Assert.Equal(FakulteDurumu.Var, sonuc.Durum);
        var numaralar = sonuc.Veri!.Select(o => o.OgrenciNo).ToList();
        // 240000001 iki danışmanın listesinde de var, bir kez döner.
        Assert.Equal(["203011001", "240000001", "240000002", "240000011", "240000012", "260000003"], numaralar);
        var ilk = sonuc.Veri!.Single(o => o.OgrenciNo == "240000001");
        Assert.Equal((SahteFakulteApi.Karaca, "Doç. Dr. Ecrin Karaca"), (ilk.DanismanEposta, ilk.Danisman));
        Assert.Equal(SahteFakulteApi.Arastirmaci, sonuc.Veri!.Single(o => o.OgrenciNo == "240000011").DanismanEposta);
        Assert.Equal("Uydurma Öğrenci Bir", ilk.AdSoyad);
        Assert.DoesNotContain(SahteFakulteApi.EemOgrenci, numaralar);
        Assert.Equal(["ayarlar", "birim/033001/danismanlar", $"danisman/{SahteFakulteApi.Karaca}",
            $"danisman/{SahteFakulteApi.Arastirmaci}"], _api.Yollar);
    }

    [Fact]
    public async Task Fakulte_ogrencileri_butun_birimlerden_ve_tekrar_istek_atilmiyor()
    {
        await Istemci.GetBolumOgrencileriAsync(Bilgisayar, Teknoloji);

        var fakulte = await Istemci.GetFakulteOgrencileriAsync(Teknoloji);
        Assert.Contains(fakulte.Veri!, o => o.OgrenciNo == SahteFakulteApi.EemOgrenci);
        Assert.Equal(7, fakulte.Veri!.Count);
        var istekSayisi = _api.Istekler.Count;

        await Istemci.GetFakulteOgrencileriAsync(Teknoloji);
        await Istemci.GetBolumOgrencileriAsync(Bilgisayar, Teknoloji);
        Assert.Equal(istekSayisi, _api.Istekler.Count);
        Assert.Equal(_api.Yollar.Distinct().Count(), istekSayisi);
    }

    [Fact]
    public async Task Olmayan_bolum_veya_fakulte_Yok_hata_Ulasilamiyor_ve_ilk_hatada_duruluyor()
    {
        Assert.Equal(FakulteDurumu.Yok, (await Istemci.GetBolumOgrencileriAsync("Uydurma Mühendisliği", Teknoloji)).Durum);
        Assert.Equal(FakulteDurumu.Yok, (await Istemci.GetBolumOgrencileriAsync(null, Teknoloji)).Durum);
        Assert.Equal(FakulteDurumu.Yok, (await Istemci.GetFakulteOgrencileriAsync("Mühendislik Fakültesi")).Durum);
        Assert.Equal(["ayarlar"], _api.Yollar);

        _api.Kes("500");
        var sonuc = await Istemci.GetBolumOgrencileriAsync(Bilgisayar, Teknoloji);
        Assert.Equal(FakulteDurumu.Ulasilamiyor, sonuc.Durum);
        Assert.Null(sonuc.Veri);
        Assert.Equal(2, _api.Istekler.Count); // ayarlar önbellekte; yalnızca ilk danışman listesi isteği denendi
    }

    [Fact]
    public async Task Bolum_danismanlari_eposta_ile_geliyor_baska_bolumunkiler_yok()
    {
        var sonuc = await Istemci.GetBolumDanismanlariAsync(Bilgisayar, Teknoloji);

        Assert.Equal([SahteFakulteApi.Karaca, SahteFakulteApi.Arastirmaci], sonuc.Veri!.Select(d => d.Eposta));
        Assert.Equal(["ayarlar", "birim/033001/danismanlar"], _api.Yollar);
    }
}
