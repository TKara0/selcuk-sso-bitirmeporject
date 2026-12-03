using System.Security.Claims;

namespace Selcuk.Istemci.Ortak;

/// <summary>
/// Kurumsal hesapla giren kullanıcının id_token/userinfo'daki kimlik claim'leri (profile kapsamı): personelde "sicil",
/// öğrencide "ogrenci_no". Yerel test hesaplarında yoktur (null). Access token'da bulunmaz.
/// </summary>
public static class KurumsalKimlik
{
    public const string SicilClaim = "sicil";
    public const string OgrenciNoClaim = "ogrenci_no";

    public static string? Sicil(ClaimsPrincipal kullanici) => Deger(kullanici, SicilClaim);

    public static string? OgrenciNo(ClaimsPrincipal kullanici) => Deger(kullanici, OgrenciNoClaim);

    private static string? Deger(ClaimsPrincipal kullanici, string tur) =>
        kullanici.FindFirst(tur)?.Value is { Length: > 0 } deger ? deger : null;
}
