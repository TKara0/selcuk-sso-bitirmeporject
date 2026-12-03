using System.Text;

namespace Selcuk.Identity.Kurumsal;

/// <summary>API verisini sistemin kullanıcı modeline çeviren kurallar (docs/DECISIONS.md).</summary>
public static class KurumsalKurallar
{
    private const string BolumEki = " Bölümü";

    /// <summary>Akademik sayılan unvanlar; bunların dışındaki her unvan idari personeldir.</summary>
    public static readonly IReadOnlySet<string> AkademikUnvanlar = new HashSet<string>(StringComparer.Ordinal)
    {
        "Prof. Dr.", "Doç. Dr.", "Dr. Öğr. Üyesi", "Öğr. Gör.", "Öğr. Gör. Dr.", "Arş. Gör.", "Arş. Gör. Dr.",
    };

    /// <summary>
    /// Personel e-postasının yerel kısmı, varsayım: adın ilk harfi + soyadı (son sözcük), küçük harf, Türkçe harfler
    /// ASCII. API sicil–e-posta eşlemesi vermiyor; kural belgelenmiş tek örnekten (Ecrin Karaca → ekaraca) çıkarıldı.
    /// </summary>
    public static string PersonelYerelAdi(string adSoyad)
    {
        var parcalar = adSoyad.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        return parcalar.Length < 2 ? string.Empty : AsciiKucuk(parcalar[0])[..1] + AsciiKucuk(parcalar[^1]);
    }

    private static string AsciiKucuk(string metin)
    {
        var sonuc = new StringBuilder(metin.Length);
        foreach (var harf in metin)
        {
            var c = harf switch
            {
                'ç' or 'Ç' => 'c',
                'ğ' or 'Ğ' => 'g',
                'ı' or 'I' or 'İ' or 'î' or 'Î' => 'i',
                'ö' or 'Ö' => 'o',
                'ş' or 'Ş' => 's',
                'ü' or 'Ü' or 'û' or 'Û' => 'u',
                'â' or 'Â' => 'a',
                _ => char.ToLowerInvariant(harf),
            };
            if (char.IsAsciiLetterLower(c))
            {
                sonuc.Append(c);
            }
        }

        return sonuc.ToString();
    }

    /// <summary>"Bilgisayar Mühendisliği Bölümü" → "Bilgisayar Mühendisliği" (sistemdeki ve örnek verideki yazım).</summary>
    public static string BolumAdi(string ad)
    {
        ad = ad.Trim();
        return ad.EndsWith(BolumEki, StringComparison.Ordinal) ? ad[..^BolumEki.Length].TrimEnd() : ad;
    }

    /// <summary>Personelin birimi bölüm değilse (ör. dekanlık) bölümü yoktur.</summary>
    public static string? BirimdenBolum(string? birimAdi) =>
        birimAdi?.Trim().EndsWith(BolumEki, StringComparison.Ordinal) == true ? BolumAdi(birimAdi) : null;

    /// <summary>Unvandan kullanıcı türü; danışmanlık öğrencisi olan akademisyene danisman.</summary>
    public static List<string> PersonelRolleri(string unvan, bool danismanlikOgrencisiVar)
    {
        if (!AkademikUnvanlar.Contains(unvan.Trim()))
        {
            return [Roller.Personel];
        }

        return danismanlikOgrencisiVar ? [Roller.Akademisyen, Roller.Danisman] : [Roller.Akademisyen];
    }
}
