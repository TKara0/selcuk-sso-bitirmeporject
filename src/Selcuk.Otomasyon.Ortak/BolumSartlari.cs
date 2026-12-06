using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Selcuk.Istemci.Ortak;
using Selcuk.Sartlar;

namespace Selcuk.Otomasyon.Ortak;

/// <summary>
/// Bölüm bazında şart değerlerinin okunması (R20). Varsayılan değerler otomasyonun appsettings'indedir; bölüm başkanı
/// kendi bölümü için bir değeri kimlik sunucusunda (Bölüm yönetimi &gt; Şart değerleri) değiştirebilir. Otomasyon bu
/// değerleri kimlik sunucusunun korumalı okuma ucundan alır (client_credentials, kapsam bolum-ayarlari.oku;
/// yalnızca kendi uygulamasının değerleri) ve kayıt bazında uygular: her kayıt kendi bölümünün değeriyle değerlendirilir.
/// Okuma yalnızca VeriKaynagi:Mod "Mock" değilse, kimlik sunucusu adresi ve istemci secret'ı varsa yapılır; Mock modunda
/// ve secret'sız testlerde hiç ağa çıkılmaz. Kimlik sunucusuna ulaşılamazsa varsayılan değerler kullanılır ve ekranda
/// "varsayılan değerler kullanılıyor" notu görünür; otomasyon çökmez.
/// </summary>
public sealed class BolumSartAyarlari
{
    public const string HttpIstemciAdi = "bolum-sartlari";

    /// <summary>Makine token'ının kapsamı (kimlik sunucusundaki Istemciler.BolumAyarlariOkuKapsami ile aynı).</summary>
    public const string OkuKapsami = "bolum-ayarlari.oku";

    /// <summary>Kimlik sunucusunun kök adresi ("Kimlik:Authority"; yalnızca https veya http://127.0.0.1); yoksa null.</summary>
    public Uri? Kimlik { get; init; }

    public string? ClientId { get; init; }

    public string? ClientSecret { get; init; }

    /// <summary>Bu otomasyonun katalogdaki şart tanımı; bölüme göre değiştirilebilen şartı yoksa null.</summary>
    public UygulamaSartlari? Katalog { get; init; }

    /// <summary>Okuma açık mı: Mock modunda değil, adres ve secret var, bölüme göre değişen şart var.</summary>
    public bool Etkin { get; init; }

    public static BolumSartAyarlari Oku(IConfiguration configuration, VeriKaynagiAyarlari veriKaynagi)
    {
        var clientId = configuration["Kimlik:ClientId"];
        var katalog = SartKatalogu.Bul(clientId) is { DegistirilebilirVar: true } k ? k : null;
        var kimlik = KimlikSunucusuBilgisi.Koku(configuration["Kimlik:Authority"]) is { } kok ? new Uri(kok) : null;
        var secret = configuration["Kimlik:ClientSecret"];
        return new BolumSartAyarlari
        {
            Kimlik = kimlik,
            ClientId = clientId,
            ClientSecret = secret,
            Katalog = katalog,
            Etkin = !string.Equals(veriKaynagi.Mod, VeriKaynagiAyarlari.MockModu, StringComparison.Ordinal)
                && katalog is not null && kimlik is not null && !string.IsNullOrEmpty(secret),
        };
    }
}

/// <summary>Bir bölümün okunan şart değerleri; Alindi false ise kimlik sunucusuna ulaşılamadı (varsayılana düşülür).</summary>
public sealed record BolumSartDegerleri(IReadOnlyDictionary<string, string> Degerler, bool Alindi)
{
    public static readonly BolumSartDegerleri Bos = new(new Dictionary<string, string>(), Alindi: true);

    public static readonly BolumSartDegerleri Ulasilamadi = new(new Dictionary<string, string>(), Alindi: false);
}

