using System.Net;
using System.Text.RegularExpressions;
using Selcuk.Otomasyon.TestOrtak;
using Selcuk.TestYardimcilari;

namespace Selcuk.Otomasyon.Mezuniyet.Tests;

/// <summary>
/// Komisyonun "Mezuniyet adayları" tablosu birleştirilmiş sütunlarla (karta sığsın diye): bütün alanlar, iki işlem
/// düğmesi (erişilebilir adlarıyla) ve data-* öznitelikleri Melez ve Mock modlarında yerinde.
/// </summary>
public sealed class AdayTablosuTests
{
    [Fact]
    public async Task Melez_tabloda_alanlar_dugmeler_ve_veri_oznitelikleri_yerinde()
    {
        using var fabrika = new MelezFabrika<Program>(new SahteFakulteApi { EkOgrenciler = true });
        var html = await MelezFabrika<Program>.HtmlAsync(
            fabrika.Kurumsal("ekaraca", "akademisyen,mezuniyet_komisyonu", eposta: SahteFakulteApi.Karaca), "/Komisyon/Adaylar");

        TabloyuDenetle(html, ["Öğrenci", "AKTS, GNO ve uygunluk", "Kontrol sonucu", "İşlem"]);
        Assert.Contains("data-kaynak=\"fakulte\"", html);

        // Örnek kaydı olan aday: AKTS, GNO ve uygunluk API'den; eksik ders ve staj örnek veriden.
        var ornekli = Satir(html, "203011001");
        Assert.Contains("Uydurma Aday", ornekli);
        Assert.Contains("<li>AKTS: 240 / 240</li>", ornekli);
        Assert.Contains("<li>GNO: 1,50</li>", ornekli);
        Assert.Contains("data-durum=\"olumsuz\">Henüz mezun olamaz</span>", ornekli);

        var orneksiz = Satir(html, SahteFakulteApi.Ogrenci1);
        Assert.Contains("<li>AKTS: 240 / 240</li>", orneksiz);
        Assert.Contains("<li>GNO: 3,40</li>", orneksiz);
        Assert.Contains("data-durum=\"olumlu\">Mezun olabilir</span>", orneksiz);
        Assert.Contains("Eksik ders: bilgi yok", orneksiz);
        Assert.Contains("Staj: bilgi yok", orneksiz);
    }

    [Fact]
    public async Task Mock_tabloda_alanlar_dugmeler_ve_veri_oznitelikleri_yerinde()
    {
        using var fabrika = new OtomasyonFactory<Program>();
        var k = MezuniyetKullanicilari.Hepsi[Roller.MezuniyetKomisyonu];
        var yanit = await fabrika.Istemci(k.KullaniciAdi, k.Bolum, k.Fakulte, k.Roller).GetAsync("/Komisyon/Adaylar");
        Assert.Equal(HttpStatusCode.OK, yanit.StatusCode);
        var html = await OtomasyonFactory.MetinAsync(yanit);

        TabloyuDenetle(html, ["Öğrenci ve durum", "AKTS ve GNO", "Kontrol sonucu", "İşlem"]);

        var satir = Satir(html, "M27-02");
        Assert.Contains("Test Öğrenci İki", satir);
        Assert.Contains("203011002", satir);
        Assert.Contains("Komisyon kontrolünde</span>", satir);
        Assert.Contains("<li>AKTS: 236 / 240</li>", satir);
        Assert.Contains("<li>GNO: 2,65</li>", satir);
        Assert.Contains("BM401</span>", satir);
        Assert.Contains("Staj devam ediyor</span>", satir);
    }

    private static string Satir(string html, string id) =>
        Regex.Match(html, $"<tr data-mezuniyet=\"{id}\">[\\s\\S]*?</tr>").Value;

    private static void TabloyuDenetle(string html, string[] basliklar)
    {
        // Sıkılaştırılmış stil yalnızca bu tabloya: tek sarmalayıcı.
        Assert.Single(Regex.Matches(html, "<div class=\"aday-tablosu\">"));
        Assert.Equal(basliklar, Regex.Matches(html, "<th scope=\"col\"[^>]*>([^<]*)</th>").Select(m => m.Groups[1].Value));
        Assert.Contains("data-sart=\"mezuniyet\"", html);
        foreach (var ozet in new[] { "aday", "uygun", "eksikli" })
        {
            Assert.Contains($"data-ozet=\"{ozet}\"", html);
        }

        var satirlar = Regex.Matches(html, "<tr data-mezuniyet=\"([^\"]+)\">[\\s\\S]*?</tr>");
        Assert.NotEmpty(satirlar);
        foreach (Match eslesme in satirlar)
        {
            var satir = eslesme.Value;
            var ad = Regex.Match(satir, "<th scope=\"row\"[^>]*>([^<]+)<br />").Groups[1].Value.Trim();
            Assert.NotEmpty(ad);
            Assert.Matches("<span class=\"mono ipucu\">[^<]+</span>", satir);
            foreach (var alan in new[] { "AKTS: ", "GNO: ", "Eksik ders:", "Staj:", "GNO şartı:", "data-durum=\"" })
            {
                Assert.Contains(alan, satir);
            }

            // İki form: işlem adı, gizli kimlik ve ekran okuyucunun okuduğu tam ad.
            var formlar = Regex.Matches(satir, "<form [\\s\\S]*?</form>").Select(m => m.Value).ToList();
            Assert.Equal(2, formlar.Count);
            foreach (var (form, handler, dugmeAdi) in new[] { (formlar[0], "Onayla", "Onayla"), (formlar[1], "EksikBildir", "Eksik bildir") })
            {
                Assert.Contains($"handler={handler}\"", form);
                Assert.Matches("<input type=\"hidden\" name=\"id\" value=\"[^\"]+\" />", form);
                var icerik = Regex.Match(form, "<button [^>]*>([\\s\\S]*?)</button>").Groups[1].Value;
                Assert.Equal($"{dugmeAdi}: {ad}", Regex.Replace(icerik, "<[^>]+>", ""));
            }
        }
    }
}
