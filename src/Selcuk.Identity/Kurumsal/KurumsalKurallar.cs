namespace Selcuk.Identity.Kurumsal;

/// <summary>API verisini sistemin kullanıcı modeline çeviren kurallar (docs/DECISIONS.md).</summary>
public static class KurumsalKurallar
{
    /// <summary>
    /// Unvandan kullanıcı türü: akademik unvan akademisyen, değilse (veya tanınmıyorsa) personel. Danışmanlık öğrencisi
    /// olan akademisyene danisman. API 2.1.0'da personel yalnızca danışman listelerinde ve bölüm başkanı olarak görünür.
    /// </summary>
    public static List<string> PersonelRolleri(string? unvan, bool danismanlikOgrencisiVar)
    {
        if (!FakulteKurallari.AkademikMi(unvan))
        {
            return [Roller.Personel];
        }

        return danismanlikOgrencisiVar ? [Roller.Akademisyen, Roller.Danisman] : [Roller.Akademisyen];
    }
}
