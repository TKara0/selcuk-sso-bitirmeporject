using System.Security.Claims;

namespace Selcuk.Istemci.Ortak;

/// <summary>
/// Kurumsal hesapla giren kullanıcının id_token/userinfo'daki kimlik claim'leri (profile kapsamı): personelde
/// "personel_eposta" (fakülte API 2.1.0'dan beri personel e-postayla tanınır), öğrencide "ogrenci_no". Yerel test
/// hesaplarında yoktur (null). Access token'da bulunmaz. "sicil" eski kurumsal hesaplarda kalmış olabilir; artık
/// kimlik olarak kullanılmaz.
/// </summary>
public static class KurumsalKimlik
{
    public const string SicilClaim = "sicil";
    public const string OgrenciNoClaim = "ogrenci_no";
    public const string PersonelEpostaClaim = "personel_eposta";

    public static string? Sicil(ClaimsPrincipal kullanici) => Deger(kullanici, SicilClaim);

    public static string? OgrenciNo(ClaimsPrincipal kullanici) => Deger(kullanici, OgrenciNoClaim);

    public static string? PersonelEposta(ClaimsPrincipal kullanici) => Deger(kullanici, PersonelEpostaClaim);

    private static string? Deger(ClaimsPrincipal kullanici, string tur) =>
        kullanici.FindFirst(tur)?.Value is { Length: > 0 } deger ? deger : null;
}
