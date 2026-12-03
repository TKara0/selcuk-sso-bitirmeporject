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
        _fabrika.Kurumsal("ekaraca", "akademisyen,mezuniyet_komisyonu", sicil: "7121", bolum: bolum);

    private static Task<string> Html(HttpClient client, string sayfa) => MelezFabrika<Program>.HtmlAsync(client, sayfa);

    private static IReadOnlyList<string> Kayitlar(string html) => OtomasyonFactory.Kayitlar(html, "mezuniyet");

    private static string Satir(string html, string id) =>
        System.Text.RegularExpressions.Regex.Match(html, $"<tr data-mezuniyet=\"{id}\">[\\s\\S]*?</tr>").Value;

    [Fact]
    public async Task Komisyon_bolumun_mezuniyet_asamasindaki_veya_mezun_olabilir_ogrencilerini_goruyor()
    {
        var html = await Html(Komisyon(), "/Komisyon/Adaylar");

        // Kayıt Dondurmuş ve Aktif (mezun olamaz) öğrenciler aday değil.
        Assert.Equal(["203011001", SahteFakulteApi.Ogrenci1, "240000011", "240000012"], Kayitlar(html));
        // Örnek kaydı olan adayda AKTS ve staj örnek veriden, olmayanda "bilgi yok".
        Assert.Contains("242 / 240", Satir(html, "203011001"));
        Assert.Contains("bilgi yok", Satir(html, SahteFakulteApi.Ogrenci1));
        Assert.Contains("3,40", Satir(html, SahteFakulteApi.Ogrenci1));
        Assert.Contains("Henüz mezun olamaz", Satir(html, "240000011"));
        Assert.Contains("Adaylar, GNO ve mezuniyet uygunluğu: fakülte API'si", html);
        Assert.Contains("data-ozet=\"aday\">4<", html);
        Assert.DoesNotContain(_api.Yollar, y => y.Contains("9001"));

        var eem = await Html(Komisyon(OtomasyonFactory.ElektrikElektronik), "/Komisyon/Adaylar");
        Assert.Equal([SahteFakulteApi.EemOgrenci], Kayitlar(eem));
    }

    [Fact]
    public async Task Bolum_sekreteri_yalnizca_mezun_olabilir_adaylari_dekanliga_listeliyor()
    {
        var html = await Html(_fabrika.Kurumsal("sekreter", "personel,bolum_sekreteri", sicil: "8002"), "/Sekreter/DekanlikListesi");

        var kayitlar = Kayitlar(html);
        Assert.Equal([SahteFakulteApi.Ogrenci1, "240000012"], kayitlar.Take(2));
        Assert.DoesNotContain("240000011", kayitlar);
        Assert.Contains("mezuniyet uygunluğu: fakülte API'si", html);
    }

    [Fact]
    public async Task Fakulte_sekreteri_fakultenin_butun_bolumlerini_gruplu_goruyor()
    {
        var html = await Html(_fabrika.Kurumsal("fsek", "personel,fakulte_sekreteri", sicil: "2803", bolum: null),
            "/Fakulte/GelenListeler");

        Assert.Equal([SahteFakulteApi.Ogrenci1, "240000012", SahteFakulteApi.EemOgrenci], Kayitlar(html));
        Assert.Contains(">Bilgisayar Mühendisliği</h2>", html);
        Assert.Contains(">Elektrik-Elektronik Mühendisliği</h2>", html);
        Assert.Contains("data-ozet=\"bolum\">2<", html);
        Assert.Contains("data-kaynak=\"fakulte\"", html);

        // Başka fakültenin sekreteri bu öğrencileri görmez.
        var baska = _fabrika.Istemci("muh", bolum: null, fakulte: "Mühendislik Fakültesi", roller: ["personel", "fakulte_sekreteri"]);
        baska.DefaultRequestHeaders.Add(OtomasyonFactory.SicilBasligi, "1");
        Assert.Empty(Kayitlar(await Html(baska, "/Fakulte/GelenListeler")));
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
