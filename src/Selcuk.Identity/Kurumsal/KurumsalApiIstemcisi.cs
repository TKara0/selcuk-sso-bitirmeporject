using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Selcuk.Identity.Kurumsal;

/// <summary>
/// Kurumsal servis kullanılamadı. <see cref="Neden"/> denetim kaydına ve loga yazılabilecek kısa bir koddur; istek veya
/// yanıt içeriği taşımaz. <see cref="SozlesmeUyusmuyor"/>: servis yanıt verdi ama beklenmeyen bir durum kodu (404 ve 5xx
/// dışı, ör. 422) veya sözleşmeye uymayan gövde döndü; değilse ağ hatası, zaman aşımı ya da 5xx (ulaşılamıyor).
/// </summary>
public sealed class KurumsalServisException(string neden, bool sozlesmeUyusmuyor = false, Exception? ic = null)
    : Exception($"Kurumsal hesap doğrulama servisi hatası: {neden}", ic)
{
    public string Neden { get; } = neden;

    public bool SozlesmeUyusmuyor { get; } = sozlesmeUyusmuyor;
}

public sealed record KurumsalOgrenci(
    [property: JsonPropertyName("ogrenci_no")] string? OgrenciNo,
    [property: JsonPropertyName("ad")] string? Ad,
    [property: JsonPropertyName("soyad")] string? Soyad,
    [property: JsonPropertyName("fakulte")] string? Fakulte,
    [property: JsonPropertyName("bolum")] string? Bolum,
    [property: JsonPropertyName("ogrenim_durumu")] string? OgrenimDurumu)
{
    public string AdSoyad => $"{Ad?.Trim()} {Soyad?.Trim()}";
}

/// <summary>GET ayarlar: bir bölümün birim kodu, adı, fakültesi ve başkanı.</summary>
public sealed record KurumsalBolumAyari(
    [property: JsonPropertyName("birimkod")] string? BirimKod,
    [property: JsonPropertyName("bolum")] string? Bolum,
    [property: JsonPropertyName("fakulte")] string? Fakulte,
    [property: JsonPropertyName("bolum_baskani")] string? BolumBaskani,
    [property: JsonPropertyName("bolum_baskani_eposta")] string? BolumBaskaniEposta);

/// <summary>GET birim/{kod}/danismanlar satırı: yalnızca danışmanlık öğrencisi olan öğretim elemanları.</summary>
public sealed record KurumsalDanisman(
    [property: JsonPropertyName("unvan_ad_soyad")] string? UnvanAdSoyad,
    [property: JsonPropertyName("eposta")] string? Eposta,
    [property: JsonPropertyName("ogrenci_sayisi")] int? OgrenciSayisi);

public sealed record KurumsalBirimDanismanlari(
    [property: JsonPropertyName("birimkod")] string? BirimKod,
    [property: JsonPropertyName("bolum")] string? Bolum,
    [property: JsonPropertyName("fakulte")] string? Fakulte,
    [property: JsonPropertyName("danismanlar")] IReadOnlyList<KurumsalDanisman>? Danismanlar);

