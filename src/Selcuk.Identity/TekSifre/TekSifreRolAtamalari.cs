using System.Security.Claims;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Identity;
using Selcuk.Identity.Data;
using Selcuk.Identity.Oidc;
using static OpenIddict.Abstractions.OpenIddictConstants;

namespace Selcuk.Identity.TekSifre;

/// <summary>
/// <c>TekSifreUyum:RolAtamalari</c>'nı gerçek (kurumsal veya yerel) kullanıcılara uygular: her girişte (kimlik sunucusu
/// oturum çerezi yazılırken) kullanıcının kullanıcı adına veya sicil claim'ine uyan atamaların rolleri
/// <see cref="TekSifreRolleri.RolClaimi"/> olarak saklanır; ayardan çıkarılan atamanın rolü aynı anda kaldırılır
/// (<see cref="TekSifreRolleri.RolAtamasiClaimi"/> işaretinden bilinir). Yalnızca uyum modunda çalışır. Rol kataloğu
/// değişmez; bu roller yalnızca TekSifre istemcilerine giden rol kümesine girer (<see cref="TekSifreRolleri.Hesapla"/>),
/// bizim istemcilerimizin token'larına ve erişim kararına girmez.
/// </summary>
public static class TekSifreRolAtamalari
{
    /// <summary>Kimlik sunucusu çerezi yazılırken (her giriş ve yeniden imzalama) çağrılır.</summary>
    public static async Task OturumAcilirkenAsync(CookieSigningInContext context)
    {
        var yapilandirma = context.HttpContext.RequestServices.GetService<TekSifreYapilandirmasi>();
        if (yapilandirma is not { Etkin: true } || context.Principal?.FindFirst(Claims.Subject)?.Value is not { } kimlik)
        {
            return;
        }

        var userManager = context.HttpContext.RequestServices.GetRequiredService<UserManager<ApplicationUser>>();
        if (await userManager.FindByIdAsync(kimlik) is { } user)
        {
            await EsitleAsync(userManager, user, yapilandirma.RolAtamalari);
        }
    }

    /// <summary>Kullanıcıya uyan atamaların rollerini ekler, artık uymayanları kaldırır; değişiklik yoksa yazmaz.</summary>
    public static async Task EsitleAsync(UserManager<ApplicationUser> userManager, ApplicationUser user,
        IReadOnlyList<TekSifreRolAtamasi> atamalar)
    {
        var claimler = await userManager.GetClaimsAsync(user);
        var sicil = claimler.FirstOrDefault(c => c.Type == OidcKimlik.SicilClaim)?.Value;
        var istenen = atamalar
            .Where(a => (a.KullaniciAdi is not null && string.Equals(a.KullaniciAdi, user.UserName, StringComparison.OrdinalIgnoreCase))
                        || (a.Sicil is not null && sicil is not null && string.Equals(a.Sicil, sicil, StringComparison.Ordinal)))
            .Select(a => a.Rol)
            .ToHashSet(StringComparer.Ordinal);
        var isaretli = claimler.Where(c => c.Type == TekSifreRolleri.RolAtamasiClaimi).Select(c => c.Value).ToHashSet(StringComparer.Ordinal);
        var roller = claimler.Where(c => c.Type == TekSifreRolleri.RolClaimi).Select(c => c.Value).ToHashSet(StringComparer.Ordinal);

        var kaldirilacak = new List<Claim>();
        foreach (var rol in isaretli.Except(istenen))
        {
            kaldirilacak.Add(new Claim(TekSifreRolleri.RolAtamasiClaimi, rol));
            if (roller.Contains(rol))
            {
                kaldirilacak.Add(new Claim(TekSifreRolleri.RolClaimi, rol));
            }
        }

        var eklenecek = new List<Claim>();
        // Rol kullanıcıda başka kaynaktan (ör. dosyadaki demo kullanıcı tanımı) zaten varsa işaretlenmez: atama ayardan
        // çıkarıldığında o rol kaldırılmasın.
        foreach (var rol in istenen.Except(isaretli).Where(r => !roller.Contains(r)))
        {
            eklenecek.Add(new Claim(TekSifreRolleri.RolAtamasiClaimi, rol));
            eklenecek.Add(new Claim(TekSifreRolleri.RolClaimi, rol));
        }

        if (kaldirilacak.Count > 0)
        {
            Basarili(await userManager.RemoveClaimsAsync(user, kaldirilacak));
        }

        if (eklenecek.Count > 0)
        {
            Basarili(await userManager.AddClaimsAsync(user, eklenecek));
        }

        static void Basarili(IdentityResult sonuc)
        {
            if (!sonuc.Succeeded)
            {
                throw new InvalidOperationException(
                    "TekSifre rol ataması uygulanamadı: " + string.Join("; ", sonuc.Errors.Select(e => e.Description)));
            }
        }
    }
}
