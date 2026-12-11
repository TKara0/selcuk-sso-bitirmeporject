// Fakülte test API'sinin salt okunur istemcisi. Bu dosya kendi kendine yeterlidir: Demo OBİS de aynı dosyayı bağlantıyla
// derler (otomasyon kütüphanesine, dolayısıyla onun sayfalarına referans vermeden).
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Selcuk.Otomasyon.Ortak;

/// <summary>
/// "FakulteApi" ayarları: Adres boşsa özellik kapalıdır (hiç istek atılmaz). Yalnızca Development'ta (ve otomatik
/// testlerin "Testing" ortamında) doldurulabilir; adres https olmalıdır. Geçersiz ayar açılışı Türkçe hatayla durdurur.
/// </summary>
public sealed class FakulteApiAyarlari
{
    public const string Bolum = "FakulteApi";

    /// <summary>API'nin kök adresi (sonunda "/"); kapalıysa null.</summary>
    public Uri? Adres { get; private init; }

    public TimeSpan ZamanAsimi { get; private init; } = TimeSpan.FromSeconds(5);

    public bool Etkin => Adres is not null;

    public static FakulteApiAyarlari Oku(IConfiguration configuration, IHostEnvironment environment)
    {
        var bolum = configuration.GetSection(Bolum);
        var metin = bolum["Adres"];
        if (string.IsNullOrWhiteSpace(metin))
        {
            return new FakulteApiAyarlari();
        }

        if (!environment.IsDevelopment() && !environment.IsEnvironment("Testing"))
        {
            throw Hata("Adres yalnızca Development ortamında verilebilir; diğer ortamlarda boş bırakın.");
        }

        if (!Uri.TryCreate(metin.TrimEnd('/') + "/", UriKind.Absolute, out var adres) || adres.Scheme != Uri.UriSchemeHttps
            || adres.UserInfo.Length != 0 || adres.Query.Length != 0 || adres.Fragment.Length != 0)
        {
            throw Hata("Adres https ile başlayan mutlak bir adres olmalıdır.");
        }

        var zamanAsimi = TimeSpan.FromSeconds(5);
        if (bolum["ZamanAsimi"] is { } sure
            && (!TimeSpan.TryParse(sure, System.Globalization.CultureInfo.InvariantCulture, out zamanAsimi)
                || zamanAsimi <= TimeSpan.Zero))
        {
            throw Hata("ZamanAsimi sıfırdan büyük bir süre olmalıdır (ör. 00:00:05).");
        }

        return new FakulteApiAyarlari { Adres = adres, ZamanAsimi = zamanAsimi };
    }

    private static InvalidOperationException Hata(string mesaj) => new($"'{Bolum}' ayarı geçersiz: {mesaj}");
}

public enum FakulteDurumu
{
    /// <summary>Veri alındı.</summary>
    Var,

    /// <summary>API "böyle bir kayıt yok" dedi (404; sorgu uçlarında "kayıt yok" demektir, hata değildir).</summary>
    Yok,

    /// <summary>Kapalı, bağlantı hatası, zaman aşımı veya 5xx.</summary>
    Ulasilamiyor,

    /// <summary>
    /// API'den beklenmeyen bir yanıt geldi: 404 ve 5xx dışındaki her 200 olmayan durum (ör. 422, 3xx) veya sözleşmeye
    /// uymayan gövde. Günlüğe "sözleşme uyuşmuyor" diye yazılır; kullanıcıya ayrıntısız genel metin gösterilir.
    /// </summary>
    SozlesmeUyusmuyor,
}

/// <summary>İstemcinin sonucu: istemci hata fırlatmaz; <see cref="Veri"/> yalnızca <see cref="FakulteDurumu.Var"/> iken dolu.</summary>
public readonly record struct FakulteSonucu<T>(FakulteDurumu Durum, T? Veri) where T : class
{
    /// <summary>Veri kullanılamaz (ulaşılamadı veya sözleşme uyuşmadı); "kayıt yok" başarısızlık değildir.</summary>
    public bool Basarisiz => Durum is FakulteDurumu.Ulasilamiyor or FakulteDurumu.SozlesmeUyusmuyor;
}

