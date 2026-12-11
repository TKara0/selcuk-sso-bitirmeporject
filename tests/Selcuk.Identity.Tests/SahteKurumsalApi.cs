using System.Collections.Concurrent;
using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Selcuk.Identity.Tests;

/// <summary>
/// Fakülte test API'sinin (sözleşme 2.1.0) yerine geçen sahte HTTP handler (ağa çıkılmaz). Yanıtlar
/// KurumsalOrnekler/*.json'dandır (kurgusal); şifre her örnekte çalışma anında üretilir. Tanımsız yol 404 verir. <see cref="Kural"/> bir yolu başka yanıtla değiştirir.
/// </summary>
public sealed class SahteKurumsalApi : HttpMessageHandler
{
    public const string Kok = "https://kurumsal.test.local/testapi";

    /// <summary>Doğrulamanın kabul ettiği tek şifre (rastgele).</summary>
    public string Sifre { get; } = $"Kr1{Guid.NewGuid():N}";

    public sealed record Istek(string Yontem, Uri Adres, string Basliklar, string Govde);

    public ConcurrentQueue<Istek> Istekler { get; } = new();

    /// <summary>İstek yolu (kökten sonrası, ör. "hesap/dogrula") için özel yanıt; null dönerse olağan davranış.</summary>
    public Func<string, CancellationToken, Task<HttpResponseMessage?>>? Kural { get; set; }

    /// <summary>Yol → değiştirilmiş JSON (ikinci girişte profil değişikliği gibi).</summary>
    public ConcurrentDictionary<string, string> Veri { get; } = new();

    public static string Ornek(string dosya) =>
        File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "KurumsalOrnekler", dosya));

    public static JsonNode OrnekDugumu(string dosya) => JsonNode.Parse(Ornek(dosya))!;

    private static string OrnekYolu(string dosya) => Path.Combine(AppContext.BaseDirectory, "KurumsalOrnekler", dosya);

    /// <summary>Bu e-postanın bölüm danışman listelerindeki ilk satırı (API'deki gibi büyük/küçük harf duyarsız).</summary>
    private static JsonNode? DanismanSatiri(string eposta) =>
        Directory.GetFiles(Path.Combine(AppContext.BaseDirectory, "KurumsalOrnekler"), "birim_*_danismanlar.json")
            .Order(StringComparer.Ordinal)
            .SelectMany(dosya => JsonNode.Parse(File.ReadAllText(dosya))!["danismanlar"]!.AsArray())
            .FirstOrDefault(d => string.Equals((string?)d!["eposta"], eposta, StringComparison.OrdinalIgnoreCase));

    /// <summary>GET danisman/{eposta}: listedeki öğrenci sayısı kadar (örnek öğrenciden kopyalanmış) öğrenci.</summary>
    private static string DanismanYaniti(JsonNode satir)
    {
        var sayi = (int)satir["ogrenci_sayisi"]!;
        var ogrenciler = new JsonArray([.. Enumerable.Range(0, sayi).Select(_ => OrnekDugumu("ogrenci.json"))]);
        return new JsonObject
        {
            ["unvan_ad_soyad"] = (string?)satir["unvan_ad_soyad"],
            ["eposta"] = (string?)satir["eposta"],
            ["ogrenci_sayisi"] = sayi,
            ["ogrenciler"] = ogrenciler,
        }.ToJsonString();
    }

    public static HttpResponseMessage Json(string govde, HttpStatusCode durum = HttpStatusCode.OK) =>
        new(durum) { Content = new StringContent(govde, Encoding.UTF8, "application/json") };

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var govde = request.Content is null ? string.Empty : await request.Content.ReadAsStringAsync(cancellationToken);
        Istekler.Enqueue(new Istek(request.Method.Method, request.RequestUri!, request.Headers.ToString(), govde));
        var yol = request.RequestUri!.AbsolutePath["/testapi/".Length..];

        if (Kural is not null && await Kural(yol, cancellationToken) is { } ozel)
        {
            return ozel;
        }

        if (request.Method == HttpMethod.Post && yol == "hesap/dogrula")
        {
            var istek = JsonDocument.Parse(govde).RootElement;
            return Json(JsonSerializer.Serialize(new
            {
                eposta = istek.GetProperty("eposta").GetString(),
                dogrulandi = istek.GetProperty("sifre").GetString() == Sifre,
            }));
        }

        if (Veri.TryGetValue(yol, out var degisik))
        {
            return Json(degisik);
        }

        return yol.Split('/') switch
        {
            ["ayarlar"] => Json(Ornek("ayarlar.json")),
            ["birim", var kod, "danismanlar"] when File.Exists(OrnekYolu($"birim_{kod}_danismanlar.json")) =>
                Json(Ornek($"birim_{kod}_danismanlar.json")),
            ["danisman", "ekaraca@selcuk.edu.tr"] => Json(Ornek("danisman_ekaraca.json")),
            ["danisman", var eposta] when DanismanSatiri(eposta) is { } satir => Json(DanismanYaniti(satir)),
            ["ogrenci", var no] when no == (string?)OrnekDugumu("ogrenci.json")["ogrenci_no"] => Json(Ornek("ogrenci.json")),
            _ => Json("""{"detail":"bulunamadı"}""", HttpStatusCode.NotFound),
        };
    }
}
