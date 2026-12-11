using Microsoft.EntityFrameworkCore;
using Selcuk.Identity.Data;
using Selcuk.Identity.Kurumsal;

namespace Selcuk.Identity.Yonetim;

/// <summary>
/// Kurumsal personelin API'den hesaplanan rollerine (bölüm başkanlığı /ayarlar'dan dahil) yerel kaynakları ekler: önce
/// yapılandırma (EkRoller), sonra bölüm başkanının atamaları. Kişi küçük harfli kurumsal e-postasıyla tanınır. Kurumsal
/// giriş ve Bölüm yönetimi ekranı aynı birleştirmeyi kullanır.
/// </summary>
public sealed class KurumsalRolleri(
    KurumsalHesapAyarlari ayarlar,
    ApplicationDbContext db,
    ILogger<KurumsalRolleri> logger)
{
    public List<string> YapilandirmaylaBirlestir(IReadOnlyList<string> roller, string eposta, string fakulte, string? bolum)
    {
        if (!ayarlar.EkRoller.TryGetValue(eposta, out var ek))
        {
            return [.. roller];
        }

        List<string> birlikte = [.. roller.Union(ek, StringComparer.Ordinal)];
        var hatalar = RolDogrulayici.Hatalar(birlikte, fakulte, bolum);
        if (hatalar.Count == 0)
        {
            return birlikte;
        }

        // Eşleme kişinin türüne veya birimine uymuyorsa hiç ek rol verilmez (en az yetki).
        logger.LogError("KurumsalHesap:EkRoller:{Eposta} uygulanmadı: {Hatalar}", eposta, string.Join(" ", hatalar));
        return [.. roller];
    }

    /// <summary>
    /// Yalnızca atanabilir listedeki, kişinin şimdiki fakülte ve bölümüyle eşleşen ve doğrulayıcıdan geçen atamalar
    /// eklenir: tabloya elle yazılmış bir bolum_baskani satırı veya bölüm değiştirmiş kişinin eski ataması yok sayılır.
    /// E-postaya taşınamamış eski sicil kayıtları (Eposta boş) hiçbir kişiye uygulanmaz.
    /// </summary>
    public async Task<List<string>> AtamalarlaBirlestirAsync(
        IReadOnlyList<string> roller, string eposta, string fakulte, string? bolum, CancellationToken cancellationToken)
    {
        List<string> sonuc = [.. roller];
        if (bolum is null)
        {
            return sonuc;
        }

        var atanan = await db.BolumGorevAtamalari.AsNoTracking()
            .Where(a => a.Fakulte == fakulte && a.Bolum == bolum && a.Eposta == eposta)
            .Select(a => a.Rol)
            .ToListAsync(cancellationToken);
        foreach (var rol in atanan.Order(StringComparer.Ordinal))
        {
            if (!sonuc.Contains(rol, StringComparer.Ordinal)
                && Roller.BolumBaskaniAtayabilir.Contains(rol, StringComparer.Ordinal)
                && RolDogrulayici.Hatalar([.. sonuc, rol], fakulte, bolum).Count == 0)
            {
                sonuc.Add(rol);
            }
        }

        return sonuc;
    }
}
