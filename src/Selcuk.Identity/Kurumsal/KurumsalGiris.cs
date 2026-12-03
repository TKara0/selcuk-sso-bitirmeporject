using System.Security.Claims;
using Microsoft.AspNetCore.Identity;
using Selcuk.Identity.Data;
using Selcuk.Identity.Denetim;
using Selcuk.Identity.Hesap;
using Selcuk.Identity.Oidc;

namespace Selcuk.Identity.Kurumsal;

public enum KurumsalGirisSonucu
{
    Basarili,
    IkiAdimGerekli,

    /// <summary>Yanlış şifre, olmayan veya kilitli hesap, bulunamayan kişi: kullanıcıya hep aynı mesaj.</summary>
    Reddedildi,

    /// <summary>Servise ulaşılamadı veya beklenmeyen yanıt; giriş reddedilir (fail closed).</summary>
    ServisHatasi,
}

/// <summary>
/// Kurumsal e-posta ve şifreyle giriş. Şifreyi fakülte API'si doğrular; hiçbir yerde saklanmaz ve her girişte yeniden
/// sorulur. İlk başarılı girişte şifresiz (PasswordHash boş) kullanıcı oluşturulur ve Identity'nin AspNetUserLogins
/// tablosunda "KurumsalHesap" sağlayıcısıyla işaretlenir; profil ve roller her girişte yenilenir. Yerel hesaplar
/// hiçbir zaman devralınmaz. Kilit, hatalı deneme sayacı ve iki aşamalı doğrulama yerel girişteki gibidir.
/// </summary>
public sealed class KurumsalGiris(
    KurumsalHesapAyarlari ayarlar,
    KurumsalApiIstemcisi api,
    UserManager<ApplicationUser> userManager,
    KurumsalOturumAcici oturum,
    RolDegisikligiIslemi rolDegisikligi,
    SahteSifreDogrulayici sahteSifre,
    DenetimKaydedici denetim,
    IHttpContextAccessor contextAccessor,
    ILogger<KurumsalGiris> logger)
{
    /// <summary>AspNetUserLogins.LoginProvider; ProviderKey normalize edilmiş kurumsal e-postadır.</summary>
    public const string Saglayici = "KurumsalHesap";

    public const string ServisHataMesaji =
        "Kurumsal hesap doğrulama servisine şu an ulaşılamıyor. Yerel hesabınla giriş yapabilirsin.";

    /// <summary>Kişi bulundu ama öğrenim durumu girişe kapalı.</summary>
    private const string EngelliDurumNedeni = "ogrenim-durumu-engelli";

    /// <summary>Sicil (personel) veya OgrenciNo (öğrenci) kullanıcı claim'i olarak saklanır; yalnızca biri dolu.</summary>
    private sealed record Kisi(
        string KullaniciAdi, string AdSoyad, string Fakulte, string? Bolum, IReadOnlyList<string> Roller,
        string? Sicil = null, string? OgrenciNo = null);

    /// <summary>Kurumsal giriş açık ve girilen değer iki alan adından biriyle bitiyor.</summary>
    public bool KurumsalAdresMi(string girilen) =>
        ayarlar.Etkin
        && (girilen.EndsWith("@" + ayarlar.OgrenciAlanAdi, StringComparison.OrdinalIgnoreCase)
            || girilen.EndsWith("@" + ayarlar.PersonelAlanAdi, StringComparison.OrdinalIgnoreCase));

    public async Task<KurumsalGirisSonucu> GirisAsync(string girilen, string sifre, CancellationToken cancellationToken)
    {
        var eposta = girilen.Trim().ToLowerInvariant();
        var mevcut = await userManager.FindByLoginAsync(Saglayici, eposta) ?? await userManager.FindByEmailAsync(eposta);

        // Kilitli hesapta API'ye hiç sorulmaz.
        if (mevcut is not null && await userManager.IsLockedOutAsync(mevcut))
        {
            sahteSifre.Dogrula(sifre);
            return Reddet(mevcut, eposta, "hesap-kilitli");
        }

        var yerel = eposta[..eposta.LastIndexOf('@')];
        if (!YerelKisimGecerli(yerel) || eposta.Length > KurumsalApiIstemcisi.EnUzunEposta
            || sifre.Length > KurumsalApiIstemcisi.EnUzunSifre)
        {
            return Reddet(mevcut, eposta, "gecersiz-bicim");
        }

        Kisi? kisi;
        string? bulunamadiNedeni;
        try
        {
            if (!await api.DogrulaAsync(eposta, sifre, cancellationToken))
            {
                if (mevcut is not null)
                {
                    await userManager.AccessFailedAsync(mevcut);
                }

                var sonuc = Reddet(mevcut, eposta, "dogrulanmadi");
                if (mevcut is not null && await userManager.IsLockedOutAsync(mevcut))
                {
                    denetim.Ekle(DenetimOlayi.HesapKilitlendi, DenetimSonucu.Basarisiz, mevcut.Id,
                        ayrinti: "neden=hatali-sifre");
                }

                return sonuc;
            }

            (kisi, bulunamadiNedeni) = eposta.EndsWith("@" + ayarlar.OgrenciAlanAdi, StringComparison.Ordinal)
                ? await OgrenciBulAsync(yerel, cancellationToken)
                : await PersonelBulAsync(yerel, cancellationToken);
        }
        catch (KurumsalServisException ex)
        {
            // Yalnızca neden kodu ve alttaki hatanın türü: istek ve yanıt içeriği loglanmaz.
            logger.LogWarning("Kurumsal hesap doğrulama servisi hatası: {Neden} ({Tur})",
                ex.Neden, ex.InnerException?.GetType().Name);
            denetim.Ekle(DenetimOlayi.KurumsalServisHatasi, DenetimSonucu.Basarisiz, mevcut?.Id,
                ayrinti: $"neden={ex.Neden}" + (mevcut is null ? "; " + Ozet(eposta) : string.Empty));
            return KurumsalGirisSonucu.ServisHatasi;
        }

        if (kisi is null)
        {
            // Kullanıcıya aynı genel mesaj; denetim kaydında engel ayrı olay türüdür.
            return Reddet(mevcut, eposta, bulunamadiNedeni!, bulunamadiNedeni == EngelliDurumNedeni
                ? DenetimOlayi.KurumsalGirisEngellendi
                : DenetimOlayi.KurumsalGirisBasarisiz);
        }

        var (user, rollerDegisti) = await KullaniciyiHazirlaAsync(eposta, kisi, cancellationToken);
        if (user is null)
        {
            return Reddet(mevcut, eposta, "hesap-hazirlanamadi");
        }

        if (!await oturum.CanSignInAsync(user) || await userManager.IsLockedOutAsync(user))
        {
            return Reddet(user, eposta, "giris-izni-yok");
        }

        // Yerel girişteki gibi: ikinci adım bekleniyorsa hatalı deneme sayacı sıfırlanmaz.
        var ikiAdim = await userManager.GetTwoFactorEnabledAsync(user);
        var hatirlandi = ikiAdim && await oturum.IsTwoFactorClientRememberedAsync(user);
        if (!ikiAdim || hatirlandi)
        {
            await userManager.ResetAccessFailedCountAsync(user);
        }

        // Roller değiştiyse eski oturumlar kapatıldı; tarayıcıdaki eski oturumun sid'i yeni oturuma taşınmasın.
        if (rollerDegisti && contextAccessor.HttpContext is { } http)
        {
            http.User = new ClaimsPrincipal(new ClaimsIdentity());
        }

        var giris = await oturum.DogrulanmisGirisAsync(user);
        if (giris.RequiresTwoFactor)
        {
            return KurumsalGirisSonucu.IkiAdimGerekli;
        }

        if (!giris.Succeeded)
        {
            return Reddet(user, eposta, "giris-izni-yok");
        }

        denetim.Ekle(DenetimOlayi.KurumsalGirisBasarili, DenetimSonucu.Basarili, user.Id,
            ayrinti: hatirlandi ? "amr=pwd; cihaz-hatirlandi" : "amr=pwd");
        return KurumsalGirisSonucu.Basarili;
    }

    private static bool YerelKisimGecerli(string yerel) =>
        yerel.Length is > 0 and <= 64 && yerel.All(c => char.IsAsciiLetterLower(c) || char.IsAsciiDigit(c) || c is '.' or '_' or '-');

    private KurumsalGirisSonucu Reddet(ApplicationUser? user, string eposta, string neden,
        DenetimOlayi olay = DenetimOlayi.KurumsalGirisBasarisiz)
    {
        // Eşleşen hesap yoksa yazılan e-posta saklanmaz, anahtarlı özeti saklanır (yerel girişteki gibi).
        denetim.Ekle(olay, DenetimSonucu.Basarisiz, user?.Id,
            ayrinti: $"neden={neden}" + (user is null ? "; " + Ozet(eposta) : string.Empty));
        return KurumsalGirisSonucu.Reddedildi;
    }

    private string Ozet(string eposta) => denetim.KullaniciAdiOzeti(userManager.NormalizeName(eposta));

    private async Task<(Kisi?, string?)> OgrenciBulAsync(string ogrenciNo, CancellationToken cancellationToken)
    {
        // Varsayım: öğrenci e-postasının yerel kısmı öğrenci numarasıdır.
        if (!ogrenciNo.All(char.IsAsciiDigit) || await api.OgrenciAsync(ogrenciNo, cancellationToken) is not { } ogrenci)
        {
            return (null, "kisi-bulunamadi");
        }

        if (ayarlar.EngelliOgrenimDurumlari.Contains(ogrenci.OgrenimDurumu!.Trim()))
        {
            return (null, EngelliDurumNedeni);
        }

        return (new Kisi(ogrenciNo, ogrenci.AdSoyad!.Trim(), ogrenci.Fakulte!.Trim(),
            FakulteKurallari.BolumAdi(ogrenci.Bolum!), [Roller.Ogrenci], OgrenciNo: ogrenciNo), null);
    }

    private async Task<(Kisi?, string?)> PersonelBulAsync(string yerel, CancellationToken cancellationToken)
    {
        var eslesenler = (await api.BirimlerAsync(cancellationToken))
            .SelectMany(birim => birim.Personel!.Select(personel => (birim, personel)))
            .Where(e => KurumsalKurallar.PersonelYerelAdi(e.personel.AdSoyad!) == yerel)
            .DistinctBy(e => e.personel.Sicil)
            .ToList();

        // Aynı e-postayı üreten birden çok kişi varsa hangisi olduğu bilinemez: reddedilir.
        if (eslesenler.Count != 1)
        {
            return (null, eslesenler.Count == 0 ? "kisi-bulunamadi" : "kisi-belirsiz");
        }

        var (birim, kisi) = eslesenler[0];
        var fakulte = birim.Fakulte!.Trim();
        var bolum = FakulteKurallari.BirimdenBolum(birim.BirimAdi);
        var danisman = FakulteKurallari.AkademikMi(kisi.Unvan)
            && await api.DanismanMiAsync(kisi.Sicil!, cancellationToken);
        var roller = KurumsalKurallar.PersonelRolleri(kisi.Unvan!, danisman);

        if (ayarlar.EkRoller.TryGetValue(kisi.Sicil!, out var ek))
        {
            List<string> birlikte = [.. roller.Union(ek, StringComparer.Ordinal)];
            var hatalar = RolDogrulayici.Hatalar(birlikte, fakulte, bolum);
            if (hatalar.Count == 0)
            {
                roller = birlikte;
            }
            else
            {
                // Eşleme kişinin türüne veya birimine uymuyorsa hiç ek rol verilmez (en az yetki).
                logger.LogError("KurumsalHesap:EkRoller:{Sicil} uygulanmadı: {Hatalar}", kisi.Sicil,
                    string.Join(" ", hatalar));
            }
        }

        return (new Kisi(yerel, kisi.AdSoyad!.Trim(), fakulte, bolum, roller, Sicil: kisi.Sicil!.Trim()), null);
    }

    /// <summary>Kullanıcıyı oluşturur veya yeniler. Yapılamıyorsa (ör. aynı adlı yerel hesap) null.</summary>
    private async Task<(ApplicationUser? User, bool RollerDegisti)> KullaniciyiHazirlaAsync(
        string eposta, Kisi kisi, CancellationToken cancellationToken)
    {
        if (RolDogrulayici.Hatalar(kisi.Roller, kisi.Fakulte, kisi.Bolum).Count > 0
            || kisi.AdSoyad.Length > 150 || kisi.Fakulte.Length > 150 || kisi.Bolum?.Length > 150)
        {
            return (null, false);
        }

        var user = await userManager.FindByLoginAsync(Saglayici, eposta);
        if (user is null)
        {
            var yeni = await OlusturAsync(eposta, kisi);
            return (yeni is not null && await KimlikClaimleriniYenileAsync(yeni, kisi) ? yeni : null, false);
        }

        // Yalnızca şifresiz kurumsal hesap güncellenir.
        if (user.PasswordHash is not null)
        {
            return (null, false);
        }

        if (user.AdSoyad != kisi.AdSoyad || user.Fakulte != kisi.Fakulte || user.Bolum != kisi.Bolum || user.Email != eposta)
        {
            user.AdSoyad = kisi.AdSoyad;
            user.Fakulte = kisi.Fakulte;
            user.Bolum = kisi.Bolum;
            user.Email = eposta;
            if (!Basarili(await userManager.UpdateAsync(user), "güncelleme"))
            {
                return (null, false);
            }
        }

        if (!await KimlikClaimleriniYenileAsync(user, kisi))
        {
            return (null, false);
        }

        var mevcutRoller = await userManager.GetRolesAsync(user);
        var eklenecek = kisi.Roller.Except(mevcutRoller, StringComparer.Ordinal).ToList();
        var cikarilacak = mevcutRoller.Except(kisi.Roller, StringComparer.Ordinal).ToList();
        if (eklenecek.Count == 0 && cikarilacak.Count == 0)
        {
            return (user, false);
        }

        var degisiklik = await rolDegisikligi.UygulaAsync(user, eklenecek, cikarilacak, cancellationToken);
        return degisiklik.Degisti && degisiklik.Hatalar.Count == 0 ? (user, true) : (null, false);
    }

    private async Task<ApplicationUser?> OlusturAsync(string eposta, Kisi kisi)
    {
        if (await userManager.FindByNameAsync(kisi.KullaniciAdi) is not null
            || await userManager.FindByEmailAsync(eposta) is not null)
        {
            logger.LogWarning("Kurumsal hesap oluşturulmadı: aynı kullanıcı adı veya e-postayla başka bir hesap var.");
            return null;
        }

        var user = new ApplicationUser
        {
            UserName = kisi.KullaniciAdi,
            Email = eposta,
            EmailConfirmed = true,
            AdSoyad = kisi.AdSoyad,
            Fakulte = kisi.Fakulte,
            Bolum = kisi.Bolum,
        };

        // Şifre verilmez: PasswordHash boş kalır, yerel şifreyle giriş yapılamaz.
        if (!Basarili(await userManager.CreateAsync(user), "oluşturma"))
        {
            return null;
        }

        if (Basarili(await userManager.AddLoginAsync(user, new UserLoginInfo(Saglayici, eposta, "Kurumsal hesap")), "bağlama")
            && Basarili(await userManager.AddToRolesAsync(user, kisi.Roller), "rol atama"))
        {
            return user;
        }

        await userManager.DeleteAsync(user);
        return null;
    }

    /// <summary>
    /// "sicil" / "ogrenci_no" kullanıcı claim'leri (AspNetUserClaims; şema değişmez) her kurumsal girişte API'deki
    /// değere eşitlenir. id_token ve userinfo'ya yalnızca profile kapsamıyla girer (<see cref="OidcKimlik"/>).
    /// </summary>
    private async Task<bool> KimlikClaimleriniYenileAsync(ApplicationUser user, Kisi kisi)
    {
        var hedef = kisi.Sicil is { } sicil ? new Claim(OidcKimlik.SicilClaim, sicil)
            : new Claim(OidcKimlik.OgrenciNoClaim, kisi.OgrenciNo!);
        var mevcut = (await userManager.GetClaimsAsync(user))
            .Where(c => c.Type is OidcKimlik.SicilClaim or OidcKimlik.OgrenciNoClaim).ToList();
        if (mevcut is [var tek] && tek.Type == hedef.Type && tek.Value == hedef.Value)
        {
            return true;
        }

        return (mevcut.Count == 0 || Basarili(await userManager.RemoveClaimsAsync(user, mevcut), "claim silme"))
            && Basarili(await userManager.AddClaimAsync(user, hedef), "claim ekleme");
    }

    private bool Basarili(IdentityResult sonuc, string islem)
    {
        if (!sonuc.Succeeded)
        {
            logger.LogError("Kurumsal hesap {Islem} başarısız: {Kodlar}", islem,
                string.Join(", ", sonuc.Errors.Select(e => e.Code)));
        }

        return sonuc.Succeeded;
    }
}