/// <summary>Öğrenci (GET ogrenci/{no}; danışman listesindeki öğrencilerde danisman alanları API'de yoktur).</summary>
public sealed record FakulteOgrenci(
    [property: JsonRequired, JsonPropertyName("ogrenci_no")] string OgrenciNo,
    [property: JsonRequired, JsonPropertyName("ad")] string Ad,
    [property: JsonRequired, JsonPropertyName("soyad")] string Soyad,
    [property: JsonRequired, JsonPropertyName("fakulte")] string Fakulte,
    [property: JsonRequired, JsonPropertyName("bolum")] string Bolum,
    [property: JsonRequired, JsonPropertyName("sinif")] int Sinif,
    [property: JsonRequired, JsonPropertyName("gano")] decimal Gano,
    [property: JsonRequired, JsonPropertyName("akts")] decimal Akts,
    [property: JsonRequired, JsonPropertyName("ogrenim_durumu")] string OgrenimDurumu,
    [property: JsonPropertyName("birimkod")] string? BirimKod = null,
    [property: JsonPropertyName("danisman")] string? Danisman = null,
    [property: JsonPropertyName("danisman_eposta")] string? DanismanEposta = null)
{
    public string AdSoyad => $"{Ad.Trim()} {Soyad.Trim()}";

    internal bool Gecerli => new[] { OgrenciNo, Ad, Soyad, Fakulte, Bolum, OgrenimDurumu }.All(d => !string.IsNullOrWhiteSpace(d));
}

/// <summary>Danışman ve öğrencileri (GET danisman/{eposta}).</summary>
public sealed record FakulteDanisman(
    [property: JsonRequired, JsonPropertyName("unvan_ad_soyad")] string UnvanAdSoyad,
    [property: JsonRequired, JsonPropertyName("eposta")] string Eposta,
    [property: JsonRequired, JsonPropertyName("ogrenci_sayisi")] int OgrenciSayisi,
    [property: JsonRequired, JsonPropertyName("ogrenciler")] IReadOnlyList<FakulteOgrenci> Ogrenciler);

/// <summary>Bölüm danışman listesinin bir satırı; e-posta henüz eşleştirilmemişse null.</summary>
public sealed record FakulteBirimDanismani(
    [property: JsonRequired, JsonPropertyName("unvan_ad_soyad")] string UnvanAdSoyad,
    [property: JsonPropertyName("eposta")] string? Eposta,
    [property: JsonRequired, JsonPropertyName("ogrenci_sayisi")] int OgrenciSayisi);

/// <summary>Bölümün danışmanları (GET birim/{birimkod}/danismanlar): yalnızca öğrencisi olan öğretim elemanları.</summary>
public sealed record FakulteBirimDanismanlari(
    [property: JsonRequired, JsonPropertyName("birimkod")] string BirimKod,
    [property: JsonRequired, JsonPropertyName("bolum")] string Bolum,
    [property: JsonRequired, JsonPropertyName("fakulte")] string Fakulte,
    [property: JsonRequired, JsonPropertyName("danismanlar")] IReadOnlyList<FakulteBirimDanismani> Danismanlar);

/// <summary>Bir bölümün ayarı (GET ayarlar).</summary>
public sealed record FakulteBolumAyari(
    [property: JsonRequired, JsonPropertyName("birimkod")] string BirimKod,
    [property: JsonRequired, JsonPropertyName("bolum")] string Bolum,
    [property: JsonRequired, JsonPropertyName("fakulte")] string Fakulte,
    [property: JsonPropertyName("bolum_baskani")] string? BolumBaskani = null,
    [property: JsonPropertyName("bolum_baskani_eposta")] string? BolumBaskaniEposta = null);

public sealed record FakulteAyarlari(
    [property: JsonRequired, JsonPropertyName("bolumler")] IReadOnlyList<FakulteBolumAyari> Bolumler);

