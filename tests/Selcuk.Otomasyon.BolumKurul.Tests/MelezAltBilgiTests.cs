using System.Text.RegularExpressions;
using Selcuk.TestYardimcilari;

namespace Selcuk.Otomasyon.BolumKurul.Tests;

/// <summary>Ortak düzenin alt bilgisi: "Melez" modda "Temsili ekran" bandıyla uyumlu, Mock modda eskisi gibi.</summary>
public sealed class MelezAltBilgiTests
{
    private const string MelezMetni =
        "Kişi bilgileri fakülte test API'sinden, diğer veriler örnektir. Giriş Tek Şifre Giriş Sistemi ile yapılır.";
    private const string MockMetni =
        "Bölüm Kurul Karar Otomasyonu temsilî ekranlardan oluşur, veriler örnektir. Giriş Tek Şifre Giriş Sistemi ile yapılır.";

    [Theory]
    [InlineData("Melez", MelezMetni)]
    [InlineData("Mock", MockMetni)]
    public async Task Alt_bilgi_metni_moda_gore(string mod, string beklenen)
    {
        using var fabrika = new MelezFabrika<Program>(new SahteFakulteApi(), mod);

        var html = await MelezFabrika<Program>.HtmlAsync(
            fabrika.Istemci("baskan.test", roller: ["akademisyen", "bolum_baskani"]), "/Baskan/Toplantilar");

        var altBilgi = Regex.Match(html, "<footer class=\"alt-bilgi\">\\s*<p>(.*?)</p>").Groups[1].Value;
        Assert.Equal(beklenen, altBilgi);
    }
}
