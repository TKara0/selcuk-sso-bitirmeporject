using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Selcuk.Identity.Kurumsal;

/// <summary>
/// Servise ulaşılamadı, zaman aşımı, beklenmeyen durum kodu veya beklenmeyen gövde. <see cref="Neden"/> denetim kaydına
/// ve loga yazılabilecek kısa bir koddur; istek veya yanıt içeriği taşımaz.
/// </summary>
public sealed class KurumsalServisException(string neden, Exception? ic = null)
    : Exception($"Kurumsal hesap doğrulama servisi hatası: {neden}", ic)
{
    public string Neden { get; } = neden;
}

public sealed record KurumsalOgrenci(
    [property: JsonPropertyName("ogrenci_no")] string? OgrenciNo,
    [property: JsonPropertyName("ad_soyad")] string? AdSoyad,
    [property: JsonPropertyName("fakulte")] string? Fakulte,
    [property: JsonPropertyName("bolum")] string? Bolum,
    [property: JsonPropertyName("ogrenim_durumu")] string? OgrenimDurumu);

public sealed record KurumsalBirim(
    [property: JsonPropertyName("birimkod")] string? BirimKod,
    [property: JsonPropertyName("birim_adi")] string? BirimAdi,
    [property: JsonPropertyName("fakulte")] string? Fakulte,
    [property: JsonPropertyName("personel")] IReadOnlyList<KurumsalPersonel>? Personel);

public sealed record KurumsalPersonel(
    [property: JsonPropertyName("sicil")] string? Sicil,
    [property: JsonPropertyName("unvan")] string? Unvan,
    [property: JsonPropertyName("ad_soyad")] string? AdSoyad);

