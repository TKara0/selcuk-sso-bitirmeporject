namespace Selcuk.Otomasyon.Ortak;

/// <summary>
/// "Melez" modda bir isteğin fakülte verisiyle ilişkisi; veri kaynağı doldurur, düzen ve sayfa okur (istek başına bir tane).
/// </summary>
public sealed class FakulteVeriBildirimi
{
    public const string UlasilamiyorMetni = "Fakülte verisine şu an ulaşılamıyor; örnek veri gösteriliyor.";

    /// <summary>API beklenmeyen bir yanıt verdi; kullanıcıya ayrıntısız genel metin (ayrıntı yalnızca günlükte).</summary>
    public const string KullanilamiyorMetni = "Fakülte verisi şu an kullanılamıyor; örnek veri gösteriliyor.";

    public const string KayitYokMetni = "Kayıt yok.";

    /// <summary>Bu istekte gösterilen kişi bilgisi fakülte API'sinden geliyor (kayıt yoksa liste boştur).</summary>
    public bool FakulteVerisi { get; private set; }

    /// <summary>API verisi kullanılamadı (ulaşılamadı veya sözleşme uyuşmadı); ekran örnek veriye döndü.</summary>
    public bool Ulasilamadi { get; private set; }

    /// <summary>Düzenin göstereceği bilgi notu (<see cref="Ulasilamadi"/> iken dolu).</summary>
    public string? Mesaj { get; private set; }

    public void Fakulteden() => FakulteVerisi = true;

    public void Ulasilamiyor() => Hata(FakulteDurumu.Ulasilamiyor);

    /// <summary>Başarısız sonucun türüne göre not: ulaşılamıyor veya genel "kullanılamıyor".</summary>
    public void Hata(FakulteDurumu durum)
    {
        Ulasilamadi = true;
        FakulteVerisi = false;
        // Bir istekte iki tür hata olursa genel metin kalır (ayrıntı verilmez).
        Mesaj = durum == FakulteDurumu.SozlesmeUyusmuyor || Mesaj == KullanilamiyorMetni
            ? KullanilamiyorMetni
            : UlasilamiyorMetni;
    }
}
