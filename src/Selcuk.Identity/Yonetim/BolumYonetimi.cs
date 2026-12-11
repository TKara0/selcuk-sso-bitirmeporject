using System.Globalization;
using System.Security.Claims;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Selcuk.Identity.Data;
using Selcuk.Identity.Denetim;
using Selcuk.Identity.Eposta;
using Selcuk.Identity.Hesap;
using Selcuk.Identity.Kurumsal;
using Selcuk.Identity.Oidc;

namespace Selcuk.Identity.Yonetim;

public enum GorevKaynagi
{
    YerelKayit,
    BaskanAtamasi,
    FakulteSistemi,
    Yapilandirma,
}

public sealed record Gorev(string Rol, GorevKaynagi Kaynak)
{
    public string Ad => Roller.Bul(Rol)?.Ad ?? Rol;

    public string KaynakAdi => Kaynak switch
    {
        GorevKaynagi.YerelKayit => "Yerel kayıt",
        GorevKaynagi.BaskanAtamasi => "Başkan ataması",
        GorevKaynagi.FakulteSistemi => "Fakülte sistemi",
        _ => "Yapılandırma",
    };

    /// <summary>Fakülte sistemi ve yapılandırma kaynaklı görevler salt okunurdur.</summary>
    public bool Kaldirilabilir => Kaynak is GorevKaynagi.YerelKayit or GorevKaynagi.BaskanAtamasi
        && Roller.BolumBaskaniAtayabilir.Contains(Rol, StringComparer.Ordinal);
}

/// <summary>
/// Başkanın bölümündeki bir akademisyen veya personel. Yerel hesapta Kullanici, kurumsal kişide Eposta (küçük harf) dolu.
/// </summary>
public sealed record BolumKisisi(
    string AdSoyad, string Unvan, string Tur, IReadOnlyList<Gorev> Gorevler, bool Kendisi,
    ApplicationUser? Kullanici = null, string? Eposta = null)
{
    public string Anahtar => Eposta is null ? "y:" + Kullanici!.Id : "e:" + Eposta;

    public IEnumerable<string> TumRoller => Gorevler.Select(g => g.Rol).Prepend(Tur);
}

/// <summary>FakulteSistemi: kurumsal giriş açık, liste fakülte API'sinin danışman listesini de içerir (ekranda not).</summary>
public sealed record BolumListesi(IReadOnlyList<BolumKisisi> Kisiler, bool ApiUlasilamadi, bool FakulteSistemi = false);

public sealed record IslemSonucu(bool Basarili, string Mesaj);

public sealed record GorevDegisikligi(string Zaman, bool Ekleme, string Gorev, string Hedef, string Yapan);

