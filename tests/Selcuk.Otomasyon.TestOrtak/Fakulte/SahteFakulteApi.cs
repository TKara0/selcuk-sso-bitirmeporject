using System.Collections.Concurrent;
using System.Net;
using System.Text;
using System.Text.Json;

namespace Selcuk.TestYardimcilari;

/// <summary>
/// Fakülte test API'sinin (sözleşme 2.1.0) yerine geçen sahte HTTP handler (ağa çıkılmaz); veriler uydurmadır.
/// Bilgisayar Mühendisliği'nde danışman Ecrin Karaca (üç öğrenci) ve (<see cref="EkOgrenciler"/> açıkken) Uydurma
/// Araştırmacı, Elektrik-Elektronik'te bir danışman ve bir öğrenci. API'deki gibi bölüm danışman listesinde yalnızca
/// öğrencisi olan öğretim elemanları vardır. <see cref="Kural"/> bütün yanıtları değiştirir (kesinti, hata).
/// </summary>
public sealed class SahteFakulteApi : HttpMessageHandler
{
    public const string Kok = "https://fakulte.test.local/testapi";
    public const string Ogrenci1 = "240000001";
    public const string DusukGnoOgrenci = "240000002";
    public const string BirinciSinif = "260000003";
    public const string EemOgrenci = "240000009";

    /// <summary>Bilgisayar Mühendisliği danışmanları ve Elektrik-Elektronik danışmanı (e-postalar uydurmadır).</summary>
    public const string Karaca = "ekaraca@selcuk.edu.tr";
    public const string Arastirmaci = "uarastirmaci@selcuk.edu.tr";
    public const string Elektrikci = "uelektrikci@selcuk.edu.tr";

    /// <summary>Danışman listesinde olmayan (öğrencisi olmayan) personel: danisman ucu 404 verir.</summary>
    public const string Memur = "umemur@selcuk.edu.tr";

    public ConcurrentQueue<(string Yontem, Uri Adres)> Istekler { get; } = new();

    public IEnumerable<string> Yollar => Istekler.Select(i => i.Adres.AbsolutePath["/testapi/".Length..]);

    public Func<CancellationToken, Task<HttpResponseMessage>>? Kural { get; set; }

    /// <summary>
    /// Varsayılan kapalı ek veri: Uydurma Araştırmacı'nın dört danışmanlık öğrencisi (biri Karaca'nınkiyle aynı) olur ve
    /// bölüm danışman listesine girer, Elektrik öğrencisi mezun olabilir (AKTS yeterli), "203011002" numarası da bulunur.
    /// </summary>
    public bool EkOgrenciler { get; set; }

    private const string Teknoloji = "Teknoloji Fakültesi";
    private const string Bilgisayar = "Bilgisayar Mühendisliği";
    private const string Elektrik = "Elektrik-Elektronik Mühendisliği";

    /// <summary>Ad ve soyad API'deki gibi ayrıdır: soyad son sözcüktür.</summary>
    private static Dictionary<string, object?> Ogrenci(string no, string adSoyad, int sinif, decimal gano, decimal akts,
        string durum = "OKUYOR", string bolum = Bilgisayar, string birimkod = "033001")
    {
        var bosluk = adSoyad.LastIndexOf(' ');
        return new()
        {
            ["ogrenci_no"] = no,
            ["ad"] = adSoyad[..bosluk],
            ["soyad"] = adSoyad[(bosluk + 1)..],
            ["cinsiyet"] = "K",
            ["fakulte"] = Teknoloji,
            ["birimkod"] = birimkod,
            ["bolum"] = bolum,
            ["ogretim_turu"] = "NO",
            ["okul_turu"] = "GOK",
            ["sinif"] = sinif,
            ["gano"] = gano,
            ["akts"] = akts,
            ["ogrenim_durumu"] = durum,
            ["uyruk"] = "TÜRKİYE CUMHURİYETİ",
        };
    }

    private static Dictionary<string, object?> Detay(Dictionary<string, object?> ogrenci, string? danisman, string? eposta)
    {
        var detay = new Dictionary<string, object?>(ogrenci) { ["danisman"] = danisman, ["danisman_eposta"] = eposta };
        return detay;
    }

    // Mezuniyet: aday 4. sınıf ve üstü; varsayılan şartlarla (240 AKTS, GNO 2,00) uygunluk.
    private static readonly object[] Ek8001 =
    [
        Ogrenci("203011001", "Uydurma Aday", 4, 1.50m, 240m),
        Ogrenci(Ogrenci1, "Uydurma Öğrenci Bir", 4, 3.40m, 240m),
        Ogrenci("240000011", "Uydurma Öğrenci On Bir", 4, 1.90m, 232m),
        Ogrenci("240000012", "Uydurma Öğrenci On İki", 4, 3.00m, 240m),
    ];

    private static readonly object[] Ogrencileri7121 =
    [
        Ogrenci(Ogrenci1, "Uydurma Öğrenci Bir", 4, 3.40m, 240m),
        Ogrenci(DusukGnoOgrenci, "Uydurma Öğrenci İki", 3, 1.50m, 150m, "KAYIT DONDURMA"),
        Ogrenci(BirinciSinif, "Uydurma Öğrenci Üç", 1, 0.00m, 0m),
    ];

