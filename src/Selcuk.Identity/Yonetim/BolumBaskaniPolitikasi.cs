using System.Globalization;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Selcuk.Identity.Data;
using Selcuk.Identity.Kurumsal;
using static OpenIddict.Abstractions.OpenIddictConstants;

namespace Selcuk.Identity.Yonetim;

/// <summary>
/// Bölüm yönetimi ekranlarının politikası. Üç ayrı şart: güncel kaynakta bölüm başkanlığı, kullanıcı kaydında dolu
/// bölüm ve yakın zamanda yapılmış kimlik doğrulama. Şartlar ayrı olduğu için sayfa hangisinin sağlanmadığına göre
/// 403, yeniden giriş veya "bölüm bilgin bulunamadı" gösterir. Sonraki yönetim ekranları da bu politikayı kullanır.
/// </summary>
public static class BolumBaskaniPolitikasi
{
    public const string Ad = "BolumBaskani";

    public static readonly TimeSpan TazelikSuresi = TimeSpan.FromMinutes(15);

    public static IServiceCollection AddBolumYonetimi(this IServiceCollection services)
    {
        services.AddScoped<BolumBaskanligi>();
        services.AddScoped<KurumsalRolleri>();
        services.AddScoped<BolumYonetimi>();
        services.AddScoped<BolumErisimi>();
        services.AddScoped<BolumErisimYonetimi>();
        services.AddScoped<IAuthorizationHandler, BolumBaskaniDenetleyici>();
        services.AddAuthorizationBuilder().AddPolicy(Ad, politika => politika
            .RequireAuthenticatedUser()
            .AddRequirements(new BaskanlikSarti(), new BolumSarti(), new TazeKimlikSarti()));
        return services;
    }
}

public sealed class BaskanlikSarti : IAuthorizationRequirement;

public sealed class BolumSarti : IAuthorizationRequirement;

public sealed class TazeKimlikSarti : IAuthorizationRequirement;

/// <summary>
/// Kullanıcı şu anda bölüm başkanı mı. Çerezdeki role claim'ine bakılmaz: yerel hesapta AspNetUserRoles; kurumsal
/// hesapta AspNetUserRoles ve iki kaynaktan biri: canlı yapılandırmadaki KurumsalHesap:EkRoller:{e-posta} (dosya
/// değişince yeniden okunur) veya fakülte API'sinin /ayarlar'ında kullanıcının bölümü için bolum_baskani_eposta (5 dk
/// önbellek). API kullanılamazsa API kaynaklı başkanlık verilmez (fail-closed); yapılandırmadaki geçerli kalır.
/// </summary>
public sealed class BolumBaskanligi(
    UserManager<ApplicationUser> userManager,
    KurumsalHesapAyarlari ayarlar,
    KurumsalAyarKaynagi ayarKaynagi,
    IConfiguration configuration)
{
    public async Task<bool> GuncelBaskanMiAsync(ApplicationUser user, CancellationToken cancellationToken = default)
    {
        if (!await userManager.IsInRoleAsync(user, Roller.BolumBaskani))
        {
            return false;
        }

        var kurumsal = (await userManager.GetLoginsAsync(user)).FirstOrDefault(l => l.LoginProvider == KurumsalGiris.Saglayici);
        if (kurumsal is null)
        {
            return true;
        }

        if (!ayarlar.Etkin)
        {
            return false;
        }

        // Kurumsal hesabın anahtarı normalize edilmiş e-postadır (AspNetUserLogins.ProviderKey).
        var eposta = kurumsal.ProviderKey;
        if ((configuration.GetSection($"{KurumsalHesapAyarlari.Bolum}:EkRoller:{eposta}").Get<string[]>() ?? [])
            .Contains(Roller.BolumBaskani, StringComparer.Ordinal))
        {
            return true;
        }

        return await ayarKaynagi.BaskanMiAsync(eposta, user.Fakulte, user.Bolum, cancellationToken);
    }
}

public sealed class BolumBaskaniDenetleyici(
    UserManager<ApplicationUser> userManager,
    BolumBaskanligi baskanlik,
    TimeProvider zaman) : IAuthorizationHandler
{
    public async Task HandleAsync(AuthorizationHandlerContext context)
    {
        var sartlar = context.PendingRequirements
            .Where(s => s is BaskanlikSarti or BolumSarti or TazeKimlikSarti).ToList();
        if (sartlar.Count == 0 || await userManager.GetUserAsync(context.User) is not { } user)
        {
            return;
        }

        foreach (var sart in sartlar)
        {
            var saglandi = sart switch
            {
                BaskanlikSarti => await baskanlik.GuncelBaskanMiAsync(user),
                BolumSarti => !string.IsNullOrWhiteSpace(user.Bolum),
                _ => Taze(context.User.FindFirst(Claims.AuthenticationTime)?.Value),
            };
            if (saglandi)
            {
                context.Succeed(sart);
            }
        }
    }

    /// <summary>auth_time yoksa (eski oturum) veya okunamıyorsa süresi dolmuş sayılır.</summary>
    private bool Taze(string? authTime) =>
        long.TryParse(authTime, NumberStyles.None, CultureInfo.InvariantCulture, out var saniye)
        && zaman.GetUtcNow() - DateTimeOffset.FromUnixTimeSeconds(saniye) <= BolumBaskaniPolitikasi.TazelikSuresi;
}