/// <summary>
/// Fakülte test API'sinin (kurgusal veri, sürüm 2.1.0) salt okunur istemcisi: yalnızca GET. Hata fırlatmaz (isteği
/// yapan iptal etmedikçe); yanıtlar ve adresler loglanmaz. Alınan veri ve "kayıt yok" yanıtı <see cref="OnbellekSuresi"/>
/// boyunca bellekte tutulur; hatalar tutulmaz. Yönlendirme izlenmez, istek yalnızca yapılandırılmış sunucuya gider.
/// </summary>
public sealed class FakulteApiIstemcisi(
    IHttpClientFactory fabrika, FakulteApiAyarlari ayarlar, ILogger<FakulteApiIstemcisi> logger) : IDisposable
{
    public const string HttpIstemciAdi = "fakulte-api";

    public static readonly TimeSpan OnbellekSuresi = TimeSpan.FromMinutes(5);

    private readonly MemoryCache _onbellek = new(new MemoryCacheOptions());

    private int _istekSayisi;

    public Task<FakulteSonucu<FakulteOgrenci>> GetOgrenciAsync(string ogrenciNo, CancellationToken cancellationToken = default) =>
        OgrenciNoGecerli(ogrenciNo)
            ? GetAsync<FakulteOgrenci>("ogrenci/" + ogrenciNo, o => o.Gecerli && o.OgrenciNo == ogrenciNo, cancellationToken)
            : Task.FromResult(new FakulteSonucu<FakulteOgrenci>(FakulteDurumu.Yok, null));

    /// <summary>Danışmanın bilgileri ve öğrencileri; danışman değilse <see cref="FakulteDurumu.Yok"/>.</summary>
    public Task<FakulteSonucu<FakulteDanisman>> GetDanismanAsync(string eposta, CancellationToken cancellationToken = default)
    {
        var anahtar = Eposta(eposta);
        return anahtar is null
            ? Task.FromResult(new FakulteSonucu<FakulteDanisman>(FakulteDurumu.Yok, null))
            : GetAsync<FakulteDanisman>("danisman/" + anahtar,
                d => string.Equals(d.Eposta?.Trim(), anahtar, StringComparison.OrdinalIgnoreCase)
                    && !string.IsNullOrWhiteSpace(d.UnvanAdSoyad)
                    && d.Ogrenciler is not null && d.Ogrenciler.All(o => o is { Gecerli: true }),
                cancellationToken);
    }

    public Task<FakulteSonucu<FakulteAyarlari>> GetAyarlarAsync(CancellationToken cancellationToken = default) =>
        GetAsync<FakulteAyarlari>("ayarlar",
            a => a.Bolumler is not null && a.Bolumler.All(b => b is not null
                && !string.IsNullOrWhiteSpace(b.BirimKod) && !string.IsNullOrWhiteSpace(b.Bolum) && !string.IsNullOrWhiteSpace(b.Fakulte)),
            cancellationToken);

    /// <summary>Bölümün danışmanları; birim kodu tanımlı değilse <see cref="FakulteDurumu.Yok"/>.</summary>
    public Task<FakulteSonucu<FakulteBirimDanismanlari>> GetBirimDanismanlariAsync(
        string birimKod, CancellationToken cancellationToken = default) =>
        birimKod.Length is > 0 and <= 10 && birimKod.All(char.IsAsciiDigit)
            ? GetAsync<FakulteBirimDanismanlari>($"birim/{birimKod}/danismanlar",
                b => b.BirimKod == birimKod && !string.IsNullOrWhiteSpace(b.Bolum) && !string.IsNullOrWhiteSpace(b.Fakulte)
                    && b.Danismanlar is not null && b.Danismanlar.All(d => d is not null && !string.IsNullOrWhiteSpace(d.UnvanAdSoyad)),
                cancellationToken)
            : Task.FromResult(new FakulteSonucu<FakulteBirimDanismanlari>(FakulteDurumu.Yok, null));

    // ---------- Bölüm ve fakülte yardımcıları ----------
    // API'de "bölümün öğrencileri" ucu yoktur: ayarlar → bölümün birim kodu → bölümün danışmanları → her danışmanın
    // öğrencileri. İstekler sırayla atılır, her biri önbelleğe alınır; ilk başarısız istekte durulur. Danışmanı olmayan
    // öğrenci ve öğrencisi olmayan öğretim elemanı bu yolla görülemez.

    /// <summary>
    /// Bölümün danışmanları (e-postası olanlar). Böyle bir bölüm yoksa <see cref="FakulteDurumu.Yok"/>. Listede
    /// yalnızca danışmanlık öğrencisi olan öğretim elemanları vardır.
    /// </summary>
    public async Task<FakulteSonucu<IReadOnlyList<FakulteBirimDanismani>>> GetBolumDanismanlariAsync(
        string? bolum, string? fakulte, CancellationToken cancellationToken = default)
    {
        var (durum, bolumler) = await BolumleriSecAsync(b => BolumMu(b, bolum, fakulte), cancellationToken);
        if (durum != FakulteDurumu.Var)
        {
            return new(durum, null);
        }

        var (danismanDurumu, danismanlar) = await DanismanlarAsync(bolumler, cancellationToken);
        return new(danismanDurumu, danismanlar);
    }

    /// <summary>Bölümün öğrencileri (numaraya göre tekil ve sıralı, danışman bilgisiyle).</summary>
    public Task<FakulteSonucu<IReadOnlyList<FakulteOgrenci>>> GetBolumOgrencileriAsync(
        string? bolum, string? fakulte, CancellationToken cancellationToken = default) =>
        OgrencileriBirlestirAsync(b => BolumMu(b, bolum, fakulte),
            o => Esit(FakulteKurallari.BolumAdi(o.Bolum), bolum) && (string.IsNullOrEmpty(fakulte) || Esit(o.Fakulte, fakulte)),
            cancellationToken);

    /// <summary>Fakültenin bütün bölümlerinin öğrencileri (numaraya göre tekil ve sıralı, danışman bilgisiyle).</summary>
    public Task<FakulteSonucu<IReadOnlyList<FakulteOgrenci>>> GetFakulteOgrencileriAsync(
        string? fakulte, CancellationToken cancellationToken = default) =>
        OgrencileriBirlestirAsync(b => Esit(b.Fakulte, fakulte), o => Esit(o.Fakulte, fakulte), cancellationToken);

    /// <summary>Danışman e-postası adrese girecek biçimdeyse küçük harfli hâli, değilse null.</summary>
    public static string? Eposta(string? eposta)
    {
        var deger = eposta?.Trim().ToLowerInvariant();
        return deger is { Length: >= 3 and <= 254 } && deger.Count(c => c == '@') == 1
            && deger[0] != '@' && deger[^1] != '@'
            && deger.All(c => char.IsAsciiLetterLower(c) || char.IsAsciiDigit(c) || c is '.' or '_' or '-' or '@')
            ? deger
            : null;
    }

    private static bool OgrenciNoGecerli(string ogrenciNo) =>
        ogrenciNo.Length is >= 5 and <= 15 && ogrenciNo.All(char.IsAsciiDigit);

    private static bool Esit(string? a, string? b) =>
        !string.IsNullOrWhiteSpace(a) && !string.IsNullOrWhiteSpace(b) && string.Equals(a.Trim(), b.Trim(), StringComparison.Ordinal);

    private static bool BolumMu(FakulteBolumAyari ayar, string? bolum, string? fakulte) =>
        Esit(FakulteKurallari.BolumAdi(ayar.Bolum), bolum)
        && (string.IsNullOrEmpty(fakulte) || Esit(ayar.Fakulte, fakulte));

    private async Task<(FakulteDurumu, IReadOnlyList<FakulteBolumAyari>)> BolumleriSecAsync(
        Func<FakulteBolumAyari, bool> secim, CancellationToken cancellationToken)
    {
        var ayarlar = await GetAyarlarAsync(cancellationToken);
        if (ayarlar.Veri is null)
        {
            return (ayarlar.Durum, []);
        }

        var secilen = ayarlar.Veri.Bolumler.Where(secim).ToList();
        return (secilen.Count == 0 ? FakulteDurumu.Yok : FakulteDurumu.Var, secilen);
    }

    private async Task<(FakulteDurumu, IReadOnlyList<FakulteBirimDanismani>?)> DanismanlarAsync(
        IReadOnlyList<FakulteBolumAyari> bolumler, CancellationToken cancellationToken)
    {
        var danismanlar = new Dictionary<string, FakulteBirimDanismani>(StringComparer.Ordinal);
        foreach (var bolum in bolumler)
        {
            var sonuc = await GetBirimDanismanlariAsync(bolum.BirimKod.Trim(), cancellationToken);
            if (sonuc.Basarisiz)
            {
                return (sonuc.Durum, null);
            }

            foreach (var danisman in sonuc.Veri?.Danismanlar ?? [])
            {
                if (Eposta(danisman.Eposta) is { } eposta)
                {
                    danismanlar.TryAdd(eposta, danisman with { Eposta = eposta });
                }
            }
        }

        return (FakulteDurumu.Var, [.. danismanlar.Values]);
    }

    private async Task<FakulteSonucu<IReadOnlyList<FakulteOgrenci>>> OgrencileriBirlestirAsync(
        Func<FakulteBolumAyari, bool> bolumSecimi, Func<FakulteOgrenci, bool> ogrenciSecimi, CancellationToken cancellationToken)
    {
        var (durum, bolumler) = await BolumleriSecAsync(bolumSecimi, cancellationToken);
        if (durum != FakulteDurumu.Var)
        {
            return new(durum, null);
        }

        var (danismanDurumu, danismanlar) = await DanismanlarAsync(bolumler, cancellationToken);
        if (danismanlar is null)
        {
            return new(danismanDurumu, null);
        }

        var ogrenciler = new SortedDictionary<string, FakulteOgrenci>(StringComparer.Ordinal);
        foreach (var danisman in danismanlar)
        {
            var liste = await GetDanismanAsync(danisman.Eposta!, cancellationToken);
            if (liste.Basarisiz)
            {
                return new(liste.Durum, null);
            }

            var ad = liste.Veri?.UnvanAdSoyad.Trim() is { Length: > 0 } unvanAd ? unvanAd : danisman.UnvanAdSoyad.Trim();
            foreach (var ogrenci in liste.Veri?.Ogrenciler.Where(ogrenciSecimi) ?? [])
            {
                ogrenciler.TryAdd(ogrenci.OgrenciNo, ogrenci with { Danisman = ad, DanismanEposta = danisman.Eposta });
            }
        }

        return new(FakulteDurumu.Var, [.. ogrenciler.Values]);
    }

    public void Dispose() => _onbellek.Dispose();

    /// <summary>
    /// Durum ayrımı: 200 ve sözleşmeye uyan gövde → Var; 404 → Yok; bağlantı hatası, zaman aşımı ve 5xx → Ulasilamiyor;
    /// diğer her durum kodu (ör. 422, 3xx) ve sözleşmeye uymayan gövde → SozlesmeUyusmuyor. Yol, adres ve gövde loglanmaz;
    /// yalnızca durum kodu veya hata türü.
    /// </summary>
    private async Task<FakulteSonucu<T>> GetAsync<T>(string yol, Func<T, bool> gecerli, CancellationToken cancellationToken)
        where T : class
    {
        if (!ayarlar.Etkin)
        {
            return new(FakulteDurumu.Ulasilamiyor, null);
        }

        if (_onbellek.TryGetValue(yol, out FakulteSonucu<T> saklanan))
        {
            return saklanan;
        }

        // Yalnızca sayaç (Debug): hangi veri istendiği loglanmaz.
        logger.LogDebug("Fakülte API isteği sayısı: {Sayi}.", Interlocked.Increment(ref _istekSayisi));
        try
        {
            using var istemci = fabrika.CreateClient(HttpIstemciAdi);
            using var yanit = await istemci.GetAsync(yol, cancellationToken);
            var kod = (int)yanit.StatusCode;
            if (yanit.StatusCode == HttpStatusCode.NotFound)
            {
                return _onbellek.Set(yol, new FakulteSonucu<T>(FakulteDurumu.Yok, null), OnbellekSuresi);
            }

            if (kod >= 500)
            {
                logger.LogWarning("Fakülte verisine ulaşılamadı: HTTP {Durum}.", kod);
                return new(FakulteDurumu.Ulasilamiyor, null);
            }

            if (yanit.StatusCode != HttpStatusCode.OK)
            {
                logger.LogError("Fakülte API sözleşmesi uyuşmuyor: HTTP {Durum}.", kod);
                return new(FakulteDurumu.SozlesmeUyusmuyor, null);
            }

            var veri = await yanit.Content.ReadFromJsonAsync<T>(cancellationToken);
            if (veri is null || !gecerli(veri))
            {
                logger.LogError("Fakülte API sözleşmesi uyuşmuyor: beklenmeyen yanıt gövdesi.");
                return new(FakulteDurumu.SozlesmeUyusmuyor, null);
            }

            return _onbellek.Set(yol, new FakulteSonucu<T>(FakulteDurumu.Var, veri), OnbellekSuresi);
        }
        catch (Exception ex) when (ex is JsonException or NotSupportedException)
        {
            logger.LogError("Fakülte API sözleşmesi uyuşmuyor: {Hata}.", ex.GetType().Name);
            return new(FakulteDurumu.SozlesmeUyusmuyor, null);
        }
        catch (Exception ex) when (ex is HttpRequestException or InvalidOperationException
            || (ex is OperationCanceledException && !cancellationToken.IsCancellationRequested))
        {
            // Yalnızca hata türü loglanır (adres ve yanıt gövdesi yazılmaz).
            logger.LogWarning("Fakülte verisine ulaşılamadı: {Hata}.", ex.GetType().Name);
            return new(FakulteDurumu.Ulasilamiyor, null);
        }
    }
}


