using Microsoft.EntityFrameworkCore;
using OpenIddict.Abstractions;
using Selcuk.Identity.Data;
using Selcuk.Identity.Denetim;
using Selcuk.Identity.Oidc;

namespace Selcuk.Identity.Yonetim;

/// <param name="Rol">Rol kimliği (genel izinliRoller listesindeki yazım).</param>
/// <param name="Kilitli">Kapatılamayan rol (<see cref="BolumErisimi.KilitliRoller"/>).</param>
/// <param name="KisiSayisi">Bölümde (kullanıcı kaydındaki fakülte ve bölüm) bu role sahip kişi sayısı.</param>
/// <param name="KaybedecekSayisi">
/// Bu rol şimdi kapatılsa o uygulamaya erişimini tamamen kaybedecek kişi sayısı (başka açık rolüyle girmeye devam
/// edenler sayılmaz); yalnızca açık ve kilitsiz rolde anlamlıdır.
/// </param>
public sealed record ErisimRolSatiri(string Rol, string RolAdi, bool Kilitli, bool Kapali, int KisiSayisi, int KaybedecekSayisi);

public sealed record ErisimKarti(string UygulamaKimligi, string Ad, IReadOnlyList<ErisimRolSatiri> Roller);

/// <summary>
/// Bölüm başkanının kendi bölümü için bir rolün bir otomasyona girişini kapatması ve yeniden açması. Bölüm ve fakülte
/// her zaman başkanın kendi kullanıcı kaydından gelir; istekte yalnızca uygulama kimliği ve rol vardır ve ikisi de
/// sunucuda doğrulanır: uygulama 11 bölüm otomasyonundan biri olmalı, rol o uygulamanın genel izinliRoller listesinde
/// olmalı (başkan erişimi yalnızca daraltır, liste dışı rol eklenemez) ve kilitli rol olmamalıdır. Yetki (politika)
/// sayfada denetlenir. Kapatma, rolü kapanmasıyla uygulamaya erişimini tamamen kaybeden kişilerin yalnızca o
/// uygulamadaki açık oturumlarını ve token'larını sonlandırır; yeniden açmak hiçbir oturumu kapatmaz.
/// </summary>
public sealed class BolumErisimYonetimi(
    ApplicationDbContext db,
    IOpenIddictApplicationManager applicationManager,
    BolumErisimi erisim,
    BackChannelLogoutGonderici backChannel,
    TokenIptali tokenIptali,
    DenetimKaydedici denetim,
    TimeProvider zaman)
{
    public async Task<IReadOnlyList<ErisimKarti>> KartlarAsync(ApplicationUser baskan, CancellationToken cancellationToken)
    {
        var (fakulte, bolum) = (baskan.Fakulte ?? string.Empty, baskan.Bolum ?? string.Empty);
        var kisiler = await BolumKisileriAsync(fakulte, bolum, cancellationToken);
        var kapali = await erisim.KapaliRollerAsync(fakulte, bolum, cancellationToken);

        var kartlar = new List<ErisimKarti>();
        foreach (var kimlik in BolumErisimi.OtomasyonKimlikleri)
        {
            if (await KapsamdakiUygulamaAsync(kimlik, cancellationToken) is not { } uygulama)
            {
                continue;
            }

            var kapaliKume = kapali.GetValueOrDefault(kimlik) ?? new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var satirlar = new List<ErisimRolSatiri>();
            foreach (var rol in uygulama.IzinliRoller)
            {
                var kilitli = BolumErisimi.Kilitli(rol);
                var kapaliMi = !kilitli && kapaliKume.Contains(rol);
                var kaybedecek = kilitli || kapaliMi
                    ? 0
                    : Kaybedenler(kisiler, uygulama, kapaliKume, rol).Count;
                satirlar.Add(new ErisimRolSatiri(rol, Roller.Bul(rol)?.Ad ?? rol, kilitli, kapaliMi,
                    kisiler.Count(k => k.Roller.Contains(rol, StringComparer.OrdinalIgnoreCase)), kaybedecek));
            }

            kartlar.Add(new ErisimKarti(kimlik, uygulama.Ad, satirlar));
        }

        return kartlar;
    }

    public async Task<IslemSonucu> KapatAsync(
        ApplicationUser baskan, string? uygulamaKimligi, string? rol, CancellationToken cancellationToken)
    {
        if (!BolumErisimi.BolumuVar(baskan))
        {
            return Reddet(baskan, uygulamaKimligi, rol, "bolum-yok", "Kullanıcı kaydında bölümün yok. İşlem yapılmadı.");
        }

        var dogrulama = await Dogrula(baskan, uygulamaKimligi, rol, cancellationToken);
        if (dogrulama.Sonuc is { } ret)
        {
            return ret;
        }

        var (uygulama, kanonikRol) = dogrulama.Gecerli!.Value;
        var (fakulte, bolum) = (baskan.Fakulte ?? string.Empty, baskan.Bolum ?? string.Empty);
        if (await MevcutAsync(fakulte, bolum, uygulama.Kimlik, kanonikRol, cancellationToken) is not null)
        {
            return new IslemSonucu(true, $"{uygulama.Ad}: {RolAdi(kanonikRol)} için erişim zaten kapalı; değişiklik yapılmadı.");
        }

        // Etkilenen kişiler kapatmadan önce hesaplanır: bu rolün kapanmasıyla erişimini tamamen kaybedenler.
        var kisiler = await BolumKisileriAsync(fakulte, bolum, cancellationToken);
        var kapali = (await erisim.KapaliRollerAsync(fakulte, bolum, cancellationToken)).GetValueOrDefault(uygulama.Kimlik)
            ?? new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var etkilenenler = Kaybedenler(kisiler, uygulama, kapali, kanonikRol);

        var satir = new BolumErisimKisiti
        {
            Fakulte = fakulte, Bolum = bolum, ClientId = uygulama.Kimlik, Rol = kanonikRol,
            KapatanKullaniciId = baskan.Id, KapatmaZamaniUtc = zaman.GetUtcNow().UtcDateTime,
        };
        db.BolumErisimKisitlari.Add(satir);
        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException)
        {
            // Benzersiz dizin: aynı erişim eşzamanlı olarak kapatılmış.
            db.Entry(satir).State = EntityState.Detached;
            return Reddet(baskan, uygulama.Kimlik, kanonikRol, "cakisma", "Erişim aynı anda başka bir işlemle değişti. Tekrar dene.");
        }

        // Yalnızca o uygulamadaki oturumlar ve token'lar; kimlik sunucusu oturumu ve diğer uygulamalar açık kalır.
        var kapatilan = 0;
        foreach (var kisi in etkilenenler)
        {
            kapatilan += await backChannel.KullaniciIstemciOturumlariniKapatAsync(kisi.Id, uygulama.Kimlik, cancellationToken);
            await tokenIptali.KullaniciIstemciyiIptalEtAsync(kisi.Id, uygulama.UygulamaId, cancellationToken);
        }

        denetim.Ekle(DenetimOlayi.BolumErisimKapatildi, DenetimSonucu.Basarili, baskan.Id, uygulama.Kimlik,
            Ayrinti(baskan, uygulama.Kimlik, kanonikRol) + $"; etkilenen_kisi={etkilenenler.Count}; kapatilan_oturum={kapatilan}; sonuc=basarili");
        return new IslemSonucu(true,
            $"{uygulama.Ad}: {RolAdi(kanonikRol)} için erişim kapatıldı. {etkilenenler.Count} kişi etkilendi, {kapatilan} açık oturum kapatıldı.");
    }

    public async Task<IslemSonucu> AcAsync(
        ApplicationUser baskan, string? uygulamaKimligi, string? rol, CancellationToken cancellationToken)
    {
        if (!BolumErisimi.BolumuVar(baskan))
        {
            return Reddet(baskan, uygulamaKimligi, rol, "bolum-yok", "Kullanıcı kaydında bölümün yok. İşlem yapılmadı.");
        }

        var dogrulama = await Dogrula(baskan, uygulamaKimligi, rol, cancellationToken);
        if (dogrulama.Sonuc is { } ret)
        {
            return ret;
        }

        var (uygulama, kanonikRol) = dogrulama.Gecerli!.Value;
        var (fakulte, bolum) = (baskan.Fakulte ?? string.Empty, baskan.Bolum ?? string.Empty);
        if (await MevcutAsync(fakulte, bolum, uygulama.Kimlik, kanonikRol, cancellationToken) is not { } mevcut)
        {
            return new IslemSonucu(true, $"{uygulama.Ad}: {RolAdi(kanonikRol)} için erişim zaten açık; değişiklik yapılmadı.");
        }

        db.BolumErisimKisitlari.Remove(mevcut);
        await db.SaveChangesAsync(cancellationToken);

        // Açmak hiçbir oturumu kapatmaz; kişiler uygulamaya yeniden girebilir.
        denetim.Ekle(DenetimOlayi.BolumErisimAcildi, DenetimSonucu.Basarili, baskan.Id, uygulama.Kimlik,
            Ayrinti(baskan, uygulama.Kimlik, kanonikRol) + "; kapatilan_oturum=0; sonuc=basarili");
        return new IslemSonucu(true, $"{uygulama.Ad}: {RolAdi(kanonikRol)} için erişim yeniden açıldı.");
    }

    // ---- Doğrulama ----

    private sealed record Uygulama(string Kimlik, string Ad, string UygulamaId, IReadOnlyList<string> IzinliRoller,
        IReadOnlySet<string> IzinliRolKumesi, IReadOnlySet<string> IzinliKullaniciAdlari);

    private sealed record DogrulamaSonucu(IslemSonucu? Sonuc, (Uygulama Uygulama, string Rol)? Gecerli);

    /// <summary>Uygulama kapsamda mı, rol o uygulamanın genel listesinde mi, kilitli mi; ret zaten kaydedilmiş olarak döner.</summary>
    private async Task<DogrulamaSonucu> Dogrula(
        ApplicationUser baskan, string? uygulamaKimligi, string? rol, CancellationToken cancellationToken)
    {
        var uygulama = uygulamaKimligi is null ? null : await KapsamdakiUygulamaAsync(uygulamaKimligi, cancellationToken);
        if (uygulama is null)
        {
            return new DogrulamaSonucu(
                Reddet(baskan, uygulamaKimligi, rol, "kapsam-disi", "Bu uygulama için erişim ayarlanamaz. İşlem yapılmadı."), null);
        }

        var kanonik = uygulama.IzinliRoller.FirstOrDefault(r => string.Equals(r, rol?.Trim(), StringComparison.OrdinalIgnoreCase));
        if (kanonik is null)
        {
            return new DogrulamaSonucu(
                Reddet(baskan, uygulama.Kimlik, rol, "rol-listede-yok",
                    "Bu rol uygulamanın genel izinli rolleri arasında değil; ekleyemezsin. İşlem yapılmadı."), null);
        }

        if (BolumErisimi.Kilitli(kanonik))
        {
            return new DogrulamaSonucu(
                Reddet(baskan, uygulama.Kimlik, kanonik, "kilitli-rol", $"{RolAdi(kanonik)} rolünün erişimi kapatılamaz. İşlem yapılmadı."), null);
        }

        return new DogrulamaSonucu(null, (uygulama, kanonik));
    }

    /// <summary>11 otomasyondan biri, kayıtlı, TekSifre değil ve genel izinliRoller listesi dolu; yoksa null.</summary>
    private async Task<Uygulama?> KapsamdakiUygulamaAsync(string kimlik, CancellationToken cancellationToken)
    {
        if (!BolumErisimi.OtomasyonKimlikleri.Contains(kimlik, StringComparer.Ordinal)
            || await applicationManager.FindByClientIdAsync(kimlik, cancellationToken) is not { } kayit)
        {
            return null;
        }

        var ozellikler = await applicationManager.GetPropertiesAsync(kayit, cancellationToken);
        if (!BolumErisimi.KapsamdaMi(kimlik, ozellikler)
            || IstemciErisimi.Liste(ozellikler, Istemciler.IzinliRollerOzelligi) is not { Count: > 0 } kume)
        {
            return null;
        }

        // Liste sırası kayıttaki sıradır (ayar dizisi); kümeden değil diziden okunur.
        var sirali = ozellikler[Istemciler.IzinliRollerOzelligi].EnumerateArray()
            .Where(e => e.ValueKind == System.Text.Json.JsonValueKind.String && !string.IsNullOrWhiteSpace(e.GetString()))
            .Select(e => e.GetString()!.Trim())
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
        return new Uygulama(kimlik,
            await applicationManager.GetLocalizedDisplayNameAsync(kayit, cancellationToken) ?? kimlik,
            (await applicationManager.GetIdAsync(kayit, cancellationToken))!,
            sirali, kume,
            IstemciErisimi.Liste(ozellikler, Istemciler.IzinliKullaniciAdlariOzelligi) ?? new HashSet<string>());
    }

    // ---- Sayım ----

    private sealed record BolumKisisi(string Id, string? KullaniciAdi, IReadOnlyList<string> Roller);

    /// <summary>Kullanıcı kaydındaki fakülte ve bölümü başkanınkiyle birebir aynı olan kişiler ve rolleri.</summary>
    private async Task<IReadOnlyList<BolumKisisi>> BolumKisileriAsync(string fakulte, string bolum, CancellationToken cancellationToken)
    {
        if (bolum.Length == 0)
        {
            return [];
        }

        var adaylar = await db.Users.AsNoTracking().Where(u => u.Bolum == bolum)
            .Select(u => new { u.Id, u.UserName, u.Fakulte, u.Bolum }).ToListAsync(cancellationToken);
        // Veritabanı karşılaştırması harf duyarsız olabilir; bölüm ve fakülte birebir aynı olmalı.
        var kullanicilar = adaylar.Where(u => u.Bolum == bolum && (u.Fakulte ?? string.Empty) == fakulte).ToList();
        var kimlikler = kullanicilar.Select(u => u.Id).ToList();
        var roller = (await (from ur in db.UserRoles.AsNoTracking()
                             where kimlikler.Contains(ur.UserId)
                             join r in db.Roles.AsNoTracking() on ur.RoleId equals r.Id
                             select new { ur.UserId, Rol = r.Name }).ToListAsync(cancellationToken))
            .Where(x => x.Rol is not null)
            .ToLookup(x => x.UserId, x => x.Rol!);
        return [.. kullanicilar.Select(u => new BolumKisisi(u.Id, u.UserName, [.. roller[u.Id]]))];
    }

    /// <summary>Verilen rol kapatılırsa bu uygulamaya girişini tamamen kaybedecek kişiler (şu an girebilen, sonra giremeyen).</summary>
    private static List<BolumKisisi> Kaybedenler(
        IReadOnlyList<BolumKisisi> kisiler, Uygulama uygulama, HashSet<string> simdiKapali, string rol)
    {
        var sonra = new HashSet<string>(simdiKapali, StringComparer.OrdinalIgnoreCase) { rol };
        return [.. kisiler.Where(k =>
            Genel(uygulama, k)
            && !BolumErisimi.Engelli(uygulama.IzinliRolKumesi, uygulama.IzinliKullaniciAdlari, k.KullaniciAdi, k.Roller, simdiKapali)
            && BolumErisimi.Engelli(uygulama.IzinliRolKumesi, uygulama.IzinliKullaniciAdlari, k.KullaniciAdi, k.Roller, sonra))];
    }

    /// <summary>Kişinin genel izni var mı (rollerinden biri genel listede).</summary>
    private static bool Genel(Uygulama uygulama, BolumKisisi kisi) => kisi.Roller.Any(uygulama.IzinliRolKumesi.Contains);

    private async Task<BolumErisimKisiti?> MevcutAsync(
        string fakulte, string bolum, string kimlik, string rol, CancellationToken cancellationToken) =>
        (await db.BolumErisimKisitlari
            .Where(k => k.Fakulte == fakulte && k.Bolum == bolum && k.ClientId == kimlik && k.Rol == rol)
            .ToListAsync(cancellationToken))
        .FirstOrDefault(k => k.Fakulte == fakulte && k.Bolum == bolum && k.ClientId == kimlik && k.Rol == rol);

    // ---- Denetim ----

    private static string RolAdi(string rol) => Roller.Bul(rol)?.Ad ?? rol;

    private IslemSonucu Reddet(ApplicationUser baskan, string? uygulamaKimligi, string? rol, string neden, string mesaj)
    {
        denetim.Ekle(DenetimOlayi.BolumYonetimReddedildi, DenetimSonucu.Basarisiz, baskan.Id,
            ayrinti: Ayrinti(baskan, uygulamaKimligi, rol) + $"; sonuc=reddedildi; neden={neden}");
        return new IslemSonucu(false, mesaj);
    }

    /// <summary>İstekten gelen metin olduğu gibi yazılmaz: uygulama ve rol yalnızca bilinen bir değerse yazılır.</summary>
    private static string Ayrinti(ApplicationUser baskan, string? uygulamaKimligi, string? rol) =>
        $"bolum={baskan.Bolum}; fakulte={baskan.Fakulte}; "
        + $"client_id={(uygulamaKimligi is not null && BolumErisimi.OtomasyonKimlikleri.Contains(uygulamaKimligi, StringComparer.Ordinal) ? uygulamaKimligi : "bilinmiyor")}; "
        + $"rol={(rol is not null && Roller.Bul(rol.Trim()) is { } tanim ? tanim.Kimlik : "bilinmiyor")}";
}