    private object EemOgrencisi => Ogrenci(EemOgrenci, "Uydurma Elektrik Öğrencisi", 4, 2.80m, EkOgrenciler ? 240m : 180m,
        bolum: Elektrik, birimkod: "033002");

    private static object Danisman(string unvanAdSoyad, string eposta, int sayi) =>
        new { unvan_ad_soyad = unvanAdSoyad, eposta, ogrenci_sayisi = sayi };

    private object Ayarlar => new
    {
        son_guncelleme = "2026-12-08T10:15:00+03:00",
        bolumler = new object[]
        {
            new { birimkod = "033001", bolum = Bilgisayar, fakulte = Teknoloji, bolum_baskani = "Prof. Dr. Uydurma Başkan",
                bolum_baskani_eposta = "ubaskan@selcuk.edu.tr", son_guncelleme = "2026-12-08T10:15:00+03:00" },
            new { birimkod = "033002", bolum = Elektrik, fakulte = Teknoloji, bolum_baskani = "Prof. Dr. Uydurma Elektrikçi",
                bolum_baskani_eposta = Elektrikci, son_guncelleme = "2026-12-05T14:40:00+03:00" },
        },
    };

    private object[] Danismanlari033001 => EkOgrenciler
        ? [Danisman("Doç. Dr. Ecrin Karaca", Karaca, 3), Danisman("Arş. Gör. Uydurma Araştırmacı", Arastirmaci, 4)]
        : [Danisman("Doç. Dr. Ecrin Karaca", Karaca, 3)];

    private static HttpResponseMessage Json(object veri, HttpStatusCode durum = HttpStatusCode.OK) =>
        new(durum) { Content = new StringContent(JsonSerializer.Serialize(veri), Encoding.UTF8, "application/json") };

    private static HttpResponseMessage Birim(string kod, string bolum, object[] danismanlar) => Json(new
    {
        birimkod = kod, bolum, fakulte = Teknoloji, danisman_sayisi = danismanlar.Length, danismanlar,
    });

    private static HttpResponseMessage DanismanListesi(string unvanAdSoyad, string eposta, object[] ogrenciler) => Json(new
    {
        unvan_ad_soyad = unvanAdSoyad, eposta, ogrenci_sayisi = ogrenciler.Length, ogrenciler,
    });

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        Istekler.Enqueue((request.Method.Method, request.RequestUri!));
        if (Kural is not null)
        {
            return await Kural(cancellationToken);
        }

        var yol = Uri.UnescapeDataString(request.RequestUri!.AbsolutePath["/testapi/".Length..]).Split('/');
        return yol switch
        {
            ["ayarlar"] => Json(Ayarlar),
            ["birim", "033001", "danismanlar"] => Birim("033001", Bilgisayar, Danismanlari033001),
            ["birim", "033002", "danismanlar"] => Birim("033002", Elektrik, [Danisman("Prof. Dr. Uydurma Elektrikçi", Elektrikci, 1)]),
            ["danisman", Karaca] => DanismanListesi("Doç. Dr. Ecrin Karaca", Karaca, Ogrencileri7121),
            ["danisman", Arastirmaci] when EkOgrenciler => DanismanListesi("Arş. Gör. Uydurma Araştırmacı", Arastirmaci, Ek8001),
            ["danisman", Elektrikci] => DanismanListesi("Prof. Dr. Uydurma Elektrikçi", Elektrikci, [EemOgrencisi]),
            ["ogrenci", "203011002"] when EkOgrenciler => Json(Detay(Ogrenci("203011002", "Uydurma Başvuran", 3, 3.90m, 170m), null, null)),
            ["ogrenci", var no] when no is Ogrenci1 or "203011001" => Json(Detay(
                Ogrenci(no, "Uydurma Öğrenci Bir", 4, no == "203011001" ? 1.50m : 3.40m, no == "203011001" ? 200m : 240m),
                "Doç. Dr. Ecrin Karaca", Karaca)),
            _ => Json(new { detail = "Bu e-posta adresiyle eşleştirilmiş danışman bulunamadı." }, HttpStatusCode.NotFound),
        };
    }

    /// <summary>Kesinti kuralları (testlerde adıyla seçilir): 500, 422, yönlendirme, zaman aşımı, bağlantı hatası, bozuk gövde.</summary>
    public void Kes(string tur) => Kural = tur switch
    {
        "500" => _ => Task.FromResult(new HttpResponseMessage(HttpStatusCode.InternalServerError)),
        "503" => _ => Task.FromResult(new HttpResponseMessage(HttpStatusCode.ServiceUnavailable)),
        "422" => _ => Task.FromResult(Json(new { detail = new[] { new { loc = new[] { "path" }, msg = "geçersiz", type = "value_error" } } },
            HttpStatusCode.UnprocessableEntity)),
        "yonlendirme" => _ => Task.FromResult(new HttpResponseMessage(HttpStatusCode.Redirect)
        { Headers = { Location = new Uri("https://baska.test.local/") } }),
        "bozuk" => _ => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
        { Content = new StringContent("{bozuk", Encoding.UTF8, "application/json") }),
        "zaman-asimi" => async iptal =>
        {
            await Task.Delay(TimeSpan.FromSeconds(30), iptal);
            return new HttpResponseMessage(HttpStatusCode.OK);
        },
        "baglanti" => _ => throw new HttpRequestException("bağlantı yok"),
        _ => throw new ArgumentOutOfRangeException(nameof(tur)),
    };
}
