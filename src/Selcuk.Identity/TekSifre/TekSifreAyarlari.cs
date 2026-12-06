namespace Selcuk.Identity.TekSifre;

/// <summary>
/// TekSifre uyum modu ayarları (bölüm <c>TekSifreUyum</c>). Mod, fakülte grubundaki otomasyonların TekSifre kitiyle
/// yazılmış istemcilerinin bu kimlik sunucusuna yalnızca Authority'yi değiştirerek bağlanabilmesini sağlar (belge:
/// docs/teksifre-uyumu.md). Varsayılan kapalıdır; kapalıyken hiçbir uç, kapsam veya claim eklenmez. Yalnızca
/// Development ve Testing ortamlarında açılabilir (KurumsalHesap TestApi kuralıyla aynı); başka
/// ortamda uygulama açılışta durur. Demo kullanıcı parolası (<see cref="DemoParolaAyari"/>) yalnızca user-secrets'tan
/// okunur, hiçbir dosyada yer almaz.
/// </summary>
public sealed class TekSifreAyarlari
{
    public const string Bolum = "TekSifreUyum";
    public const string DemoParolaAyari = Bolum + ":DemoParola";

    /// <summary>Komut satırı seçeneği: <c>--istemci &lt;yol&gt;</c> (tekrarlanabilir); verilmesi modu açar.</summary>
    public const string KomutSatiriSecenegi = "--istemci";

    public bool Etkin { get; init; }

    /// <summary>Tam yolları verilmiş <c>teksifre-istemci.json</c> dosyaları (ayar listesi + komut satırı).</summary>
    public IReadOnlyList<string> IstemciDosyalari { get; init; } = [];

    /// <summary>Kapalı mod: hiçbir şey yapılmaz.</summary>
    public static TekSifreAyarlari Kapali { get; } = new();

    /// <param name="komutSatiri">Programın <c>args</c> dizisi (<c>--istemci</c> değerleri buradan okunur).</param>
    public static TekSifreAyarlari Oku(IConfiguration configuration, IHostEnvironment environment, string[] komutSatiri)
    {
        var dosyalar = new List<string>();
        foreach (var yol in configuration.GetSection(Bolum + ":IstemciDosyalari").Get<string[]>() ?? [])
        {
            if (!string.IsNullOrWhiteSpace(yol))
            {
                dosyalar.Add(YolCoz(yol.Trim()));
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
                    throw new InvalidOperationException($"{KomutSatiriSecenegi} için dosya yolu verilmedi.");
                }
            }
            else if (komutSatiri[i].StartsWith(KomutSatiriSecenegi + "=", StringComparison.Ordinal))
            {
                deger = komutSatiri[i][(KomutSatiriSecenegi.Length + 1)..];
            }

            if (deger is not null)
            {
                komutSatirindan = true;
                dosyalar.Add(YolCoz(deger.Trim()));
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

        return new TekSifreAyarlari { Etkin = true, IstemciDosyalari = dosyalar.Distinct(StringComparer.OrdinalIgnoreCase).ToArray() };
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
            if (File.Exists(aday))
            {
                return aday;
            }
        }

        return Path.GetFullPath(yol);
    }
}
