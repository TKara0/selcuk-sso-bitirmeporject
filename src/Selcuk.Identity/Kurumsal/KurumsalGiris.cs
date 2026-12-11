using System.Security.Claims;
using Microsoft.AspNetCore.Identity;
using Selcuk.Identity.Data;
using Selcuk.Identity.Denetim;
using Selcuk.Identity.Hesap;
using Selcuk.Identity.Oidc;
using Selcuk.Identity.Yonetim;

namespace Selcuk.Identity.Kurumsal;

public enum KurumsalGirisSonucu
{
    Basarili,
    IkiAdimGerekli,

    /// <summary>Yanlış şifre, olmayan veya kilitli hesap, bulunamayan kişi: kullanıcıya hep aynı mesaj.</summary>
    Reddedildi,

    /// <summary>Servise ulaşılamadı (ağ hatası, zaman aşımı, 5xx); giriş reddedilir (fail closed).</summary>
    ServisHatasi,

    /// <summary>
    /// Servis beklenmeyen bir yanıt verdi (ör. 422 veya sözleşmeye uymayan gövde); giriş reddedilir, kullanıcıya genel
    /// mesaj, günlüğe "sözleşme uyuşmuyor".
    /// </summary>
    SozlesmeUyusmuyor,

    /// <summary>Öğrenci e-postasıyla giriş kapalı (KurumsalHesap:OgrenciGirisi); API'ye istek atılmadı.</summary>
    OgrenciGirisiKapali,
}

