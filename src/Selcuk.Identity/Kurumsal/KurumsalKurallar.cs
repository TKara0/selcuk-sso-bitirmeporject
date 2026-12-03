using System.Text;

namespace Selcuk.Identity.Kurumsal;

/// <summary>API verisini sistemin kullanıcı modeline çeviren kurallar (docs/DECISIONS.md).</summary>
public static class KurumsalKurallar
{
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

    /// <summary>Unvandan kullanıcı türü; danışmanlık öğrencisi olan akademisyene danisman.</summary>
    public static List<string> PersonelRolleri(string unvan, bool danismanlikOgrencisiVar)
    {
        if (!FakulteKurallari.AkademikMi(unvan))
        {
            return [Roller.Personel];
        }

        return danismanlikOgrencisiVar ? [Roller.Akademisyen, Roller.Danisman] : [Roller.Akademisyen];
    }
}