/// <summary>
/// Bölüm şart değerlerinin kimlik sunucusundan okunması ve önbelleği (uygulama genelinde tek örnek). Başarılı okuma 5 dakika,
/// ulaşılamayan okuma 30 saniye saklanır (kimlik sunucusu kapalıyken her istek zaman aşımını beklemesin). Önbellek
/// <see cref="Gecersiz"/> ile bölüm bazında hemen geçersiz kılınabilir; ayrı bir süreç olan kimlik sunucusu bunu
/// tetikleyemediği için bir değişiklik otomasyona en geç <see cref="Sure"/> sonra ulaşır (docs/DECISIONS.md).
/// </summary>
public sealed class BolumSartDeposu(
    BolumSartAyarlari ayarlar, IHttpClientFactory httpClientFactory, TimeProvider zaman, ILogger<BolumSartDeposu> logger)
{
    public static readonly TimeSpan Sure = TimeSpan.FromMinutes(5);

    public static readonly TimeSpan UlasilamadiSuresi = TimeSpan.FromSeconds(30);

    private sealed record Kayit(BolumSartDegerleri Degerler, DateTimeOffset Bitis);

    private sealed record Belirtec(string Deger, DateTimeOffset Bitis);

    private readonly ConcurrentDictionary<(string Fakulte, string Bolum), Lazy<Task<Kayit>>> onbellek = new();
    private readonly SemaphoreSlim belirtecKilidi = new(1, 1);
    private Belirtec? belirtec;

    public bool Etkin => ayarlar.Etkin;

    public async Task<BolumSartDegerleri> AlAsync(string fakulte, string bolum)
    {
        if (!Etkin)
        {
            return BolumSartDegerleri.Bos;
        }

        var anahtar = (fakulte, bolum);
        var lazy = onbellek.GetOrAdd(anahtar, _ => Yeni(fakulte, bolum));
        // Süresi dolan kayıt tek bir yeni okumayla değiştirilir; eşzamanlı istekler aynı okumayı paylaşır.
        if (lazy.IsValueCreated && lazy.Value.IsCompletedSuccessfully && lazy.Value.Result.Bitis <= zaman.GetUtcNow())
        {
            var yeni = Yeni(fakulte, bolum);
            lazy = onbellek.TryUpdate(anahtar, yeni, lazy) ? yeni : onbellek.GetOrAdd(anahtar, yeni);
        }

        return (await lazy.Value).Degerler;
    }

    private Lazy<Task<Kayit>> Yeni(string fakulte, string bolum) => new(() => OkuAsync(fakulte, bolum));

    /// <summary>Bir bölümün önbelleğini hemen geçersiz kılar (sonraki okuma kimlik sunucusuna gider).</summary>
    public void Gecersiz(string fakulte, string bolum) => onbellek.TryRemove((fakulte, bolum), out _);

    /// <summary>Bütün bölümlerin önbelleğini geçersiz kılar.</summary>
    public void TumunuGecersizKil() => onbellek.Clear();

    private async Task<Kayit> OkuAsync(string fakulte, string bolum)
    {
        BolumSartDegerleri? alinan = null;
        try
        {
            alinan = await GetirAsync(fakulte, bolum);
        }
        catch (Exception ex)
        {
            // Önbellekteki görev hiçbir zaman hata durumuna düşmez; yalnızca hata türü loglanır.
            logger.LogWarning("Bölüm şart değerleri alınamadı: {Hata}.", ex.GetType().Name);
        }

        var degerler = alinan ?? BolumSartDegerleri.Ulasilamadi;
        return new Kayit(degerler, zaman.GetUtcNow() + (degerler.Alindi ? Sure : UlasilamadiSuresi));
    }

    private async Task<BolumSartDegerleri?> GetirAsync(string fakulte, string bolum)
    {
        try
        {
            for (var deneme = 0; deneme < 2; deneme++)
            {
                var token = await TokenAsync(yenile: deneme > 0);
                if (token is null)
                {
                    return null;
                }

                var yol = $"api/bolum-sartlari/{Uri.EscapeDataString(ayarlar.ClientId!)}"
                    + $"?fakulte={Uri.EscapeDataString(fakulte)}&bolum={Uri.EscapeDataString(bolum)}";
                using var istek = new HttpRequestMessage(HttpMethod.Get, new Uri(ayarlar.Kimlik!, yol));
                istek.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
                using var yanit = await httpClientFactory.CreateClient(BolumSartAyarlari.HttpIstemciAdi).SendAsync(istek);
                if (yanit.StatusCode == HttpStatusCode.Unauthorized && deneme == 0)
                {
                    continue; // token geçersizleşmiş olabilir: bir kez yenilenip tekrar denenir
                }

                if (!yanit.IsSuccessStatusCode)
                {
                    logger.LogWarning("Bölüm şart değerleri alınamadı: HTTP {Durum}.", (int)yanit.StatusCode);
                    return null;
                }

                var govde = await yanit.Content.ReadFromJsonAsync<Yanit>(OtomasyonApiIstemcisi.JsonAyarlari);
                return Dogrula(govde?.Degerler);
            }
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException or NotSupportedException)
        {
            // Yalnızca hata türü loglanır (adres, token ve yanıt gövdesi yazılmaz).
            logger.LogWarning("Bölüm şart değerleri alınamadı: {Hata}.", ex.GetType().Name);
        }

        return null;
    }

    private sealed record Yanit(Dictionary<string, string>? Degerler);

    /// <summary>
    /// Yanıttaki her değer katalogla yeniden doğrulanır: bilinmeyen anahtar, değiştirilemeyen şart veya sınır dışı değer
    /// yok sayılır (varsayılan kalır). Kimlik sunucusuna körü körüne güvenilmez.
    /// </summary>
    private BolumSartDegerleri Dogrula(Dictionary<string, string>? gelen)
    {
        var temiz = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var (anahtar, deger) in gelen ?? [])
        {
            if (SartKatalogu.BulSart(ayarlar.ClientId, anahtar) is { } sart && SartKatalogu.SaklananGecerli(sart, deger, out var normal))
            {
                temiz[anahtar] = normal!;
            }
        }

        return new BolumSartDegerleri(temiz, Alindi: true);
    }

    private async Task<string?> TokenAsync(bool yenile)
    {
        await belirtecKilidi.WaitAsync();
        try
        {
            if (!yenile && belirtec is { } mevcut && mevcut.Bitis > zaman.GetUtcNow().AddMinutes(1))
            {
                return mevcut.Deger;
            }

            using var istek = new HttpRequestMessage(HttpMethod.Post, new Uri(ayarlar.Kimlik!, "connect/token"))
            {
                Content = new FormUrlEncodedContent(new Dictionary<string, string>
                {
                    ["grant_type"] = "client_credentials",
                    ["client_id"] = ayarlar.ClientId!,
                    ["client_secret"] = ayarlar.ClientSecret!,
                    ["scope"] = BolumSartAyarlari.OkuKapsami,
                }),
            };
            using var yanit = await httpClientFactory.CreateClient(BolumSartAyarlari.HttpIstemciAdi).SendAsync(istek);
            if (!yanit.IsSuccessStatusCode)
            {
                logger.LogWarning("Bölüm şart değerleri için token alınamadı: HTTP {Durum}.", (int)yanit.StatusCode);
                belirtec = null;
                return null;
            }

            using var json = JsonDocument.Parse(await yanit.Content.ReadAsStringAsync());
            var kok = json.RootElement;
            if (!kok.TryGetProperty("access_token", out var at) || at.GetString() is not { Length: > 0 } token)
            {
                return null;
            }

            var saniye = kok.TryGetProperty("expires_in", out var sure) && sure.TryGetInt32(out var s) ? s : 300;
            belirtec = new Belirtec(token, zaman.GetUtcNow().AddSeconds(saniye));
            return token;
        }
        finally
        {
            belirtecKilidi.Release();
        }
    }
}

