namespace Selcuk.Identity.TekSifre;

/// <summary>
/// TekSifre uyum modu ayarları (bölüm <c>TekSifreUyum</c>). Mod, fakülte grubundaki otomasyonların TekSifre kitiyle
/// yazılmış istemcilerinin bu kimlik sunucusuna hiçbir ayarlarını değiştirmeden (yerel TekSifre yerine) bağlanabilmesini
/// sağlar (belge: docs/teksifre-uyumu.md). Varsayılan kapalıdır; kapalıyken hiçbir uç, kapsam, claim, adres veya çerez
/// ayarı değişmez. Yalnızca Development ve Testing ortamlarında açılabilir (KurumsalHesap TestApi kuralıyla aynı); başka
/// ortamda uygulama açılışta durur. Sunucu bu modda yalnızca <see cref="Adres"/>'te (varsayılan yerel TekSifre'nin adresi
/// http://localhost:5000) dinler; adres yalnızca yerel makineye (loopback) ait olabilir. Demo kullanıcı parolası
/// (<see cref="DemoParolaAyari"/>) yalnızca user-secrets'tan veya ortam değişkeninden okunur, hiçbir dosyada yer almaz.
/// </summary>
public sealed class TekSifreAyarlari
{
    public const string Bolum = "TekSifreUyum";
    public const string DemoParolaAyari = Bolum + ":DemoParola";

    /// <summary>Yerel TekSifre'nin adresi (kitin bütün paketlerinin ve test aracının varsayılan issuer'ı).</summary>
    public const string VarsayilanAdres = "http://localhost:5000";

    /// <summary>Klasör verildiğinde aranan dosya adı (klasörün kendisinde ve bir alt düzeyinde).</summary>
    public const string IstemciDosyaAdi = "teksifre-istemci.json";

    /// <summary>Komut satırı seçeneği: <c>--istemci &lt;dosya veya klasör&gt;</c> (tekrarlanabilir); verilmesi modu açar.</summary>
    public const string KomutSatiriSecenegi = "--istemci";

    public bool Etkin { get; init; }

    /// <summary>Tam yolları verilmiş <c>teksifre-istemci.json</c> dosyaları (ayar listesi + komut satırı, klasörler açılmış).</summary>
    public IReadOnlyList<string> IstemciDosyalari { get; init; } = [];

    /// <summary>Sunucunun bu modda dinlediği adres ve issuer'ın kaynağı (kök adres, loopback).</summary>
    public Uri Adres { get; init; } = new(VarsayilanAdres);

    /// <summary>
    /// Keşif belgesinde ve token'larda yayınlanan issuer: yerel TekSifre'deki gibi kök adres, sonunda "/" olmadan
    /// (ör. <c>http://localhost:5000</c>). OpenIddict kök adresi daima "/" ile yazar; uyum modunda yayınlanan değer
    /// <c>TekSifreIssuer</c> işleyicileriyle bu biçime getirilir (gelen token doğrulaması iki biçimi de zaten kabul eder).
    /// </summary>
    public string Issuer => Adres.GetLeftPart(UriPartial.Authority);

    /// <summary>Kapalı mod: hiçbir şey yapılmaz.</summary>
    public static TekSifreAyarlari Kapali { get; } = new();

    /// <param name="komutSatiri">Programın <c>args</c> dizisi (<c>--istemci</c> değerleri buradan okunur).</param>
    public static TekSifreAyarlari Oku(IConfiguration configuration, IHostEnvironment environment, string[] komutSatiri)
    {
        var yollar = new List<string>();
        foreach (var yol in configuration.GetSection(Bolum + ":IstemciDosyalari").Get<string[]>() ?? [])
        {
            if (!string.IsNullOrWhiteSpace(yol))
            {
                yollar.Add(yol.Trim());
            }
        }

        var komutSatirindan = false;
        for (var i = 0; i < komutSatiri.Length; i++)
        {
            string? deger = null;
            if (komutSatiri[i] == KomutSatiriSecenegi)
            {
                deger = i + 1 < komutSatiri.Length ? komutSatiri[++i] : null;
                if (string.IsNullOrWhiteSpace(deger) || deger.StartsWith("--", StringComparison.Ordinal))
                {
                    throw new InvalidOperationException($"{KomutSatiriSecenegi} için dosya veya klasör yolu verilmedi.");
                }
            }
            else if (komutSatiri[i].StartsWith(KomutSatiriSecenegi + "=", StringComparison.Ordinal))
            {
                deger = komutSatiri[i][(KomutSatiriSecenegi.Length + 1)..];
            }

            if (deger is not null)
            {
                komutSatirindan = true;
                yollar.Add(deger.Trim());
            }
        }

        var etkin = komutSatirindan || configuration.GetValue<bool>(Bolum + ":Etkin");
        if (!etkin)
        {
            return Kapali;
        }

        if (!environment.IsDevelopment() && !environment.IsEnvironment("Testing"))
        {
            throw new InvalidOperationException(
                $"'{Bolum}:Etkin' yalnızca Development ortamında açılabilir (ortam: {environment.EnvironmentName}). " +
                "TekSifre uyum modu yerel geliştirme içindir; demo kullanıcılar ve yerel istemci dosyaları üretimde bulunmaz.");
        }

        return new TekSifreAyarlari
        {
            Etkin = true,
            Adres = AdresiDogrula(configuration[Bolum + ":Adres"]),
            IstemciDosyalari = yollar.SelectMany(DosyalariBul).Distinct(StringComparer.OrdinalIgnoreCase).ToArray(),
        };
    }

