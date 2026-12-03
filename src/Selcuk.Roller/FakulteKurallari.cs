namespace Selcuk;

/// <summary>
/// Fakülte test API'sinin verisini sistemin yazımına çeviren kurallar. Tek kaynak: kimlik sunucusunun kurumsal girişi
/// ve API'den okuyan otomasyonlar aynı kuralı kullanır (kapsam süzmesi bölüm adına bakar).
/// </summary>
public static class FakulteKurallari
{
    private const string BolumEki = " Bölümü";

    /// <summary>Akademik sayılan unvanlar; bunların dışındaki her unvan idari personeldir.</summary>
    public static readonly IReadOnlySet<string> AkademikUnvanlar = new HashSet<string>(StringComparer.Ordinal)
    {
        "Prof. Dr.", "Doç. Dr.", "Dr. Öğr. Üyesi", "Öğr. Gör.", "Öğr. Gör. Dr.", "Arş. Gör.", "Arş. Gör. Dr.",
    };

    public static bool AkademikMi(string? unvan) => unvan is not null && AkademikUnvanlar.Contains(unvan.Trim());

    /// <summary>"Bilgisayar Mühendisliği Bölümü" → "Bilgisayar Mühendisliği" (sistemdeki ve örnek verideki yazım).</summary>
    public static string BolumAdi(string ad)
    {
        ad = ad.Trim();
        return ad.EndsWith(BolumEki, StringComparison.Ordinal) ? ad[..^BolumEki.Length].TrimEnd() : ad;
    }

    /// <summary>Birim bölüm değilse (ör. dekanlık) null.</summary>
    public static string? BirimdenBolum(string? birimAdi) =>
        birimAdi?.Trim().EndsWith(BolumEki, StringComparison.Ordinal) == true ? BolumAdi(birimAdi) : null;
}