/// <summary>
/// Kurumsal e-posta ve şifreyle giriş. Şifreyi fakülte API'si doğrular; hiçbir yerde saklanmaz ve her girişte yeniden
/// sorulur. İlk başarılı girişte şifresiz (PasswordHash boş) kullanıcı oluşturulur ve Identity'nin AspNetUserLogins
/// tablosunda "KurumsalHesap" sağlayıcısıyla işaretlenir; profil ve roller her girişte yenilenir. Yerel hesaplar
/// hiçbir zaman devralınmaz. Kilit, hatalı deneme sayacı ve iki aşamalı doğrulama yerel girişteki gibidir.
/// Fakülte API 2.1.0: personel küçük harfli e-postasıyla tanınır (sicil yoktur). Profili danışman listesinden
/// (GET birim/{kod}/danismanlar) veya /ayarlar'daki bölüm başkanı satırından gelir; ikisinde de olmayan personel
/// bulunamaz. Danışmanlık GET danisman/{eposta} ile anlaşılır (404 = danışman değil, hata değil).
/// </summary>
public sealed class KurumsalGiris(
    KurumsalHesapAyarlari ayarlar,
    KurumsalApiIstemcisi api,
    KurumsalAyarKaynagi ayarKaynagi,
    KurumsalRolleri kurumsalRolleri,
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

    /// <summary>Beklenmeyen servis yanıtı: ayrıntı (durum kodu) yalnızca günlükte.</summary>
    public const string SozlesmeHataMesaji =
        "Üniversite hesabıyla giriş şu an tamamlanamadı. Yerel hesabınla giriş yapabilirsin.";

    public const string OgrenciGirisiKapaliMesaji =
        "Öğrenci e-postasıyla giriş şu an kapalı. Yerel hesabınla giriş yapabilirsin.";

    /// <summary>Kişi bulundu ama öğrenim durumu girişe kapalı.</summary>
    private const string EngelliDurumNedeni = "ogrenim-durumu-engelli";

    /// <summary>Eposta (personel) veya OgrenciNo (öğrenci) kullanıcı claim'i olarak saklanır; yalnızca biri dolu.</summary>
    private sealed record Kisi(
        string KullaniciAdi, string AdSoyad, string Fakulte, string? Bolum, IReadOnlyList<string> Roller,
        string? Eposta = null, string? OgrenciNo = null);

    /// <summary>Kurumsal giriş açık ve girilen değer iki alan adından biriyle bitiyor.</summary>
    public bool KurumsalAdresMi(string girilen) =>
        ayarlar.Etkin
        && (girilen.EndsWith("@" + ayarlar.OgrenciAlanAdi, StringComparison.OrdinalIgnoreCase)
            || girilen.EndsWith("@" + ayarlar.PersonelAlanAdi, StringComparison.OrdinalIgnoreCase));

    public async Task<KurumsalGirisSonucu> GirisAsync(string girilen, string sifre, CancellationToken cancellationToken)
    {
        var eposta = girilen.Trim().ToLowerInvariant();
        var mevcut = await userManager.FindByLoginAsync(Saglayici, eposta) ?? await userManager.FindByEmailAsync(eposta);
        var ogrenciAdresi = eposta.EndsWith("@" + ayarlar.OgrenciAlanAdi, StringComparison.Ordinal);

        // Öğrenci e-postası yalnızca öğrenci girişi açık VE numara kuralı seçili iken API'ye gönderilir
        // (KurumsalHesap:OgrenciGirisi + OgrenciNoKurali=EpostaYerelKismi; varsayılan kapalı).
        if (ogrenciAdresi && !ayarlar.OgrenciGirisiEtkin)
        {
            Reddet(mevcut, eposta, "ogrenci-girisi-kapali");
            return KurumsalGirisSonucu.OgrenciGirisiKapali;
        }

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

        // EpostaYerelKismi kuralı: numaraya çevrilemeyen öğrenci adresi için şifre API'ye hiç gönderilmez.
        if (ogrenciAdresi && OgrenciNumarasi(yerel) is null)
        {
            return Reddet(mevcut, eposta, "kisi-bulunamadi");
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

            (kisi, bulunamadiNedeni) = ogrenciAdresi
                ? await OgrenciBulAsync(yerel, cancellationToken)
                : await PersonelBulAsync(eposta, yerel, cancellationToken);
        }
        catch (KurumsalServisException ex)
        {
            // Yalnızca neden kodu ve alttaki hatanın türü: istek ve yanıt içeriği loglanmaz.
            logger.LogWarning("Kurumsal hesap doğrulama servisi hatası: {Neden} ({Tur})",
                ex.Neden, ex.InnerException?.GetType().Name);
            var tur = ex.SozlesmeUyusmuyor ? "sozlesme-uyusmuyor" : "ulasilamiyor";
            denetim.Ekle(DenetimOlayi.KurumsalServisHatasi, DenetimSonucu.Basarisiz, mevcut?.Id,
                ayrinti: $"neden={ex.Neden}; tur={tur}" + (mevcut is null ? "; " + Ozet(eposta) : string.Empty));
            return ex.SozlesmeUyusmuyor ? KurumsalGirisSonucu.SozlesmeUyusmuyor : KurumsalGirisSonucu.ServisHatasi;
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

    /// <summary>
    /// EpostaYerelKismi kuralı: yerel kısım tamamen rakamsa ve API'nin öğrenci numarası kalıbına (5-15 hane) uyuyorsa
    /// öğrenci numarasıdır; değilse null. Varsayım: Selçuk'ta öğrenci e-postası numara@ogr.selcuk.edu.tr biçimindedir
    /// (gerçek test hesabıyla doğrulanmadı).
    /// </summary>
    public static string? OgrenciNumarasi(string yerelKisim) =>
        yerelKisim.Length is >= 5 and <= 15 && yerelKisim.All(char.IsAsciiDigit) ? yerelKisim : null;

    private async Task<(Kisi?, string?)> OgrenciBulAsync(string yerel, CancellationToken cancellationToken)
    {
        // Şifre API'de doğrulandıktan sonra: GET /ogrenci/{no} 200 dönmeli (404 → ret).
        if (OgrenciNumarasi(yerel) is not { } ogrenciNo
            || await api.OgrenciAsync(ogrenciNo, cancellationToken) is not { } ogrenci)
        {
            return (null, "kisi-bulunamadi");
        }

        if (ayarlar.EngelliOgrenimDurumlari.Contains(ogrenci.OgrenimDurumu!.Trim()))
        {
            return (null, EngelliDurumNedeni);
        }

        return (new Kisi(ogrenciNo, ogrenci.AdSoyad.Trim(), ogrenci.Fakulte!.Trim(),
            FakulteKurallari.BolumAdi(ogrenci.Bolum!), [Roller.Ogrenci], OgrenciNo: ogrenciNo), null);
    }

    /// <summary>
    /// Personel e-postayla bulunur: /ayarlar'da bölüm başkanı olarak veya (danışmansa) bölüm danışman listelerinde. Tam
    /// olarak bir bölümde bulunmalıdır; hiç bulunamazsa veya birden çok bölümde görünürse reddedilir (en az yetki).
    /// </summary>
    private async Task<(Kisi?, string?)> PersonelBulAsync(string eposta, string yerel, CancellationToken cancellationToken)
    {
        var bolumler = await ayarKaynagi.BolumlerAsync(cancellationToken);

        // 404: bu e-postayla danışman yok (hata değil; danisman rolü verilmez).
        var ogrenciSayisi = await api.DanismanOgrenciSayisiAsync(eposta, cancellationToken);

        var bulunanlar = bolumler
            .Where(b => KurumsalAyarKaynagi.BaskaniMi(b, eposta) && !string.IsNullOrWhiteSpace(b.BolumBaskani))
            .Select(b => (Bolum: b, UnvanAdSoyad: b.BolumBaskani!))
            .ToList();
        if (ogrenciSayisi is not null)
        {
            // Sırayla (paralel istek atılmaz); tanımsız birim (404) atlanır.
            foreach (var bolum in bolumler)
            {
                var birim = await api.BirimDanismanlariAsync(bolum.BirimKod!.Trim(), cancellationToken);
                if (birim?.Danismanlar!.FirstOrDefault(d =>
                        string.Equals(d.Eposta?.Trim(), eposta, StringComparison.OrdinalIgnoreCase)) is { } danisman)
                {
                    // Danışman listesindeki ad, başkan satırındakinden önce gelir.
                    bulunanlar.Insert(0, (bolum, danisman.UnvanAdSoyad!));
                }
            }
        }

        var bolumSecenekleri = bulunanlar
            .Select(b => (Fakulte: b.Bolum.Fakulte!.Trim(), Bolum: KurumsalAyarKaynagi.BolumAdi(b.Bolum)))
            .Distinct().ToList();
        if (bolumSecenekleri.Count != 1)
        {
            return (null, bolumSecenekleri.Count == 0 ? "kisi-bulunamadi" : "kisi-belirsiz");
        }

        var (fakulte, bolumAdi) = bolumSecenekleri[0];
        var (unvan, adSoyad) = FakulteKurallari.UnvanAyir(bulunanlar[0].UnvanAdSoyad);
        var roller = KurumsalKurallar.PersonelRolleri(unvan, ogrenciSayisi > 0);
        if (bolumler.Any(b => KurumsalAyarKaynagi.BaskaniMi(b, eposta)
                && b.Fakulte!.Trim() == fakulte && KurumsalAyarKaynagi.BolumAdi(b) == bolumAdi))
        {
            roller.Add(Roller.BolumBaskani);
        }

        // API'den hesaplanan roller (başkanlık dahil) + EkRoller + bölüm başkanının atamaları.
        roller = kurumsalRolleri.YapilandirmaylaBirlestir(roller, eposta, fakulte, bolumAdi);
        roller = await kurumsalRolleri.AtamalarlaBirlestirAsync(roller, eposta, fakulte, bolumAdi, cancellationToken);

        return (new Kisi(yerel, adSoyad, fakulte, bolumAdi, roller, Eposta: eposta), null);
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
    /// "personel_eposta" / "ogrenci_no" kullanıcı claim'leri (AspNetUserClaims; şema değişmez) her kurumsal girişte
    /// API'deki değere eşitlenir. id_token ve userinfo'ya yalnızca profile kapsamıyla girer (<see cref="OidcKimlik"/>).
    /// Fakülte API 2.1.0'dan önce yazılmış "sicil" claim'lerine dokunulmaz (silinmez, artık yenilenmez ve kimlik değildir).
    /// </summary>
    private async Task<bool> KimlikClaimleriniYenileAsync(ApplicationUser user, Kisi kisi)
    {
        var hedef = kisi.Eposta is { } eposta ? new Claim(OidcKimlik.PersonelEpostaClaim, eposta)
            : new Claim(OidcKimlik.OgrenciNoClaim, kisi.OgrenciNo!);
        var mevcut = (await userManager.GetClaimsAsync(user))
            .Where(c => c.Type is OidcKimlik.PersonelEpostaClaim or OidcKimlik.OgrenciNoClaim).ToList();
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