    /// <summary>
    /// Adres yalnızca yerel makineye (localhost, 127.0.0.1, [::1]) ait bir kök adres olabilir: http burada ve yalnızca
    /// burada kabul edilir. Yol, sorgu, parça veya kullanıcı bilgisi içeren adres reddedilir.
    /// </summary>
    internal static Uri AdresiDogrula(string? deger)
    {
        var metin = string.IsNullOrWhiteSpace(deger) ? VarsayilanAdres : deger.Trim();
        if (!Uri.TryCreate(metin, UriKind.Absolute, out var adres)
            || adres.Scheme is not ("http" or "https")
            || !adres.IsLoopback
            || adres.AbsolutePath != "/" || !string.IsNullOrEmpty(adres.Query) || !string.IsNullOrEmpty(adres.Fragment)
            || !string.IsNullOrEmpty(adres.UserInfo))
        {
            throw new InvalidOperationException(
                $"'{Bolum}:Adres' ('{metin}') yerel makineye ait bir kök adres olmalı (ör. {VarsayilanAdres}; localhost, " +
                "127.0.0.1 veya [::1]). Uyum modunda http yalnızca loopback adreste kabul edilir.");
        }

        return adres;
    }

    /// <summary>
    /// Yol bir dosyaysa kendisi; klasörse klasörün kendisindeki ve bir alt düzeyindeki <see cref="IstemciDosyaAdi"/>
    /// dosyaları (ad sırasıyla). Klasörde hiç dosya yoksa veya yol bulunamazsa açılış durur.
    /// </summary>
    internal static IEnumerable<string> DosyalariBul(string yol)
    {
        var tam = YolCoz(yol);
        if (!Directory.Exists(tam))
        {
            // Dosya yoksa hatayı okuyucu verir (dosya yolunu yazarak).
            return [tam];
        }

        var bulunan = new List<string>();
        var kendisi = Path.Combine(tam, IstemciDosyaAdi);
        if (File.Exists(kendisi))
        {
            bulunan.Add(kendisi);
        }

        foreach (var alt in Directory.GetDirectories(tam).Order(StringComparer.OrdinalIgnoreCase))
        {
            var aday = Path.Combine(alt, IstemciDosyaAdi);
            if (File.Exists(aday))
            {
                bulunan.Add(aday);
            }
        }

        return bulunan.Count > 0
            ? bulunan
            : throw new InvalidOperationException(
                $"TekSifre istemci klasöründe '{IstemciDosyaAdi}' bulunamadı (klasörün kendisi ve bir alt düzeyi arandı): {tam}");
    }

    /// <summary>
    /// Göreli yol önce çalışma klasörüne göre denenir; <c>dotnet run --project</c> çalışma klasörünü proje klasörü yaptığı
    /// için bulunamazsa üst klasörlerde (depo kökü dahil) aranır. Hiçbirinde yoksa çalışma klasörüne göre tam yol döner
    /// (hata iletisi onu yazar).
    /// </summary>
    internal static string YolCoz(string yol)
    {
        if (Path.IsPathRooted(yol))
        {
            return Path.GetFullPath(yol);
        }

        var klasor = new DirectoryInfo(Directory.GetCurrentDirectory());
        for (var i = 0; klasor is not null && i < 6; i++, klasor = klasor.Parent)
        {
            var aday = Path.GetFullPath(Path.Combine(klasor.FullName, yol));
            if (File.Exists(aday) || Directory.Exists(aday))
            {
                return aday;
            }
        }

        return Path.GetFullPath(yol);
    }
}
