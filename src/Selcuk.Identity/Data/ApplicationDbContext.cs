using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;

namespace Selcuk.Identity.Data;

/// <summary>
/// Identity tabloları, OpenIddict tabloları (uygulamalar, yetkilendirmeler, kapsamlar, tokenlar), oturum–istemci
/// kayıtları ve denetim kaydı aynı veritabanında tutulur. OpenIddict varlıkları UseOpenIddict() ile eklenir.
/// </summary>
public class ApplicationDbContext(DbContextOptions<ApplicationDbContext> options)
    : IdentityDbContext<ApplicationUser>(options)
{
    public DbSet<IstemciOturumu> IstemciOturumlari => Set<IstemciOturumu>();

    public DbSet<DenetimKaydi> DenetimKayitlari => Set<DenetimKaydi>();

    public DbSet<BolumGorevAtamasi> BolumGorevAtamalari => Set<BolumGorevAtamasi>();

    public DbSet<BolumSartDegeri> BolumSartDegerleri => Set<BolumSartDegeri>();

    public DbSet<BolumErisimKisiti> BolumErisimKisitlari => Set<BolumErisimKisiti>();

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);

        builder.Entity<IstemciOturumu>(entity =>
        {
            entity.ToTable("IstemciOturumlari");
            entity.HasIndex(o => new { o.Sid, o.ClientId }).IsUnique();
            entity.HasIndex(o => o.KullaniciId);
        });

        builder.Entity<BolumGorevAtamasi>(entity =>
        {
            entity.ToTable("BolumGorevAtamalari");
            // Eski sicil kayıtları ve yeni e-posta kayıtları ayrı ayrı benzersizdir (boş anahtar dizine girmez).
            entity.HasIndex(a => new { a.Fakulte, a.Bolum, a.Sicil, a.Rol }).IsUnique().HasFilter("[Sicil] IS NOT NULL");
            entity.HasIndex(a => new { a.Fakulte, a.Bolum, a.Eposta, a.Rol }).IsUnique().HasFilter("[Eposta] IS NOT NULL");
        });

        builder.Entity<BolumSartDegeri>(entity =>
        {
            entity.ToTable("BolumSartDegerleri");
            entity.HasIndex(d => new { d.Fakulte, d.Bolum, d.Uygulama, d.Anahtar }).IsUnique();
        });

        builder.Entity<BolumErisimKisiti>(entity =>
        {
            entity.ToTable("BolumErisimKisitlari");
            entity.HasIndex(k => new { k.Fakulte, k.Bolum, k.ClientId, k.Rol }).IsUnique();
        });

        builder.Entity<DenetimKaydi>(entity =>
        {
            entity.ToTable("DenetimKayitlari");
            entity.Property(k => k.OlayTuru).HasConversion<string>().HasMaxLength(50);
            entity.Property(k => k.Sonuc).HasConversion<string>().HasMaxLength(20);
            // Saklama süresi temizliği ve kullanıcının güvenlik geçmişi (son kayıtlar) için.
            entity.HasIndex(k => k.ZamanUtc);
            entity.HasIndex(k => new { k.KullaniciId, k.Id });
        });
    }
}
