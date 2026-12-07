using System.Collections.Immutable;
using System.Text.Json;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.WebUtilities;
using OpenIddict.Abstractions;
using Selcuk.Identity.Data;
using Selcuk.Identity.Denetim;
using Selcuk.Identity.TekSifre;
using Selcuk.Identity.Yonetim;

namespace Selcuk.Identity.Oidc;

/// <summary>
/// İstemci bazlı erişim izni. İstemcinin özel ayarlarındaki (OpenIddict "Properties") izinliRoller ve
/// izinliKullaniciAdlari listelerinin ikisi de boşsa herkes girebilir; biri doluysa kullanıcı en az birine uymalıdır
/// (rollerinden biri listede veya kullanıcı adı listede; büyük/küçük harf duyarsız). Authorize (kod verilmeden önce),
/// token uç noktası (yetkilendirme kodu ve refresh token) ve Uygulamalarım sayfası aynı kuralı kullanır.
/// mfaZorunlu (true) istemciye yalnızca iki aşamalı doğrulanmış oturumdan (amr "mfa") kod ve token verilir.
/// </summary>
public sealed class IstemciErisimi(
    IOpenIddictApplicationManager applicationManager,
    UserManager<ApplicationUser> userManager,
    DenetimKaydedici denetim,
    BolumErisimi bolumErisimi)
{
    public async Task<bool> IzinliMiAsync(object uygulama, ApplicationUser user, CancellationToken cancellationToken = default) =>
        await KararAsync(uygulama, user, cancellationToken) == ErisimKarari.Izinli;

    /// <summary>
    /// Genel izin (izinliRoller, izinliKullaniciAdlari) ve ardından bölüm başkanının daralttığı erişim
    /// (<see cref="BolumErisimi"/>). Bölüm kısıtı yalnızca genel izni olan kullanıcıyı ayrı bir sonuçla reddeder.
    /// </summary>
    public async Task<ErisimKarari> KararAsync(object uygulama, ApplicationUser user, CancellationToken cancellationToken = default)
    {
        var ozellikler = await applicationManager.GetPropertiesAsync(uygulama, cancellationToken);
        if (TekSifreBaslangici.TekSifreIstemcisi(ozellikler))
        {
            // TekSifre istemcisinde izinliRoller TekSifre rol adlarıdır (Ogrenci, BolumBaskani, ...); kataloğumuzdaki
            // komisyon/kurul rolleri sayılmaz.
            return TekSifreIzinli(ozellikler, TekSifreRolleri.Hesapla(
                await userManager.GetRolesAsync(user), await userManager.GetClaimsAsync(user)))
                ? ErisimKarari.Izinli
                : ErisimKarari.RolYok;
        }

        var roller = await userManager.GetRolesAsync(user);
        if (!Izinli(ozellikler, user.UserName, roller))
        {
            return ErisimKarari.RolYok;
        }

        return await bolumErisimi.EngelliMiAsync(
            await applicationManager.GetClientIdAsync(uygulama, cancellationToken), ozellikler, user, roller, cancellationToken)
            ? ErisimKarari.BolumKisiti
            : ErisimKarari.Izinli;
    }

    /// <summary>Authorize ve token uç noktası: izin yoksa denetim kaydına yazar; bölüm kısıtında neden=bolum_kisiti.</summary>
    public async Task<ErisimKarari> KararAsync(object uygulama, ApplicationUser user, string uc,
        CancellationToken cancellationToken = default)
    {
        var karar = await KararAsync(uygulama, user, cancellationToken);
        if (karar != ErisimKarari.Izinli)
        {
            denetim.Ekle(DenetimOlayi.IstemciErisimiReddedildi, DenetimSonucu.Basarisiz, user.Id,
                await applicationManager.GetClientIdAsync(uygulama, cancellationToken),
                karar == ErisimKarari.BolumKisiti ? $"uc={uc}; neden=bolum_kisiti" : $"uc={uc}");
        }

        return karar;
    }

    /// <summary>TekSifre istemcisi için: izinliRoller boşsa herkes, doluysa TekSifre rollerinden en az biri listede (harf duyarsız).</summary>
    public static bool TekSifreIzinli(ImmutableDictionary<string, JsonElement> ozellikler, IEnumerable<string> tekSifreRolleri)
    {
        var izinliRoller = Liste(ozellikler, Istemciler.IzinliRollerOzelligi);
        return izinliRoller is { Count: 0 } || (izinliRoller is not null && tekSifreRolleri.Any(izinliRoller.Contains));
    }

    /// <summary>İzin yoksa denetim kaydına "İstemciye erişim reddedildi" yazar (client_id ile).</summary>
    public async Task<bool> IzinliMiAsync(object uygulama, ApplicationUser user, string uc,
        CancellationToken cancellationToken = default) =>
        await KararAsync(uygulama, user, uc, cancellationToken) == ErisimKarari.Izinli;

    public async Task<bool> MfaZorunluMuAsync(object uygulama, CancellationToken cancellationToken = default) =>
        MfaZorunlu(await applicationManager.GetPropertiesAsync(uygulama, cancellationToken));

    /// <summary>Yalnızca açıkça true ise; ayar yoksa veya başka bir değerse istemci 2FA istemez (önceki davranış).</summary>
    public static bool MfaZorunlu(ImmutableDictionary<string, JsonElement> ozellikler) =>
        ozellikler.TryGetValue(Istemciler.MfaZorunluOzelligi, out var deger) && deger.ValueKind == JsonValueKind.True;

    /// <summary>
    /// Dönüş adresi (2FA kurulum sayfasındaki returnUrl) mfaZorunlu bir istemcinin authorize isteğiyse true; kurulum
    /// sayfası "Bu uygulama iki aşamalı doğrulama gerektiriyor" mesajını buna göre gösterir.
    /// </summary>
    public async Task<bool> DonusAdresiMfaGerektiriyorMuAsync(string? donusAdresi, CancellationToken cancellationToken = default)
    {
        if (donusAdresi is null || !donusAdresi.StartsWith("/connect/authorize?", StringComparison.Ordinal))
        {
            return false;
        }

        var clientId = QueryHelpers.ParseQuery(donusAdresi[donusAdresi.IndexOf('?')..])["client_id"].ToString();
        return !string.IsNullOrEmpty(clientId)
            && await applicationManager.FindByClientIdAsync(clientId, cancellationToken) is { } uygulama
            && await MfaZorunluMuAsync(uygulama, cancellationToken);
    }

    public static bool Izinli(ImmutableDictionary<string, JsonElement> ozellikler, string? kullaniciAdi,
        IEnumerable<string> roller)
    {
        var izinliRoller = Liste(ozellikler, Istemciler.IzinliRollerOzelligi);
        var izinliAdlar = Liste(ozellikler, Istemciler.IzinliKullaniciAdlariOzelligi);
        if (izinliRoller is { Count: 0 } && izinliAdlar is { Count: 0 })
        {
            return true;
        }

        // Dizi olmayan (hatalı biçimli) bir ayar null döner: istemci kısıtlı sayılır ve o listeye kimse uymaz.
        return (kullaniciAdi is not null && izinliAdlar?.Contains(kullaniciAdi) == true)
            || (izinliRoller is not null && roller.Any(izinliRoller.Contains));
    }

    /// <summary>Ayar yoksa boş küme, dizi ise içindeki adlar, başka bir türdeyse null.</summary>
    internal static HashSet<string>? Liste(ImmutableDictionary<string, JsonElement> ozellikler, string ad)
    {
        if (!ozellikler.TryGetValue(ad, out var deger) || deger.ValueKind is JsonValueKind.Null or JsonValueKind.Undefined)
        {
            return new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        }

        return deger.ValueKind == JsonValueKind.Array
            ? deger.EnumerateArray()
                .Where(e => e.ValueKind == JsonValueKind.String && !string.IsNullOrWhiteSpace(e.GetString()))
                .Select(e => e.GetString()!.Trim())
                .ToHashSet(StringComparer.OrdinalIgnoreCase)
            : null;
    }
}

/// <summary>İstemci erişim kararı: izinli, genel izin yok, ya da genel izin var ama bölüm başkanı kapatmış.</summary>
public enum ErisimKarari
{
    Izinli,
    RolYok,
    BolumKisiti,
}