/// <summary>Fakülte istemcisinden çıkan her isteğin yapılandırılmış https sunucusuna giden bir GET olduğunu denetler.</summary>
public sealed class FakulteApiKorumasi(FakulteApiAyarlari ayarlar) : DelegatingHandler
{
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var hedef = request.RequestUri;
        var izinli = ayarlar.Adres;
        return izinli is not null && request.Method == HttpMethod.Get && hedef is { IsAbsoluteUri: true }
            && hedef.Scheme == Uri.UriSchemeHttps && hedef.Port == izinli.Port
            && string.Equals(hedef.Host, izinli.Host, StringComparison.OrdinalIgnoreCase)
            ? base.SendAsync(request, cancellationToken)
            : throw new HttpRequestException("Fakülte istemcisi yalnızca yapılandırılmış API sunucusuna GET isteği atabilir.");
    }
}

public static class FakulteApiUzantilari
{
    /// <summary>Ayarları, korumalı HTTP istemcisini ve <see cref="FakulteApiIstemcisi"/>'ni kaydeder.</summary>
    public static IServiceCollection AddFakulteApi(this IServiceCollection services)
    {
        services.AddSingleton(sp => FakulteApiAyarlari.Oku(sp.GetRequiredService<IConfiguration>(),
            sp.GetRequiredService<IHostEnvironment>()));
        services.AddTransient<FakulteApiKorumasi>();
        services.AddHttpClient(FakulteApiIstemcisi.HttpIstemciAdi, (sp, client) =>
            {
                var ayarlar = sp.GetRequiredService<FakulteApiAyarlari>();
                client.BaseAddress = ayarlar.Adres;
                client.Timeout = ayarlar.ZamanAsimi;
                client.MaxResponseContentBufferSize = 1024 * 1024;
            })
            .ConfigurePrimaryHttpMessageHandler(() => new SocketsHttpHandler { AllowAutoRedirect = false, UseCookies = false })
            .AddHttpMessageHandler<FakulteApiKorumasi>()
            .RemoveAllLoggers();
        services.AddSingleton<FakulteApiIstemcisi>();
        return services;
    }
}
