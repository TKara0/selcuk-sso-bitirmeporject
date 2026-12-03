namespace Selcuk.Otomasyon.Ortak;

/// <summary>
/// "Melez" modda bir isteğin fakülte verisiyle ilişkisi; veri kaynağı doldurur, düzen ve sayfa okur (istek başına bir tane).
/// </summary>
public sealed class FakulteVeriBildirimi
{
    public const string UlasilamiyorMetni = "Fakülte verisine şu an ulaşılamıyor; örnek veri gösteriliyor.";

    public const string KayitYokMetni = "Kayıt yok.";

    /// <summary>Bu istekte gösterilen kişi bilgisi fakülte API'sinden geliyor (kayıt yoksa liste boştur).</summary>
    public bool FakulteVerisi { get; private set; }

    /// <summary>API'ye ulaşılamadı; ekran örnek veriye döndü. Düzen bilgi notunu gösterir.</summary>
    public bool Ulasilamadi { get; private set; }

    public void Fakulteden() => FakulteVerisi = true;

    public void Ulasilamiyor()
    {
        Ulasilamadi = true;
        FakulteVerisi = false;
    }
}
