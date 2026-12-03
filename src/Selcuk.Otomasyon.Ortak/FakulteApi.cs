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

    /// <summary>API "böyle bir kayıt yok" dedi (404).</summary>
    Yok,

    /// <summary>Kapalı, zaman aşımı, beklenmeyen durum kodu veya okunamayan yanıt.</summary>
    Ulasilamiyor,
}

/// <summary>İstemcinin sonucu: istemci hata fırlatmaz; <see cref="Veri"/> yalnızca <see cref="FakulteDurumu.Var"/> iken dolu.</summary>
public readonly record struct FakulteSonucu<T>(FakulteDurumu Durum, T? Veri) where T : class;

public sealed record FakulteOgrenci(
    [property: JsonRequired, JsonPropertyName("ogrenci_no")] string OgrenciNo,
    [property: JsonRequired, JsonPropertyName("ad_soyad")] string AdSoyad,
    [property: JsonRequired, JsonPropertyName("fakulte")] string Fakulte,
    [property: JsonRequired, JsonPropertyName("bolum")] string Bolum,
    [property: JsonRequired, JsonPropertyName("sinif")] int Sinif,
    [property: JsonRequired, JsonPropertyName("gano")] decimal Gano,
    [property: JsonRequired, JsonPropertyName("mezun_olabilir")] bool MezunOlabilir,
    [property: JsonRequired, JsonPropertyName("ogrenim_durumu")] string OgrenimDurumu,
    [property: JsonPropertyName("danisman_sicil")] string? DanismanSicil = null,
    [property: JsonPropertyName("danisman")] string? Danisman = null)
{
    internal bool Gecerli => new[] { OgrenciNo, AdSoyad, Fakulte, Bolum, OgrenimDurumu }.All(d => !string.IsNullOrWhiteSpace(d));
}

public sealed record FakulteDanismanListesi(
    [property: JsonRequired, JsonPropertyName("danisman_sicil")] string DanismanSicil,
    [property: JsonPropertyName("danisman")] string? Danisman,
    [property: JsonRequired, JsonPropertyName("ogrenciler")] IReadOnlyList<FakulteOgrenci> Ogrenciler);

public sealed record FakultePersonel(
    [property: JsonRequired, JsonPropertyName("sicil")] string Sicil,
    [property: JsonRequired, JsonPropertyName("unvan")] string Unvan,
    [property: JsonRequired, JsonPropertyName("ad_soyad")] string AdSoyad);

public sealed record FakulteBirim(
    [property: JsonRequired, JsonPropertyName("birimkod")] string BirimKod,
    [property: JsonRequired, JsonPropertyName("birim_adi")] string BirimAdi,
    [property: JsonRequired, JsonPropertyName("fakulte")] string Fakulte,
    [property: JsonPropertyName("personel")] IReadOnlyList<FakultePersonel>? Personel = null);

