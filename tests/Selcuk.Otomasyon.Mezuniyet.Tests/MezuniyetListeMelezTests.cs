using Selcuk.Otomasyon.Ortak;
using Selcuk.Otomasyon.TestOrtak;
using Selcuk.TestYardimcilari;

namespace Selcuk.Otomasyon.Mezuniyet.Tests;

/// <summary>Komisyon, bölüm sekreteri ve fakülte sekreteri listeleri "Melez" modda (sahte fakülte API'si).</summary>
public sealed class MezuniyetListeMelezTests : IDisposable
{
    private readonly SahteFakulteApi _api = new() { EkOgrenciler = true };
    private readonly MelezFabrika<Program> _fabrika;

    public MezuniyetListeMelezTests() => _fabrika = new MelezFabrika<Program>(_api);

    public void Dispose() => _fabrika.Dispose();

    private HttpClient Komisyon(string bolum = OtomasyonFactory.Bilgisayar) =>
        _fabrika.Kurumsal("ekaraca", "akademisyen,mezuniyet_komisyonu", eposta: SahteFakulteApi.Karaca, bolum: bolum);

    private static Task<string> Html(HttpClient client, string sayfa) => MelezFabrika<Program>.HtmlAsync(client, sayfa);

    private static IReadOnlyList<string> Kayitlar(string html) => OtomasyonFactory.Kayitlar(html, "mezuniyet");

    private static string Satir(string html, string id) =>
        System.Text.RegularExpressions.Regex.Match(html, $"<tr data-mezuniyet=\"{id}\">[\\s\\S]*?</tr>").Value;

    [Fact]
    public async Task Komisyon_bolumun_mezuniyet_asamasindaki_veya_mezun_olabilir_ogrencilerini_goruyor()
    {
        var html = await Html(Komisyon(), "/Komisyon/Adaylar");

        // Aday 4. sınıf ve üstü; 3. ve 1. sınıf öğrenciler aday değil.
        Assert.Equal(["203011001", SahteFakulteApi.Ogrenci1, "240000011", "240000012"], Kayitlar(html));
        // AKTS ve GNO API'den; eksik ders ve staj örnek veriden, örnek kaydı olmayanda "bilgi yok".
        Assert.Contains("240 / 240", Satir(html, "203011001"));
        Assert.Contains("bilgi yok", Satir(html, SahteFakulteApi.Ogrenci1));
        Assert.Contains("3,40", Satir(html, SahteFakulteApi.Ogrenci1));
        Assert.Contains("232 / 240", Satir(html, "240000011"));
        Assert.Contains("Henüz mezun olamaz", Satir(html, "240000011"));
        Assert.Contains("Adaylar, AKTS ve GNO: fakülte API'si", html);
        Assert.Contains("data-ozet=\"aday\">4<", html);
        Assert.DoesNotContain(_api.Yollar, y => y.Contains(SahteFakulteApi.Elektrikci));
        Assert.Equal(["ayarlar", "birim/033001/danismanlar", $"danisman/{SahteFakulteApi.Karaca}",
            $"danisman/{SahteFakulteApi.Arastirmaci}"], _api.Yollar);

        var eem = await Html(Komisyon(OtomasyonFactory.ElektrikElektronik), "/Komisyon/Adaylar");
        Assert.Equal([SahteFakulteApi.EemOgrenci], Kayitlar(eem));
    }

    [Fact]
    public async Task Bolum_sekreteri_yalnizca_mezun_olabilir_adaylari_dekanliga_listeliyor()
    {
        var html = await Html(_fabrika.Kurumsal("usekreter", "personel,bolum_sekreteri", eposta: "usekreter@selcuk.edu.tr"), "/Sekreter/DekanlikListesi");

        var kayitlar = Kayitlar(html);
        Assert.Equal([SahteFakulteApi.Ogrenci1, "240000012"], kayitlar.Take(2));
        Assert.DoesNotContain("240000011", kayitlar);
        Assert.Contains("Gönderilecek adaylar, AKTS ve GNO: fakülte API'si", html);
    }

    [Fact]
    public async Task Fakulte_sekreteri_fakultenin_butun_bolumlerini_gruplu_goruyor()
    {
        var html = await Html(_fabrika.Kurumsal("ufsek", "personel,fakulte_sekreteri", eposta: "ufsek@selcuk.edu.tr", bolum: null),
            "/Fakulte/GelenListeler");

        Assert.Equal([SahteFakulteApi.Ogrenci1, "240000012", SahteFakulteApi.EemOgrenci], Kayitlar(html));
        Assert.Contains(">Bilgisayar Mühendisliği</h2>", html);
        Assert.Contains(">Elektrik-Elektronik Mühendisliği</h2>", html);
        Assert.Contains("data-ozet=\"bolum\">2<", html);
        Assert.Contains("data-kaynak=\"fakulte\"", html);

        // Başka fakültenin sekreteri bu öğrencileri görmez.
        var baska = _fabrika.Istemci("muh", bolum: null, fakulte: "Mühendislik Fakültesi", roller: ["personel", "fakulte_sekreteri"]);
        baska.DefaultRequestHeaders.Add(OtomasyonFactory.PersonelEpostaBasligi, "umuh@selcuk.edu.tr");
        Assert.Empty(Kayitlar(await Html(baska, "/Fakulte/GelenListeler")));
    }

    [Fact]
    public async Task Uygunluk_APIdeki_AKTS_ve_GNOnun_bolum_sartlariyla_karsilastirilmasi()
    {
        // Ek veri kapalıyken Elektrik öğrencisinin GNO'su (2,80) yeterli, AKTS'si (180) eksik: mezun olamaz.
        _api.EkOgrenciler = false;
        var html = await Html(Komisyon(OtomasyonFactory.ElektrikElektronik), "/Komisyon/Adaylar");

        var satir = Satir(html, SahteFakulteApi.EemOgrenci);
        Assert.Contains("<li>AKTS: 180 / 240</li>", satir);
        Assert.Contains("<li>GNO: 2,80</li>", satir);
        Assert.Contains("Henüz mezun olamaz", satir);
        Assert.Contains("data-ozet=\"uygun\">0<", html);

        var dekanlik = await Html(_fabrika.Kurumsal("usekreter", "personel,bolum_sekreteri", eposta: "usekreter@selcuk.edu.tr",
            bolum: OtomasyonFactory.ElektrikElektronik), "/Sekreter/DekanlikListesi");
        Assert.DoesNotContain(SahteFakulteApi.EemOgrenci, Kayitlar(dekanlik));
    }

    [Fact]
    public async Task API_kapaliyken_not_ve_200_yerel_hesapta_istek_yok()
    {
        _api.Kes("500");
        var html = await Html(Komisyon(), "/Komisyon/Adaylar");
        Assert.Contains(FakulteVeriBildirimi.UlasilamiyorMetni, html);
        Assert.Contains("M27-02", Kayitlar(html));

        var once = _api.Istekler.Count;
        var yerel = _fabrika.Istemci("komisyon.test", roller: ["akademisyen", "mezuniyet_komisyonu"]);
        var eski = await Html(yerel, "/Komisyon/Adaylar");
        Assert.Contains("M27-02", Kayitlar(eski));
        Assert.DoesNotContain("data-kaynak=\"fakulte\"", eski);
        await Html(_fabrika.Istemci("fakultesekreter.test", bolum: null, roller: ["personel", "fakulte_sekreteri"]),
            "/Fakulte/GelenListeler");
        Assert.Equal(once, _api.Istekler.Count);
    }
}
