using System.ComponentModel.DataAnnotations;

namespace Selcuk.Identity.Data;

/// <summary>
/// Bölüm başkanının kurumsal personele verdiği görev. Kişi henüz hiç giriş yapmamış olabileceği için kurumsal e-postasıyla
/// (küçük harf) anahtarlanır ve her kurumsal girişte diğer rollerle birleştirilir (<see cref="Yonetim.KurumsalRolleri"/>).
/// Yerel hesapların görevleri burada değil AspNetUserRoles'tadır. Fakülte API 2.1.0'dan önceki kayıtlar sicille
/// yazılmıştı: BolumGorevAtamaEpostasi migration'ı e-postası bulunabilenleri taşıdı; bulunamayanlarda Eposta boştur ve
/// kayıt ne ekranda gösterilir ne de uygulanır (silinmez).
/// </summary>
public class BolumGorevAtamasi
{
    public int Id { get; set; }

    [MaxLength(150)]
    public string Fakulte { get; set; } = string.Empty;

    [MaxLength(150)]
    public string Bolum { get; set; } = string.Empty;

    /// <summary>Eski (fakülte API 2.1.0 öncesi) kayıtların anahtarı; yeni kayıtlarda boş.</summary>
    [MaxLength(32)]
    public string? Sicil { get; set; }

    /// <summary>Personelin küçük harfli kurumsal e-postası; taşınamamış eski kayıtlarda boş.</summary>
    [MaxLength(254)]
    public string? Eposta { get; set; }

    [MaxLength(50)]
    public string Rol { get; set; } = string.Empty;

    /// <summary>Atayan başkanın kullanıcı kimliği (yabancı anahtar yok: hesap silinse de kayıt kalır).</summary>
    [MaxLength(450)]
    public string AtayanKullaniciId { get; set; } = string.Empty;

    public DateTime AtamaZamaniUtc { get; set; }
}