/// <summary>
/// Fakülte test API'sinin (kurgusal veri) salt okunur istemcisi: yalnızca GET. Hata fırlatmaz (isteği yapan iptal
/// etmedikçe); yanıtlar ve adresler loglanmaz. Alınan veri ve "kayıt yok" yanıtı <see cref="OnbellekSuresi"/> boyunca
/// bellekte tutulur; hatalar tutulmaz. Yönlendirme izlenmez, istek yalnızca yapılandırılmış sunucuya gider.
/// </summary>
public sealed class FakulteApiIstemcisi(
    IHttpClientFactory fabrika, FakulteApiAyarlari ayarlar, ILogger<FakulteApiIstemcisi> logger) : IDisposable
{
    public const string HttpIstemciAdi = "fakulte-api";

    public static readonly TimeSpan OnbellekSuresi = TimeSpan.FromMinutes(5);

    private readonly MemoryCache _onbellek = new(new MemoryCacheOptions());

    private int _istekSayisi;

    public Task<FakulteSonucu<FakulteOgrenci>> GetOgrenciAsync(string ogrenciNo, CancellationToken cancellationToken = default) =>
        GetAsync<FakulteOgrenci>("ogrenci/", ogrenciNo, string.Empty,
            o => o.Gecerli && o.OgrenciNo == ogrenciNo, cancellationToken);

    public Task<FakulteSonucu<FakulteDanismanListesi>> GetDanismanOgrencileriAsync(
        string sicil, CancellationToken cancellationToken = default) =>
        GetAsync<FakulteDanismanListesi>("danisman/", sicil, "/ogrenciler",
            l => l.DanismanSicil == sicil && l.Ogrenciler is not null && l.Ogrenciler.All(o => o is { Gecerli: true }),
            cancellationToken);

    public Task<FakulteSonucu<IReadOnlyList<FakulteBirim>>> GetBirimlerAsync(CancellationToken cancellationToken = default) =>
        GetAsync<IReadOnlyList<FakulteBirim>>("birimler", null, string.Empty,
            l => l.All(b => b is not null && !string.IsNullOrWhiteSpace(b.BirimKod)), cancellationToken);

    public Task<FakulteSonucu<FakulteBirim>> GetBirimPersoneliAsync(string birimKod, CancellationToken cancellationToken = default) =>
        GetAsync<FakulteBirim>("birim/", birimKod, "/personel",
            b => b.Personel is not null && b.Personel.All(p => p is not null && !string.IsNullOrWhiteSpace(p.Sicil)
                && !string.IsNullOrWhiteSpace(p.Unvan) && !string.IsNullOrWhiteSpace(p.AdSoyad)),
            cancellationToken);

    // ---------- Bölüm ve fakülte yardımcıları ----------
    // API'de "bölümün öğrencileri" ucu yoktur: birimin akademik personelinin danışmanlık listeleri birleştirilir.
    // İstekler sırayla atılır, her biri önbelleğe alınır; ilk ulaşılamayan istekte durulur. Danışmanı olmayan öğrenci
    // bu yolla görülemez.

    /// <summary>Bölümün birimindeki akademik personel. Böyle bir birim yoksa <see cref="FakulteDurumu.Yok"/>.</summary>
    public async Task<FakulteSonucu<IReadOnlyList<FakultePersonel>>> GetBolumAkademikPersoneliAsync(
        string? bolum, string? fakulte, CancellationToken cancellationToken = default)
    {
        var (durum, birimler) = await BirimleriSecAsync(b => BolumBirimi(b, bolum, fakulte), cancellationToken);
        if (durum != FakulteDurumu.Var)
        {
            return new(durum, null);
        }

        var (personelDurumu, personel) = await AkademisyenlerAsync(birimler, cancellationToken);
        return new(personelDurumu, personel);
    }

    /// <summary>Bölümün öğrencileri (numaraya göre tekil ve sıralı, danışman bilgisiyle).</summary>
    public Task<FakulteSonucu<IReadOnlyList<FakulteOgrenci>>> GetBolumOgrencileriAsync(
        string? bolum, string? fakulte, CancellationToken cancellationToken = default) =>
        OgrencileriBirlestirAsync(b => BolumBirimi(b, bolum, fakulte),
            o => Esit(FakulteKurallari.BolumAdi(o.Bolum), bolum) && (string.IsNullOrEmpty(fakulte) || Esit(o.Fakulte, fakulte)),
            cancellationToken);

    /// <summary>Fakültenin bütün birimlerinin öğrencileri (numaraya göre tekil ve sıralı, danışman bilgisiyle).</summary>
    public Task<FakulteSonucu<IReadOnlyList<FakulteOgrenci>>> GetFakulteOgrencileriAsync(
        string? fakulte, CancellationToken cancellationToken = default) =>
        OgrencileriBirlestirAsync(b => Esit(b.Fakulte, fakulte), o => Esit(o.Fakulte, fakulte), cancellationToken);

    private static bool Esit(string? a, string? b) =>
        !string.IsNullOrWhiteSpace(a) && !string.IsNullOrWhiteSpace(b) && string.Equals(a.Trim(), b.Trim(), StringComparison.Ordinal);

    private static bool BolumBirimi(FakulteBirim birim, string? bolum, string? fakulte) =>
        Esit(FakulteKurallari.BirimdenBolum(birim.BirimAdi), bolum)
        && (string.IsNullOrEmpty(fakulte) || Esit(birim.Fakulte, fakulte));

    private async Task<(FakulteDurumu, IReadOnlyList<FakulteBirim>)> BirimleriSecAsync(
        Func<FakulteBirim, bool> secim, CancellationToken cancellationToken)
    {
        var birimler = await GetBirimlerAsync(cancellationToken);
        if (birimler.Veri is null)
        {
            return (birimler.Durum, []);
        }

        var secilen = birimler.Veri.Where(b => b.BirimAdi is not null && b.Fakulte is not null && secim(b)).ToList();
        return (secilen.Count == 0 ? FakulteDurumu.Yok : FakulteDurumu.Var, secilen);
    }

    private async Task<(FakulteDurumu, IReadOnlyList<FakultePersonel>?)> AkademisyenlerAsync(
        IReadOnlyList<FakulteBirim> birimler, CancellationToken cancellationToken)
    {
        var akademisyenler = new Dictionary<string, FakultePersonel>(StringComparer.Ordinal);
        foreach (var birim in birimler)
        {
            var sonuc = await GetBirimPersoneliAsync(birim.BirimKod, cancellationToken);
            if (sonuc.Durum == FakulteDurumu.Ulasilamiyor)
            {
                return (FakulteDurumu.Ulasilamiyor, null);
            }

            foreach (var personel in sonuc.Veri?.Personel?.Where(p => FakulteKurallari.AkademikMi(p.Unvan)) ?? [])
            {
                akademisyenler.TryAdd(personel.Sicil, personel);
            }
        }

        return (FakulteDurumu.Var, [.. akademisyenler.Values]);
    }

    private async Task<FakulteSonucu<IReadOnlyList<FakulteOgrenci>>> OgrencileriBirlestirAsync(
        Func<FakulteBirim, bool> birimSecimi, Func<FakulteOgrenci, bool> ogrenciSecimi, CancellationToken cancellationToken)
    {
        var (durum, birimler) = await BirimleriSecAsync(birimSecimi, cancellationToken);
        if (durum != FakulteDurumu.Var)
        {
            return new(durum, null);
        }

        var (personelDurumu, akademisyenler) = await AkademisyenlerAsync(birimler, cancellationToken);
        if (akademisyenler is null)
        {
            return new(personelDurumu, null);
        }

        var ogrenciler = new SortedDictionary<string, FakulteOgrenci>(StringComparer.Ordinal);
        foreach (var akademisyen in akademisyenler)
        {
            var liste = await GetDanismanOgrencileriAsync(akademisyen.Sicil, cancellationToken);
            if (liste.Durum == FakulteDurumu.Ulasilamiyor)
            {
                return new(FakulteDurumu.Ulasilamiyor, null);
            }

            var danisman = liste.Veri?.Danisman?.Trim() is { Length: > 0 } ad
                ? ad
                : $"{akademisyen.Unvan.Trim()} {akademisyen.AdSoyad.Trim()}";
            foreach (var ogrenci in liste.Veri?.Ogrenciler.Where(ogrenciSecimi) ?? [])
            {
                ogrenciler.TryAdd(ogrenci.OgrenciNo, ogrenci with { DanismanSicil = akademisyen.Sicil, Danisman = danisman });
            }
        }

        return new(FakulteDurumu.Var, [.. ogrenciler.Values]);
    }

    public void Dispose() => _onbellek.Dispose();

    private async Task<FakulteSonucu<T>> GetAsync<T>(string onek, string? kimlik, string sonek, Func<T, bool> gecerli,
        CancellationToken cancellationToken)
        where T : class
    {
        if (!ayarlar.Etkin)
        {
            return new(FakulteDurumu.Ulasilamiyor, null);
        }

        // Adrese yalnızca harf ve rakamdan oluşan kimlik girer.
        if (kimlik is not null && (kimlik.Length is 0 or > 32 || !kimlik.All(char.IsAsciiLetterOrDigit)))
        {
            return new(FakulteDurumu.Yok, null);
        }

        var yol = onek + kimlik + sonek;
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
            if (yanit.StatusCode == HttpStatusCode.NotFound)
            {
                return _onbellek.Set(yol, new FakulteSonucu<T>(FakulteDurumu.Yok, null), OnbellekSuresi);
            }

            if (yanit.StatusCode != HttpStatusCode.OK)
            {
                logger.LogWarning("Fakülte verisi alınamadı: HTTP {Durum}.", (int)yanit.StatusCode);
                return new(FakulteDurumu.Ulasilamiyor, null);
            }

            var veri = await yanit.Content.ReadFromJsonAsync<T>(cancellationToken);
            if (veri is null || !gecerli(veri))
            {
                logger.LogWarning("Fakülte verisi alınamadı: beklenmeyen yanıt.");
                return new(FakulteDurumu.Ulasilamiyor, null);
            }

            return _onbellek.Set(yol, new FakulteSonucu<T>(FakulteDurumu.Var, veri), OnbellekSuresi);
        }
        catch (Exception ex) when (ex is HttpRequestException or OperationCanceledException or JsonException
            or NotSupportedException or InvalidOperationException
            && !cancellationToken.IsCancellationRequested)
        {
            // Yalnızca hata türü loglanır (adres ve yanıt gövdesi yazılmaz).
            logger.LogWarning("Fakülte verisi alınamadı: {Hata}.", ex.GetType().Name);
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
