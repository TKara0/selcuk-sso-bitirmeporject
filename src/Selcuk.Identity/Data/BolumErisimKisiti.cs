using System.ComponentModel.DataAnnotations;

namespace Selcuk.Identity.Data;

/// <summary>
/// Bölüm başkanının kendi bölümü için kapattığı bir erişim: (Fakülte, Bölüm) kullanıcılarından, genel izinli roller
/// arasında <see cref="Rol"/> rolüne sahip olanlar bu rolle <see cref="ClientId"/> otomasyonuna giremez. Yalnızca
/// kapatılmış erişimler tutulur; erişimi yeniden açmak satırı silmektir.
/// </summary>
public class BolumErisimKisiti
{
    public int Id { get; set; }

    [MaxLength(150)]
    public string Fakulte { get; set; } = string.Empty;

    [MaxLength(150)]
    public string Bolum { get; set; } = string.Empty;

    /// <summary>OpenIddict istemci kimliği (ör. "intibak-otomasyonu").</summary>
    [MaxLength(100)]
    public string ClientId { get; set; } = string.Empty;

    [MaxLength(100)]
    public string Rol { get; set; } = string.Empty;

    /// <summary>Erişimi kapatan başkanın kullanıcı kimliği (yabancı anahtar yok: hesap silinse de kayıt kalır).</summary>
    [MaxLength(450)]
    public string KapatanKullaniciId { get; set; } = string.Empty;

    public DateTime KapatmaZamaniUtc { get; set; }
}
