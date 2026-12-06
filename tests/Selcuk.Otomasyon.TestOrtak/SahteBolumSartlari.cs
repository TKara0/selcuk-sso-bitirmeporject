using System.Collections.Concurrent;
using System.Net;
using System.Text;
using System.Text.Json;

namespace Selcuk.Otomasyon.TestOrtak;

/// <summary>
/// Kimlik sunucusunun bölüm şart değerleri uç noktasının yerine geçer: POST connect/token (client_credentials) ve
/// GET api/bolum-sartlari/{uygulama}?fakulte=&amp;bolum=. Hiçbir ağ isteği yapılmaz. Ulasilamaz true ise her istek
/// bağlantı hatası verir.
/// </summary>
public sealed class SahteBolumSartlari : HttpMessageHandler
{
    private readonly ConcurrentDictionary<(string Fakulte, string Bolum), Dictionary<string, string>> degerler = new();

    public sealed record Istek(HttpMethod Yontem, string Yol, string? Yetki, string? Govde);

    public ConcurrentQueue<Istek> Istekler { get; } = new();

    public bool Ulasilamaz { get; set; }

    /// <summary>Verilen bölüm için sunucunun döneceği değerler (anahtar → metin).</summary>
    public void Ayarla(string fakulte, string bolum, params (string Anahtar, string Deger)[] liste) =>
        degerler[(fakulte, bolum)] = liste.ToDictionary(x => x.Anahtar, x => x.Deger, StringComparer.Ordinal);

    public int OkumaSayisi => Istekler.Count(i => i.Yontem == HttpMethod.Get);

    public int TokenSayisi => Istekler.Count(i => i.Yontem == HttpMethod.Post);

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var govde = request.Content is null ? null : await request.Content.ReadAsStringAsync(cancellationToken);
        Istekler.Enqueue(new Istek(request.Method, request.RequestUri!.PathAndQuery, request.Headers.Authorization?.ToString(), govde));
        if (Ulasilamaz)
        {
            throw new HttpRequestException("Sahte bağlantı hatası (kimlik sunucusu kapalı).");
        }

        if (request.Method == HttpMethod.Post)
        {
            return Json(new { access_token = "makine-tokeni", token_type = "Bearer", expires_in = 900 });
        }

        var sorgu = System.Web.HttpUtility.ParseQueryString(request.RequestUri.Query);
        degerler.TryGetValue((sorgu["fakulte"] ?? "", sorgu["bolum"] ?? ""), out var bolumDegerleri);
        return Json(new { degerler = bolumDegerleri ?? [] });
    }

    private static HttpResponseMessage Json(object govde) => new(HttpStatusCode.OK)
    {
        Content = new StringContent(JsonSerializer.Serialize(govde), Encoding.UTF8, "application/json"),
    };
}