/// <summary>
/// Fakülte test API'sinin (sürüm 2.1.0) istemcisi. Şifre yalnızca POST /hesap/dogrula gövdesindedir; istek ve yanıt hiç
/// loglanmaz, yanıtlar burada önbelleğe alınmaz (/ayarlar'ın önbelleği <see cref="KurumsalAyarKaynagi"/>'ndadır).
/// Yönlendirme izlenmez ve istek yalnızca yapılandırılmış sunucuya gidebilir (<see cref="YalnizApiSunucusu"/>).
/// Durum ayrımı: 200 → veri; sorgu uçlarında 404 → "kayıt yok" (null); ağ hatası, zaman aşımı, 5xx → ulaşılamıyor;
/// diğer her kod (422, 3xx, kayıt sorgusu olmayan uçta 404) ve sözleşmeye uymayan gövde → sözleşme uyuşmuyor (ayrı log).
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

    private sealed record AyarlarYaniti(
        [property: JsonPropertyName("bolumler")] IReadOnlyList<KurumsalBolumAyari>? Bolumler);

    private sealed record DanismanYaniti(
        [property: JsonPropertyName("eposta")] string? Eposta,
        [property: JsonPropertyName("ogrenci_sayisi")] int? OgrenciSayisi,
        [property: JsonPropertyName("ogrenciler")] IReadOnlyList<JsonElement>? Ogrenciler);

    public async Task<bool> DogrulaAsync(string eposta, string sifre, CancellationToken cancellationToken)
    {
        var yanit = await AlAsync<DogrulamaYaniti>(
            istemci => istemci.PostAsJsonAsync("hesap/dogrula", new { eposta, sifre }, cancellationToken),
            yoksaNull: false, cancellationToken);
        return yanit is { Dogrulandi: { } sonuc } && string.Equals(yanit.Eposta, eposta, StringComparison.OrdinalIgnoreCase)
            ? sonuc
            : throw Sozlesme("beklenmeyen-yanit");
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

        return ogrenci.OgrenciNo == ogrenciNo && Dolu(ogrenci.Ad, ogrenci.Soyad, ogrenci.Fakulte, ogrenci.Bolum, ogrenci.OgrenimDurumu)
            ? ogrenci
            : throw Sozlesme("beklenmeyen-yanit");
    }

    /// <summary>Bölümler ve başkanları (GET ayarlar).</summary>
    public async Task<IReadOnlyList<KurumsalBolumAyari>> AyarlarAsync(CancellationToken cancellationToken)
    {
        var yanit = await AlAsync<AyarlarYaniti>(
            istemci => istemci.GetAsync("ayarlar", cancellationToken), yoksaNull: false, cancellationToken);
        return yanit!.Bolumler is { } bolumler && bolumler.All(b => b is not null && Dolu(b.BirimKod, b.Bolum, b.Fakulte))
            ? bolumler
            : throw Sozlesme("beklenmeyen-yanit");
    }

    /// <summary>Bölümün danışmanları (GET birim/{kod}/danismanlar); birim tanımlı değilse (404) null.</summary>
    public async Task<KurumsalBirimDanismanlari?> BirimDanismanlariAsync(string birimKodu, CancellationToken cancellationToken)
    {
        var birim = await AlAsync<KurumsalBirimDanismanlari>(
            istemci => istemci.GetAsync($"birim/{Uri.EscapeDataString(birimKodu)}/danismanlar", cancellationToken),
            yoksaNull: true, cancellationToken);
        if (birim is null)
        {
            return null;
        }

        return birim.Danismanlar is not null && Dolu(birim.Fakulte, birim.Bolum)
            && birim.Danismanlar.All(d => d is not null && Dolu(d.UnvanAdSoyad) && d.OgrenciSayisi is not null)
            ? birim
            : throw Sozlesme("beklenmeyen-yanit");
    }

    /// <summary>
    /// Danışmanın öğrenci sayısı (GET danisman/{eposta}); bu e-postayla eşleşmiş danışman yoksa (404) null. "Kayıt yok"
    /// hata değildir: kişi danışman değildir.
    /// </summary>
    public async Task<int?> DanismanOgrenciSayisiAsync(string eposta, CancellationToken cancellationToken)
    {
        var yanit = await AlAsync<DanismanYaniti>(
            istemci => istemci.GetAsync($"danisman/{eposta}", cancellationToken),
            yoksaNull: true, cancellationToken);
        if (yanit is null)
        {
            return null;
        }

        return string.Equals(yanit.Eposta?.Trim(), eposta, StringComparison.OrdinalIgnoreCase) && yanit.Ogrenciler is { } ogrenciler
            ? ogrenciler.Count
            : throw Sozlesme("beklenmeyen-yanit");
    }

    private static bool Dolu(params string?[] degerler) => degerler.All(d => !string.IsNullOrWhiteSpace(d));

    private KurumsalServisException Sozlesme(string neden, Exception? ic = null)
    {
        // Yalnızca neden kodu: adres, gövde ve şifre loglanmaz.
        logger.LogError("Fakülte API sözleşmesi uyuşmuyor: {Neden}", neden);
        return new KurumsalServisException(neden, sozlesmeUyusmuyor: true, ic);
    }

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
        HttpResponseMessage yanit;
        try
        {
            using var istemci = fabrika.CreateClient(HttpIstemciAdi);
            yanit = await istek(istemci);
        }
        catch (OperationCanceledException ex) when (!cancellationToken.IsCancellationRequested)
        {
            throw new KurumsalServisException("zaman-asimi", ic: ex);
        }
        catch (HttpRequestException ex)
        {
            throw new KurumsalServisException("ulasilamiyor", ic: ex);
        }

        using (yanit)
        {
            var kod = (int)yanit.StatusCode;
            if (yoksaNull && yanit.StatusCode == HttpStatusCode.NotFound)
            {
                return null;
            }

            if (kod >= 500)
            {
                throw new KurumsalServisException($"http-{kod}");
            }

            // Yalnızca 200: yönlendirme izlenmez; 422 ve diğer kodlar (kayıt sorgusu olmayan uçta 404 dahil) sözleşme dışıdır.
            if (yanit.StatusCode != HttpStatusCode.OK)
            {
                throw Sozlesme($"http-{kod}");
            }

            try
            {
                return await yanit.Content.ReadFromJsonAsync<T>(cancellationToken) ?? throw Sozlesme("beklenmeyen-yanit");
            }
            catch (OperationCanceledException ex) when (!cancellationToken.IsCancellationRequested)
            {
                throw new KurumsalServisException("zaman-asimi", ic: ex);
            }
            catch (HttpRequestException ex)
            {
                throw new KurumsalServisException("ulasilamiyor", ic: ex);
            }
            catch (Exception ex) when (ex is JsonException or NotSupportedException or InvalidOperationException)
            {
                throw Sozlesme("beklenmeyen-yanit", ex);
            }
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