/// <summary>Bir istekte şart değerlerinden herhangi biri alınamadıysa ekranda "varsayılan değerler kullanılıyor" notu için.</summary>
public sealed class BolumSartDurumu
{
    public bool VarsayilanaDusuldu { get; internal set; }

    public const string Mesaj = "Bölüm şart değerleri alınamadı; varsayılan değerler kullanılıyor.";
}

/// <summary>
/// Bir otomasyonun şart değerleri, bir istek için: varsayılan (appsettings) artı yüklenen bölümlerin değerleri.
/// Sayfa OnGet'te <see cref="YukleAsync"/> ile bölümleri yükler; sayfa ve kayıtlar <see cref="Icin"/> ile her bölümün
/// değerini okur (yüklenmemiş veya değeri olmayan bölüm = varsayılan).
/// </summary>
public sealed class BolumSartlari<T>(
    IOptions<T> varsayilan, string ayarBolumu, IConfiguration configuration, BolumSartDeposu depo, BolumSartDurumu durum,
    IHttpContextAccessor httpContextAccessor, ILogger<BolumSartlari<T>> logger)
    where T : class, IDogrulanabilirAyar
{
    private readonly Dictionary<(string, string), (T Sartlar, IReadOnlySet<string> Degisenler)> yuklenenler = [];

    /// <summary>appsettings'teki varsayılan değerler.</summary>
    public T Varsayilan => varsayilan.Value;

    /// <summary>Giriş yapmış kullanıcının kendi bölümü (id_token'daki fakulte ve bolum claim'leri).</summary>
    private (string? Fakulte, string? Bolum) Kullanici =>
        httpContextAccessor.HttpContext?.User is { } u ? (KullaniciKapsami.Oku(u).Fakulte, KullaniciKapsami.Oku(u).Bolum) : (null, null);

    /// <summary>Kullanıcının kendi bölümünün değerleri (sayfa başındaki "şart notu" için).</summary>
    public T Sayfa => Icin(Kullanici.Fakulte, Kullanici.Bolum);

    /// <summary>Kullanıcının bölümünde bu anahtarlardan biri bölüm değeri mi.</summary>
    public bool SayfaOzel(params string[] anahtarlar) => Ozel(Kullanici.Fakulte, Kullanici.Bolum, anahtarlar);

    /// <summary>
    /// Kullanıcının kendi bölümünü ve verilen kayıtların bölümlerini yükler (aynı bölüm bir kez). Okuma kapalıysa
    /// (Mock modu, secret yok) hiçbir şey yapmaz. Ulaşılamayan bölüm varsayılana düşer ve nota işaret edilir.
    /// </summary>
    public async Task YukleAsync(IEnumerable<(string? Fakulte, string? Bolum)> birimler, CancellationToken cancellationToken = default)
    {
        if (!depo.Etkin)
        {
            return;
        }

        var istenenler = birimler.Append(Kullanici)
            .Where(b => !string.IsNullOrWhiteSpace(b.Fakulte) && !string.IsNullOrWhiteSpace(b.Bolum))
            .Select(b => (Fakulte: b.Fakulte!, Bolum: b.Bolum!)).Distinct().Where(b => !yuklenenler.ContainsKey(b)).ToList();
        var sonuclar = await Task.WhenAll(istenenler.Select(async b => (b, await depo.AlAsync(b.Fakulte, b.Bolum))));
        foreach (var (birim, degerler) in sonuclar)
        {
            if (!degerler.Alindi)
            {
                durum.VarsayilanaDusuldu = true;
            }

            yuklenenler[birim] = Uygula(degerler);
        }
    }

    public T Icin(string? fakulte, string? bolum) =>
        fakulte is not null && bolum is not null && yuklenenler.TryGetValue((fakulte, bolum), out var y) ? y.Sartlar : Varsayilan;

    /// <summary>
    /// Satır etiketi için: bölüm değeri var ve kayıt kullanıcının kendi bölümünden değil. Kendi bölümünün kayıtlarında
    /// etiket her satırda tekrarlanmaz; sayfa başındaki notta (<see cref="SayfaOzel"/>) bir kez görünür.
    /// </summary>
    public bool OzelKayit(string? fakulte, string? bolum, params string[] anahtarlar) =>
        Ozel(fakulte, bolum, anahtarlar) && (fakulte, bolum) != Kullanici;

    /// <summary>Verilen bölümde bu anahtarlardan biri varsayılandan farklı bir bölüm değeri mi.</summary>
    public bool Ozel(string? fakulte, string? bolum, params string[] anahtarlar) =>
        fakulte is not null && bolum is not null && yuklenenler.TryGetValue((fakulte, bolum), out var y)
        && anahtarlar.Any(y.Degisenler.Contains);

    private (T, IReadOnlySet<string>) Uygula(BolumSartDegerleri degerler)
    {
        if (degerler.Degerler.Count == 0)
        {
            return (Varsayilan, new HashSet<string>());
        }

        // Varsayılan bölümün üzerine yazılır: ayar bağlama (nokta ondalık, iç içe "Cap:Kontenjan" yolları).
        var birlesik = new ConfigurationBuilder()
            .AddConfiguration(configuration.GetSection(ayarBolumu))
            .AddInMemoryCollection(degerler.Degerler.Select(d => new KeyValuePair<string, string?>(d.Key, d.Value)))
            .Build().Get<T>();
        if (birlesik is null || birlesik.Hata() is { } hata)
        {
            logger.LogWarning("Bölüm şart değerleri geçersiz ({Hata}); varsayılan değerler kullanılıyor.", birlesik?.Hata());
            return (Varsayilan, new HashSet<string>());
        }

        return (birlesik, degerler.Degerler.Keys.ToHashSet(StringComparer.Ordinal));
    }
}