/// <summary>
/// Bölüm başkanının görev ve komisyon işlemleri. Bölüm her zaman başkanın kendi kullanıcı kaydından gelir; istekteki
/// kişi anahtarı sunucuda kurulan bölüm listesinde aranır. Yetki (politika) sayfada denetlenir; burada hedef, rol ve
/// kural denetimleri yapılır ve her işlem ile her ret denetim kaydına yazılır.
/// </summary>
public sealed class BolumYonetimi(
    UserManager<ApplicationUser> userManager,
    ApplicationDbContext db,
    KurumsalHesapAyarlari ayarlar,
    KurumsalApiIstemcisi api,
    KurumsalAyarKaynagi ayarKaynagi,
    KurumsalRolleri kurumsalRolleri,
    RolDegisikligiIslemi rolDegisikligi,
    IMemoryCache onbellek,
    DenetimKaydedici denetim,
    TimeProvider zaman,
    ILogger<BolumYonetimi> logger)
{
    public const int DegisiklikSayisi = 20;

    /// <summary>API yanıtları (bölümün danışman listesi) bu ekran için bu kadar önbellekte kalır (/ayarlar ayrıca 5 dk).</summary>
    private static readonly TimeSpan OnbellekSuresi = TimeSpan.FromMinutes(5);

    private static readonly StringComparer Tr = StringComparer.Create(CultureInfo.GetCultureInfo("tr-TR"), ignoreCase: true);

    private const string BulunamadiMesaji = "Bu kişi bölümünde bulunamadı. İşlem yapılmadı.";

    // ---- Liste ----

    public async Task<BolumListesi> ListeAsync(ApplicationUser baskan, CancellationToken cancellationToken)
    {
        var kisiler = await YerelKisilerAsync(baskan, cancellationToken);
        var ulasilamadi = false;
        if (ayarlar.Etkin)
        {
            try
            {
                kisiler.AddRange(await KurumsalKisilerAsync(baskan, cancellationToken));
            }
            catch (KurumsalServisException ex)
            {
                logger.LogWarning("Bölüm yönetimi: fakülte sistemine ulaşılamadı: {Neden}", ex.Neden);
                ulasilamadi = true;
            }
        }

        return new BolumListesi([.. kisiler.OrderBy(k => k.AdSoyad, Tr).ThenBy(k => k.Anahtar, StringComparer.Ordinal)], ulasilamadi,
            ayarlar.Etkin);
    }

    private async Task<List<BolumKisisi>> YerelKisilerAsync(ApplicationUser baskan, CancellationToken cancellationToken)
    {
        var (fakulte, bolum) = (baskan.Fakulte, baskan.Bolum);
        var kurumsal = db.UserLogins.Where(l => l.LoginProvider == KurumsalGiris.Saglayici).Select(l => l.UserId);
        var kullanicilar = await userManager.Users
            .Where(u => u.Bolum == bolum && u.Fakulte == fakulte && !kurumsal.Contains(u.Id))
            .ToListAsync(cancellationToken);

        var kisiler = new List<BolumKisisi>();
        // Veritabanı karşılaştırması büyük/küçük harfe duyarsız olabilir; bölüm ve fakülte birebir aynı olmalı.
        foreach (var user in kullanicilar.Where(u => u.Bolum == bolum && u.Fakulte == fakulte))
        {
            var roller = await userManager.GetRolesAsync(user);
            if (Roller.KullaniciTuruBul(roller) is not { Kimlik: Roller.Akademisyen or Roller.Personel } tur)
            {
                continue;
            }

            var gorevler = Roller.Katalog
                .Where(r => r.Katman != RolKatmani.KullaniciTuru && roller.Contains(r.Kimlik))
                .Select(r => new Gorev(r.Kimlik, GorevKaynagi.YerelKayit)).ToList();
            kisiler.Add(new BolumKisisi(
                string.IsNullOrWhiteSpace(user.AdSoyad) ? user.UserName! : user.AdSoyad,
                tur.Ad, tur.Kimlik, gorevler, user.Id == baskan.Id, Kullanici: user));
        }

        return kisiler;
    }

    /// <summary>
    /// Başkanın bölümünün kurumsal kişileri: /ayarlar'dan bölümün birim kodu, oradan GET birim/{kod}/danismanlar. Fakülte
    /// API 2.1.0'da bu liste yalnızca danışmanlık öğrencisi olan öğretim elemanlarını içerir (ekranda not); e-postası henüz
    /// eşleştirilmemiş satır kimliksiz olduğu için gösterilmez.
    /// </summary>
    private async Task<List<BolumKisisi>> KurumsalKisilerAsync(ApplicationUser baskan, CancellationToken cancellationToken)
    {
        var fakulte = baskan.Fakulte;
        var bolum = baskan.Bolum!;
        var bolumAyarlari = (await ayarKaynagi.BolumlerAsync(cancellationToken))
            .Where(b => b.Fakulte!.Trim() == fakulte && KurumsalAyarKaynagi.BolumAdi(b) == bolum).ToList();

        var danismanlar = new List<KurumsalDanisman>();
        foreach (var kod in bolumAyarlari.Select(b => b.BirimKod!.Trim()).Distinct())
        {
            // Birim tanımsızsa (404) liste boştur; boş sonuç da önbelleğe girer.
            var birim = await OnbellektenAsync("danismanlar:" + kod,
                async () => (await api.BirimDanismanlariAsync(kod, cancellationToken))?.Danismanlar ?? []);
            danismanlar.AddRange(birim);
        }

        var baskanEpostasi = (await userManager.GetLoginsAsync(baskan))
            .FirstOrDefault(l => l.LoginProvider == KurumsalGiris.Saglayici)?.ProviderKey;
        var kisiler = new List<BolumKisisi>();
        foreach (var d in danismanlar.Where(d => !string.IsNullOrWhiteSpace(d.Eposta))
                     .DistinctBy(d => d.Eposta!.Trim().ToLowerInvariant()))
        {
            var eposta = d.Eposta!.Trim().ToLowerInvariant();
            var (unvan, adSoyad) = FakulteKurallari.UnvanAyir(d.UnvanAdSoyad!);
            var hesaplanan = KurumsalKurallar.PersonelRolleri(unvan, d.OgrenciSayisi > 0);
            if (bolumAyarlari.Any(b => KurumsalAyarKaynagi.BaskaniMi(b, eposta)))
            {
                hesaplanan.Add(Roller.BolumBaskani);
            }

            var yapilandirmali = kurumsalRolleri.YapilandirmaylaBirlestir(hesaplanan, eposta, fakulte!, bolum);
            var tumu = await kurumsalRolleri.AtamalarlaBirlestirAsync(yapilandirmali, eposta, fakulte!, bolum, cancellationToken);

            var gorevler = Roller.Katalog
                .Where(r => r.Katman != RolKatmani.KullaniciTuru && tumu.Contains(r.Kimlik))
                .Select(r => new Gorev(r.Kimlik,
                    hesaplanan.Contains(r.Kimlik) ? GorevKaynagi.FakulteSistemi
                    : yapilandirmali.Contains(r.Kimlik) ? GorevKaynagi.Yapilandirma
                    : GorevKaynagi.BaskanAtamasi))
                .ToList();
            kisiler.Add(new BolumKisisi(adSoyad, unvan ?? Roller.Bul(Roller.Personel)!.Ad, Roller.KullaniciTuruBul(tumu)!.Kimlik,
                gorevler, eposta == baskanEpostasi, Eposta: eposta));
        }

        return kisiler;
    }

    private async Task<T> OnbellektenAsync<T>(string anahtar, Func<Task<T>> getir)
        where T : class
    {
        var tamAnahtar = $"bolum-yonetimi:{ayarlar.ApiAdresi}:{anahtar}";
        if (onbellek.TryGetValue(tamAnahtar, out T? deger) && deger is not null)
        {
            return deger;
        }

        // Yalnızca başarılı yanıt saklanır; hata fırlarsa bir sonraki istek yeniden dener.
        deger = await getir();
        onbellek.Set(tamAnahtar, deger, OnbellekSuresi);
        return deger;
    }

    // ---- İşlemler ----

    public async Task<IslemSonucu> EkleAsync(
        ApplicationUser baskan, string? anahtar, string? rol, CancellationToken cancellationToken)
    {
        var (kisi, ret) = await HedefAsync(baskan, anahtar, rol, cancellationToken);
        if (ret is not null)
        {
            return ret;
        }

        if (kisi!.Gorevler.Any(g => g.Rol == rol))
        {
            return Reddet(baskan, anahtar, rol, "zaten-var", "Bu görev kişide zaten var.");
        }

        var hatalar = RolDogrulayici.Hatalar([.. kisi.TumRoller, rol!], baskan.Fakulte, baskan.Bolum);
        if (hatalar.Count > 0)
        {
            return Reddet(baskan, anahtar, rol, "kural-ihlali", "Görev verilmedi. " + Anlasilir(hatalar));
        }

        if (kisi.Eposta is null)
        {
            var sonuc = await rolDegisikligi.UygulaAsync(kisi.Kullanici!, [rol!], [], cancellationToken);
            if (!sonuc.Degisti || sonuc.Hatalar.Count > 0)
            {
                return Reddet(baskan, anahtar, rol, "uygulanamadi", "Görev verilemedi.");
            }
        }
        else
        {
            var atama = new BolumGorevAtamasi
            {
                Fakulte = baskan.Fakulte!,
                Bolum = baskan.Bolum!,
                Eposta = kisi.Eposta,
                Rol = rol!,
                AtayanKullaniciId = baskan.Id,
                AtamaZamaniUtc = zaman.GetUtcNow().UtcDateTime,
            };
            db.BolumGorevAtamalari.Add(atama);
            try
            {
                await db.SaveChangesAsync(cancellationToken);
            }
            catch (DbUpdateException)
            {
                // Benzersiz dizin: aynı atama eşzamanlı olarak yazılmış.
                db.Entry(atama).State = EntityState.Detached;
                return Reddet(baskan, anahtar, rol, "zaten-var", "Bu görev kişide zaten var.");
            }

            // Kişinin kaydı varsa rol hemen uygulanır ve oturumları kapanır; yoksa ilk girişte birleştirilir.
            foreach (var user in await KayitlarAsync(baskan, kisi.Eposta))
            {
                if (await userManager.IsInRoleAsync(user, rol!))
                {
                    continue;
                }

                var sonuc = await rolDegisikligi.UygulaAsync(user, [rol!], [], cancellationToken);
                if (sonuc.Hatalar.Count > 0)
                {
                    db.BolumGorevAtamalari.Remove(atama);
                    await db.SaveChangesAsync(cancellationToken);
                    return Reddet(baskan, anahtar, rol, "kural-ihlali", "Görev verilmedi. " + Anlasilir(sonuc.Hatalar));
                }
            }
        }

        Kaydet(DenetimOlayi.BolumGorevAtandi, baskan, anahtar, rol);
        return new IslemSonucu(true, $"{kisi.AdSoyad}: {Roller.Bul(rol!)!.Ad} görevi verildi.");
    }

    public async Task<IslemSonucu> KaldirAsync(
        ApplicationUser baskan, string? anahtar, string? rol, CancellationToken cancellationToken)
    {
        var (kisi, ret) = await HedefAsync(baskan, anahtar, rol, cancellationToken);
        if (ret is not null)
        {
            return ret;
        }

        if (kisi!.Gorevler.FirstOrDefault(g => g.Rol == rol) is not { } gorev)
        {
            return Reddet(baskan, anahtar, rol, "gorev-yok", "Kişide bu görev yok.");
        }

        if (!gorev.Kaldirilabilir)
        {
            return Reddet(baskan, anahtar, rol, "salt-okunur",
                $"Bu görev \"{gorev.KaynakAdi}\" kaynaklı; buradan kaldırılamaz.");
        }

        var hatalar = RolDogrulayici.Hatalar(kisi.TumRoller.Where(r => r != rol), baskan.Fakulte, baskan.Bolum);
        if (hatalar.Count > 0)
        {
            return Reddet(baskan, anahtar, rol, "kural-ihlali", "Görev kaldırılmadı. " + Anlasilir(hatalar));
        }

        if (kisi.Eposta is null)
        {
            var sonuc = await rolDegisikligi.UygulaAsync(kisi.Kullanici!, [], [rol!], cancellationToken);
            if (!sonuc.Degisti || sonuc.Hatalar.Count > 0)
            {
                return Reddet(baskan, anahtar, rol, "uygulanamadi", "Görev kaldırılamadı.");
            }
        }
        else
        {
            var atamalar = await db.BolumGorevAtamalari
                .Where(a => a.Fakulte == baskan.Fakulte && a.Bolum == baskan.Bolum && a.Eposta == kisi.Eposta && a.Rol == rol)
                .ToListAsync(cancellationToken);
            db.BolumGorevAtamalari.RemoveRange(atamalar);
            await db.SaveChangesAsync(cancellationToken);

            foreach (var user in await KayitlarAsync(baskan, kisi.Eposta))
            {
                var sonuc = await rolDegisikligi.UygulaAsync(user, [], [rol!], cancellationToken);
                if (sonuc.Hatalar.Count > 0)
                {
                    db.BolumGorevAtamalari.AddRange(atamalar.Select(a => new BolumGorevAtamasi
                    {
                        Fakulte = a.Fakulte, Bolum = a.Bolum, Sicil = a.Sicil, Eposta = a.Eposta, Rol = a.Rol,
                        AtayanKullaniciId = a.AtayanKullaniciId, AtamaZamaniUtc = a.AtamaZamaniUtc,
                    }));
                    await db.SaveChangesAsync(cancellationToken);
                    return Reddet(baskan, anahtar, rol, "kural-ihlali", "Görev kaldırılmadı. " + Anlasilir(sonuc.Hatalar));
                }
            }
        }

        Kaydet(DenetimOlayi.BolumGorevKaldirildi, baskan, anahtar, rol);
        return new IslemSonucu(true, $"{kisi.AdSoyad}: {gorev.Ad} görevi kaldırıldı.");
    }

    /// <summary>
    /// Kişiyi başkanın bölüm listesinde arar. Bulunamazsa (başka bölüm, öğrenci, uydurma kimlik veya e-posta) ret
    /// kaydedilir. Ekran da seçilen kişiyi bununla açar (rol verilmeden).
    /// </summary>
    public async Task<(BolumKisisi? Kisi, IslemSonucu? Ret)> KisiAsync(
        ApplicationUser baskan, string? anahtar, string? rol, CancellationToken cancellationToken)
    {
        var liste = await ListeAsync(baskan, cancellationToken);
        if (liste.Kisiler.FirstOrDefault(k => k.Anahtar == anahtar) is { } kisi)
        {
            return (kisi, null);
        }

        return liste.ApiUlasilamadi && anahtar?.StartsWith("e:", StringComparison.Ordinal) == true
            ? (null, Reddet(baskan, anahtar, rol, "fakulte-sistemine-ulasilamiyor",
                "Fakülte sistemine şu an ulaşılamıyor. İşlem yapılmadı."))
            : (null, Reddet(baskan, anahtar, rol, "hedef-bolumde-degil", BulunamadiMesaji));
    }

    private async Task<(BolumKisisi? Kisi, IslemSonucu? Ret)> HedefAsync(
        ApplicationUser baskan, string? anahtar, string? rol, CancellationToken cancellationToken)
    {
        if (rol is null || !Roller.BolumBaskaniAtayabilir.Contains(rol, StringComparer.Ordinal))
        {
            return (null, Reddet(baskan, anahtar, rol, "atanamaz-rol", "Bu görev bu ekrandan verilemez veya kaldırılamaz."));
        }

        var (kisi, ret) = await KisiAsync(baskan, anahtar, rol, cancellationToken);
        return kisi is { Kendisi: true }
            ? (null, Reddet(baskan, anahtar, rol, "kendi-rolu", "Kendi görevlerini değiştiremezsin."))
            : (kisi, ret);
    }

    /// <summary>E-postanın başkanın bölümünde görünen kurumsal kullanıcı kaydı (henüz giriş yapmadıysa boş).</summary>
    private async Task<List<ApplicationUser>> KayitlarAsync(ApplicationUser baskan, string eposta)
    {
        var user = await userManager.FindByLoginAsync(KurumsalGiris.Saglayici, eposta);
        return user is not null && user.Fakulte == baskan.Fakulte && user.Bolum == baskan.Bolum ? [user] : [];
    }

    /// <summary>Doğrulayıcının mesajındaki rol kimlikleri yerine görünen adlar.</summary>
    private static string Anlasilir(IEnumerable<string> hatalar) =>
        Roller.Katalog.Aggregate(string.Join(" ", hatalar), (metin, r) => metin.Replace($"'{r.Kimlik}'", $"\"{r.Ad}\""));

    // ---- Denetim ----

    public void ErisimReddiniKaydet(ApplicationUser? user, string neden) =>
        denetim.Ekle(DenetimOlayi.BolumYonetimReddedildi, DenetimSonucu.Basarisiz, user?.Id,
            ayrinti: Ayrinti(user, "yok", "yok", "reddedildi") + $"; neden={neden}");

    private IslemSonucu Reddet(ApplicationUser baskan, string? anahtar, string? rol, string neden, string mesaj)
    {
        denetim.Ekle(DenetimOlayi.BolumYonetimReddedildi, DenetimSonucu.Basarisiz, baskan.Id,
            ayrinti: Ayrinti(baskan, RolMetni(rol), HedefMetni(anahtar), "reddedildi") + $"; neden={neden}");
        return new IslemSonucu(false, mesaj);
    }

    private void Kaydet(DenetimOlayi olay, ApplicationUser baskan, string? anahtar, string? rol) =>
        denetim.Ekle(olay, DenetimSonucu.Basarili, baskan.Id,
            ayrinti: Ayrinti(baskan, RolMetni(rol), HedefMetni(anahtar), "basarili"));

    private static string BolumOneki(string? bolum, string? fakulte) => $"bolum={bolum}; fakulte={fakulte}; ";

    private static string Ayrinti(ApplicationUser? user, string rol, string hedef, string sonuc) =>
        BolumOneki(user?.Bolum, user?.Fakulte) + $"rol={rol}; hedef={hedef}; sonuc={sonuc}";

    /// <summary>İstekten gelen metin olduğu gibi yazılmaz: yalnızca katalogdaki rol kimliği.</summary>
    private static string RolMetni(string? rol) => rol is not null && Roller.Bul(rol) is not null ? rol : "bilinmiyor";

    /// <summary>Hedef yalnızca kullanıcı kimliği (GUID) veya kurumsal e-posta biçimindeyse yazılır.</summary>
    private static string HedefMetni(string? anahtar) => anahtar switch
    {
        ['y', ':', .. var id] when Guid.TryParse(id, out _) => "kullanici:" + id,
        ['e', ':', .. var eposta] when EpostaBicimi(eposta) => "eposta:" + eposta,
        null or "" => "yok",
        _ => "gecersiz",
    };

    /// <summary>Denetim kaydına girecek e-posta: küçük harf, tek '@', yalnızca harf, rakam ve . _ - (ayırıcı ';' '=' yok).</summary>
    private static bool EpostaBicimi(string eposta) =>
        eposta.Length is >= 3 and <= 254 && eposta.Count(c => c == '@') == 1 && eposta[0] != '@' && eposta[^1] != '@'
        && eposta.All(c => char.IsAsciiLetterLower(c) || char.IsAsciiDigit(c) || c is '.' or '_' or '-' or '@');

    // ---- Son değişiklikler ----

    /// <summary>Başkanın bölümündeki son atama ve kaldırmalar, denetim kayıtlarından.</summary>
    public async Task<IReadOnlyList<GorevDegisikligi>> SonDegisikliklerAsync(
        ApplicationUser baskan, IReadOnlyList<BolumKisisi> kisiler, CancellationToken cancellationToken)
    {
        var onek = BolumOneki(baskan.Bolum, baskan.Fakulte);
        var kayitlar = await db.DenetimKayitlari.AsNoTracking()
            .Where(k => (k.OlayTuru == DenetimOlayi.BolumGorevAtandi || k.OlayTuru == DenetimOlayi.BolumGorevKaldirildi)
                && k.Ayrinti!.StartsWith(onek))
            .OrderByDescending(k => k.Id)
            .Take(DegisiklikSayisi)
            .ToListAsync(cancellationToken);

        var sonuc = new List<GorevDegisikligi>();
        foreach (var kayit in kayitlar)
        {
            var alanlar = kayit.Ayrinti![onek.Length..].Split("; ")
                .Select(a => a.Split('=', 2)).Where(a => a.Length == 2).ToDictionary(a => a[0], a => a[1]);
            var rol = alanlar.GetValueOrDefault("rol") ?? "bilinmiyor";
            sonuc.Add(new GorevDegisikligi(
                EpostaSablonlari.DilimsizBicimle(new DateTimeOffset(DateTime.SpecifyKind(kayit.ZamanUtc, DateTimeKind.Utc))),
                kayit.OlayTuru == DenetimOlayi.BolumGorevAtandi,
                Roller.Bul(rol)?.Ad ?? rol,
                await HedefAdiAsync(alanlar.GetValueOrDefault("hedef"), kisiler),
                await KullaniciAdiAsync(kayit.KullaniciId)));
        }

        return sonuc;
    }

    private async Task<string> HedefAdiAsync(string? hedef, IReadOnlyList<BolumKisisi> kisiler)
    {
        if (hedef?.Split(':', 2) is not [var tur, var deger])
        {
            return "Bilinmeyen kişi";
        }

        if (tur == "kullanici")
        {
            return await KullaniciAdiAsync(deger);
        }

        if (tur == "eposta")
        {
            return kisiler.FirstOrDefault(k => k.Eposta == deger)?.AdSoyad
                ?? (await userManager.FindByLoginAsync(KurumsalGiris.Saglayici, deger))?.AdSoyad
                ?? deger;
        }

        // Fakülte API 2.1.0 öncesi denetim kayıtları sicille yazılmıştı.
        return (await userManager.GetUsersForClaimAsync(new Claim(OidcKimlik.SicilClaim, deger))).FirstOrDefault()?.AdSoyad
            ?? "Sicil " + deger;
    }

    private async Task<string> KullaniciAdiAsync(string? id)
    {
        var user = id is null ? null : await userManager.FindByIdAsync(id);
        return user is null ? "Silinmiş hesap" : string.IsNullOrWhiteSpace(user.AdSoyad) ? user.UserName! : user.AdSoyad;
    }
}
