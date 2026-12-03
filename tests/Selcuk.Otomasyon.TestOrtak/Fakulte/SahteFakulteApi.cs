using System.Collections.Concurrent;
using System.Net;
using System.Text;
using System.Text.Json;

namespace Selcuk.TestYardimcilari;

/// <summary>
/// Fakülte test API'sinin yerine geçen sahte HTTP handler (ağa çıkılmaz); veriler uydurmadır. Bilgisayar Mühendisliği'nde
/// iki akademisyen (7121'in üç öğrencisi var) ve bir memur, Elektrik-Elektronik'te bir akademisyen ve bir öğrenci.
/// <see cref="Kural"/> bütün yanıtları değiştirir (kesinti, hata).
/// </summary>
public sealed class SahteFakulteApi : HttpMessageHandler
{
    public const string Kok = "https://fakulte.test.local/testapi";
    public const string Ogrenci1 = "240000001";
    public const string DusukGnoOgrenci = "240000002";
    public const string BirinciSinif = "260000003";
    public const string EemOgrenci = "240000009";

    public ConcurrentQueue<(string Yontem, Uri Adres)> Istekler { get; } = new();

    public IEnumerable<string> Yollar => Istekler.Select(i => i.Adres.AbsolutePath["/testapi/".Length..]);

    public Func<CancellationToken, Task<HttpResponseMessage>>? Kural { get; set; }

    /// <summary>
    /// Varsayılan kapalı ek veri: 8001'in danışmanlık listesinde dört öğrenci (biri 7121'inkiyle aynı), Elektrik
    /// öğrencisi mezun olabilir, "203011002" numarası da bulunur.
    /// </summary>
    public bool EkOgrenciler { get; set; }

    private static readonly object[] Ek8001 =
    [
        Ogrenci("203011001", "Uydurma Aday", 4, 1.50m, "Mezuniyet Aşamasında"),
        Ogrenci(Ogrenci1, "Uydurma Öğrenci Bir", 4, 3.40m, "Mezuniyet Aşamasında", mezunOlabilir: true),
        Ogrenci("240000011", "Uydurma Öğrenci On Bir", 4, 1.90m, "Mezuniyet Aşamasında"),
        Ogrenci("240000012", "Uydurma Öğrenci On İki", 4, 3.00m, mezunOlabilir: true),
    ];

    private static object Ogrenci(string no, string ad, int sinif, decimal gano, string durum = "Aktif",
        string bolum = "Bilgisayar Mühendisliği Bölümü", bool mezunOlabilir = false) => new
        {
            ogrenci_no = no,
            ad_soyad = ad,
            fakulte = "Teknoloji Fakültesi",
            bolum,
            sinif,
            gano,
            mezun_olabilir = mezunOlabilir,
            ogrenim_durumu = durum,
            uyruk = "T.C.",
        };

    private static readonly object[] Ogrencileri7121 =
    [
        Ogrenci(Ogrenci1, "Uydurma Öğrenci Bir", 4, 3.40m, "Mezuniyet Aşamasında", mezunOlabilir: true),
        Ogrenci(DusukGnoOgrenci, "Uydurma Öğrenci İki", 3, 1.50m, "Kayıt Dondurmuş"),
        Ogrenci(BirinciSinif, "Uydurma Öğrenci Üç", 1, 0.00m),
    ];

    private static object Personel(string sicil, string unvan, string ad) =>
        new { sicil, unvan, ad_soyad = ad, unvan_ad_soyad = $"{unvan} {ad}" };

    private static readonly (string Kod, string Ad, object[] Personel)[] Birimler =
    [
        ("033000", "Teknoloji Fakültesi Dekanlığı", [Personel("7000", "Prof. Dr.", "Uydurma Dekan")]),
        ("033001", "Bilgisayar Mühendisliği Bölümü",
        [
            Personel("7121", "Doç. Dr.", "Ecrin Karaca"), Personel("8001", "Arş. Gör.", "Uydurma Araştırmacı"),
            Personel("8002", "Memur", "Uydurma Memur"),
        ]),
        ("033002", "Elektrik-Elektronik Mühendisliği Bölümü", [Personel("9001", "Prof. Dr.", "Uydurma Elektrikçi")]),
    ];

    private static HttpResponseMessage Json(object veri, HttpStatusCode durum = HttpStatusCode.OK) =>
        new(durum) { Content = new StringContent(JsonSerializer.Serialize(veri), Encoding.UTF8, "application/json") };

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        Istekler.Enqueue((request.Method.Method, request.RequestUri!));
        if (Kural is not null)
        {
            return await Kural(cancellationToken);
        }

        var yol = request.RequestUri!.AbsolutePath["/testapi/".Length..].Split('/');
        return yol switch
        {
            ["birimler"] => Json(Birimler.Select(b => new
            { birimkod = b.Kod, birim_adi = b.Ad, fakulte = "Teknoloji Fakültesi", personel_sayisi = b.Personel.Length })),
            ["birim", var kod, "personel"] when Birimler.FirstOrDefault(b => b.Kod == kod) is { Kod: not null } b => Json(new
            { birimkod = b.Kod, birim_adi = b.Ad, fakulte = "Teknoloji Fakültesi", personel_sayisi = b.Personel.Length, personel = b.Personel }),
            ["danisman", "7121", "ogrenciler"] => Json(new
            { danisman_sicil = "7121", danisman = "Doç. Dr. Ecrin Karaca", ogrenci_sayisi = 3, ogrenciler = Ogrencileri7121 }),
            ["danisman", "8001", "ogrenciler"] => Json(new
            {
                danisman_sicil = "8001",
                danisman = "Arş. Gör. Uydurma Araştırmacı",
                ogrenci_sayisi = EkOgrenciler ? Ek8001.Length : 0,
                ogrenciler = EkOgrenciler ? Ek8001 : [],
            }),
            ["ogrenci", "203011002"] when EkOgrenciler => Json(Ogrenci("203011002", "Uydurma Başvuran", 3, 3.90m)),
            ["danisman", "9001", "ogrenciler"] => Json(new
            {
                danisman_sicil = "9001",
                danisman = "Prof. Dr. Uydurma Elektrikçi",
                ogrenci_sayisi = 1,
                ogrenciler = new[] { Ogrenci(EemOgrenci, "Uydurma Elektrik Öğrencisi", 2, 2.80m, bolum: "Elektrik-Elektronik Mühendisliği Bölümü", mezunOlabilir: EkOgrenciler) },
            }),
            ["ogrenci", var no] when no is Ogrenci1 or "203011001" => Json(new
            {
                ogrenci_no = no,
                ad_soyad = "Uydurma Öğrenci Bir",
                fakulte = "Teknoloji Fakültesi",
                bolum = "Bilgisayar Mühendisliği Bölümü",
                sinif = 4,
                gano = no == "203011001" ? 1.50m : 3.40m,
                mezun_olabilir = no != "203011001",
                ogrenim_durumu = "Aktif",
                uyruk = "T.C.",
                danisman_sicil = "7121",
                danisman = "Doç. Dr. Ecrin Karaca",
            }),
            _ => Json(new { detail = "bulunamadı" }, HttpStatusCode.NotFound),
        };
    }

    /// <summary>Kesinti kuralları (testlerde adıyla seçilir): 500, zaman aşımı, bağlantı hatası, bozuk gövde.</summary>
    public void Kes(string tur) => Kural = tur switch
    {
        "500" => _ => Task.FromResult(new HttpResponseMessage(HttpStatusCode.InternalServerError)),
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