/// <summary>
/// Fakülte test API'sinin istemcisi. Şifre yalnızca POST /hesap/dogrula gövdesindedir; istek ve yanıt hiç loglanmaz,
/// yanıtlar önbelleğe alınmaz. Yönlendirme izlenmez ve istek yalnızca yapılandırılmış sunucuya gidebilir
/// (<see cref="YalnizApiSunucusu"/>).
/// </summary>
public sealed class KurumsalApiIstemcisi(
    IHttpClientFactory fabrika, KurumsalHesapAyarlari ayarlar, ILogger<KurumsalApiIstemcisi> logger)
{
    private static int _istekSayisi;

    public const string HttpIstemciAdi = "KurumsalHesap";

    /// <summary>API'nin kabul ettiği en uzun şifre ve e-posta; daha uzunu gönderilmez.</summary>
    public const int EnUzunSifre = 256;
    public const int EnUzunEposta = 254;

    private sealed record DogrulamaYaniti(
        [property: JsonPropertyName("eposta")] string? Eposta,
        [property: JsonPropertyName("dogrulandi")] bool? Dogrulandi);

    public sealed record BirimOzeti(
        [property: JsonPropertyName("birimkod")] string? BirimKod,
        [property: JsonPropertyName("birim_adi")] string? BirimAdi,
        [property: JsonPropertyName("fakulte")] string? Fakulte);

    private sealed record DanismanYaniti([property: JsonPropertyName("ogrenciler")] IReadOnlyList<JsonElement>? Ogrenciler);

    public async Task<bool> DogrulaAsync(string eposta, string sifre, CancellationToken cancellationToken)
    {
        var yanit = await AlAsync<DogrulamaYaniti>(
            istemci => istemci.PostAsJsonAsync("hesap/dogrula", new { eposta, sifre }, cancellationToken),
            yoksaNull: false, cancellationToken);
        return yanit is { Dogrulandi: { } sonuc } && string.Equals(yanit.Eposta, eposta, StringComparison.OrdinalIgnoreCase)
            ? sonuc
            : throw new KurumsalServisException("beklenmeyen-yanit");
    }

    /// <summary>Öğrenci yoksa (404) null.</summary>
    public async Task<KurumsalOgrenci?> OgrenciAsync(string ogrenciNo, CancellationToken cancellationToken)
    {
        var ogrenci = await AlAsync<KurumsalOgrenci>(
            istemci => istemci.GetAsync($"ogrenci/{Uri.EscapeDataString(ogrenciNo)}", cancellationToken),
            yoksaNull: true, cancellationToken);
        if (ogrenci is null)
        {
            return null;
        }

        return ogrenci.OgrenciNo == ogrenciNo && Dolu(ogrenci.AdSoyad, ogrenci.Fakulte, ogrenci.Bolum, ogrenci.OgrenimDurumu)
            ? ogrenci
            : throw new KurumsalServisException("beklenmeyen-yanit");
    }

    /// <summary>Bütün birimler, personel listeleriyle (sırayla; paralel istek atılmaz).</summary>
    public async Task<IReadOnlyList<KurumsalBirim>> BirimlerAsync(CancellationToken cancellationToken)
    {
        var birimler = new List<KurumsalBirim>();
        foreach (var ozet in await BirimOzetleriAsync(cancellationToken))
        {
            birimler.Add(await BirimPersoneliAsync(ozet.BirimKod!, cancellationToken));
        }

        return birimler;
    }

    /// <summary>Birim listesi (GET birimler).</summary>
    public async Task<IReadOnlyList<BirimOzeti>> BirimOzetleriAsync(CancellationToken cancellationToken)
    {
        var ozetler = await AlAsync<List<BirimOzeti>>(
            istemci => istemci.GetAsync("birimler", cancellationToken), yoksaNull: false, cancellationToken);
        return ozetler!.All(ozet => Dolu(ozet?.BirimKod))
            ? ozetler!
            : throw new KurumsalServisException("beklenmeyen-yanit");
    }

    /// <summary>Bir birimin personeli (GET birim/{kod}/personel).</summary>
    public async Task<KurumsalBirim> BirimPersoneliAsync(string birimKodu, CancellationToken cancellationToken)
    {
        var birim = await AlAsync<KurumsalBirim>(
            istemci => istemci.GetAsync($"birim/{Uri.EscapeDataString(birimKodu)}/personel", cancellationToken),
            yoksaNull: false, cancellationToken);
        return birim?.Personel is not null && Dolu(birim.Fakulte)
            && birim.Personel.All(p => p is not null && Dolu(p.Sicil, p.Unvan, p.AdSoyad))
            ? birim
            : throw new KurumsalServisException("beklenmeyen-yanit");
    }

    /// <summary>Sicilin en az bir danışmanlık öğrencisi var mı (404 = danışman değil).</summary>
    public async Task<bool> DanismanMiAsync(string sicil, CancellationToken cancellationToken)
    {
        var yanit = await AlAsync<DanismanYaniti>(
            istemci => istemci.GetAsync($"danisman/{Uri.EscapeDataString(sicil)}/ogrenciler", cancellationToken),
            yoksaNull: true, cancellationToken);
        return yanit is null
            ? false
            : yanit.Ogrenciler is { } ogrenciler ? ogrenciler.Count > 0 : throw new KurumsalServisException("beklenmeyen-yanit");
    }

    private static bool Dolu(params string?[] degerler) => degerler.All(d => !string.IsNullOrWhiteSpace(d));

    private async Task<T?> AlAsync<T>(Func<HttpClient, Task<HttpResponseMessage>> istek, bool yoksaNull,
        CancellationToken cancellationToken)
        where T : class
    {
        if (!ayarlar.Etkin)
        {
            throw new KurumsalServisException("kurumsal-giris-kapali");
        }

        // Yalnızca sayaç (Debug): adres, gövde ve sonuç loglanmaz.
        logger.LogDebug("Kurumsal API isteği sayısı: {Sayi}.", Interlocked.Increment(ref _istekSayisi));
        try
        {
            using var istemci = fabrika.CreateClient(HttpIstemciAdi);
            using var yanit = await istek(istemci);
            if (yoksaNull && yanit.StatusCode == HttpStatusCode.NotFound)
            {
                return null;
            }

            // Yalnızca 200: yönlendirme (3xx) izlenmez, 4xx ve 5xx de servis hatasıdır.
            if (yanit.StatusCode != HttpStatusCode.OK)
            {
                throw new KurumsalServisException($"http-{(int)yanit.StatusCode}");
            }

            return await yanit.Content.ReadFromJsonAsync<T>(cancellationToken)
                ?? throw new KurumsalServisException("beklenmeyen-yanit");
        }
        catch (OperationCanceledException ex) when (!cancellationToken.IsCancellationRequested)
        {
            throw new KurumsalServisException("zaman-asimi", ex);
        }
        catch (HttpRequestException ex)
        {
            throw new KurumsalServisException("ulasilamiyor", ex);
        }
        catch (Exception ex) when (ex is JsonException or NotSupportedException or InvalidOperationException)
        {
            throw new KurumsalServisException("beklenmeyen-yanit", ex);
        }
    }
}

/// <summary>Kurumsal istemciden çıkan her isteğin yapılandırılmış https sunucusuna gittiğini denetler.</summary>
public sealed class YalnizApiSunucusu(KurumsalHesapAyarlari ayarlar) : DelegatingHandler
{
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var hedef = request.RequestUri;
        var izinli = ayarlar.ApiAdresi;
        return izinli is not null && hedef is { IsAbsoluteUri: true } && hedef.Scheme == Uri.UriSchemeHttps
            && string.Equals(hedef.Host, izinli.Host, StringComparison.OrdinalIgnoreCase) && hedef.Port == izinli.Port
            ? base.SendAsync(request, cancellationToken)
            : throw new HttpRequestException("Kurumsal hesap istemcisi yalnızca yapılandırılmış API sunucusuna istek atabilir.");
    }
}
