using System.ComponentModel.DataAnnotations;

namespace Selcuk.Identity.Data;

/// <summary>
/// Bölüm başkanının kendi bölümü için bir otomasyon şartına yazdığı değer; otomasyonun appsettings'indeki varsayılanın
/// üzerine yazılır, satır silinince varsayılana dönülür. Uygulama, OpenIddict istemci kimliğidir (ör.
/// "mezuniyet-otomasyonu"); Anahtar ve Deger <see cref="Selcuk.Sartlar.SartKatalogu"/> kurallarına göre doğrulanmış,
/// değişmez biçimdedir ("0.65", "3.05", "240").
/// </summary>
public class BolumSartDegeri
{
    public int Id { get; set; }

    [MaxLength(150)]
    public string Fakulte { get; set; } = string.Empty;

    [MaxLength(150)]
    public string Bolum { get; set; } = string.Empty;

    [MaxLength(100)]
    public string Uygulama { get; set; } = string.Empty;

    [MaxLength(100)]
    public string Anahtar { get; set; } = string.Empty;

    [MaxLength(32)]
    public string Deger { get; set; } = string.Empty;

    /// <summary>Değeri son yazan başkanın kullanıcı kimliği (yabancı anahtar yok: hesap silinse de kayıt kalır).</summary>
    [MaxLength(450)]
    public string DegistirenKullaniciId { get; set; } = string.Empty;

    public DateTime DegisiklikZamaniUtc { get; set; }
}
