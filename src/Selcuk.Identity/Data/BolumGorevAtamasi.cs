using System.ComponentModel.DataAnnotations;

namespace Selcuk.Identity.Data;

/// <summary>
/// Bölüm başkanının kurumsal personele verdiği görev. Kişi henüz hiç giriş yapmamış olabileceği için sicille anahtarlanır
/// ve her kurumsal girişte diğer rollerle birleştirilir (<see cref="Yonetim.KurumsalRolleri"/>). Yerel hesapların
/// görevleri burada değil AspNetUserRoles'tadır.
/// </summary>
public class BolumGorevAtamasi
{
    public int Id { get; set; }

    [MaxLength(150)]
    public string Fakulte { get; set; } = string.Empty;

    [MaxLength(150)]
    public string Bolum { get; set; } = string.Empty;

    [MaxLength(32)]
    public string Sicil { get; set; } = string.Empty;

    [MaxLength(50)]
    public string Rol { get; set; } = string.Empty;

    /// <summary>Atayan başkanın kullanıcı kimliği (yabancı anahtar yok: hesap silinse de kayıt kalır).</summary>
    [MaxLength(450)]
    public string AtayanKullaniciId { get; set; } = string.Empty;

    public DateTime AtamaZamaniUtc { get; set; }
}
