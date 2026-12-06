using System.Globalization;
using Microsoft.EntityFrameworkCore;
using Selcuk.Identity.Data;
using Selcuk.Identity.Denetim;
using Selcuk.Sartlar;

namespace Selcuk.Identity.Yonetim;

/// <summary>
/// Otomasyonların varsayılan şart değerleri (otomasyonların appsettings.json'ındaki değerlerin kimlik sunucusundaki
/// aynası, "SartVarsayilanlari:{uygulama}:{anahtar}"). Kimlik sunucusu otomasyonların ayarlarına erişemediği için
/// ekranda varsayılanı bundan gösterir; testler iki tarafın aynı olduğunu denetler. Eksik veya katalog sınırı dışındaki
/// varsayılan açılışı durdurur.
/// </summary>
public sealed class SartVarsayilanlari
{
    public const string Bolum = "SartVarsayilanlari";

    private readonly Dictionary<(string Uygulama, string Anahtar), string> degerler = [];

    public SartVarsayilanlari(IConfiguration configuration)
    {
        foreach (var uygulama in SartKatalogu.Tumu)
        {
            foreach (var sart in uygulama.Sartlar)
            {
                var ham = configuration[$"{Bolum}:{uygulama.UygulamaKimligi}:{sart.Anahtar}"];
                if (string.IsNullOrWhiteSpace(ham))
                {
                    throw new InvalidOperationException(
                        $"'{Bolum}:{uygulama.UygulamaKimligi}:{sart.Anahtar}' varsayılan şart değeri tanımlı değil.");
                }

                string? saklanan = ham;
                if (sart.Degistirilebilir && !SartKatalogu.SaklananGecerli(sart, ham, out saklanan))
                {
                    throw new InvalidOperationException(
                        $"'{Bolum}:{uygulama.UygulamaKimligi}:{sart.Anahtar}' varsayılanı katalog sınırları içinde değil.");
                }

                degerler[(uygulama.UygulamaKimligi, sart.Anahtar)] = saklanan!;
            }
        }
    }

    public string Al(string uygulama, string anahtar) => degerler[(uygulama, anahtar)];
}

public sealed record SartSatiri(SartTanimi Tanim, string Varsayilan, string Gecerli, bool BolumDegeri)
{
    public string VarsayilanGoster => SartKatalogu.Goster(Tanim, Varsayilan);

    public string GecerliGoster => SartKatalogu.Goster(Tanim, Gecerli);

    public string Kaynak => BolumDegeri ? "Bölüm" : "Varsayılan";

    /// <summary>Form alanının başlangıç değeri (yüzde puanı, virgüllü).</summary>
    public string Duzenlenen => SartKatalogu.Duzenle(Tanim, Gecerli);

    public string SinirMetni => $"{SartKatalogu.Goster(Tanim, Saklanir(Tanim.Alt))} – {SartKatalogu.Goster(Tanim, Saklanir(Tanim.Ust))}, adım {AdimMetni}";

    /// <summary>Tarayıcı yardımı için (type=number): nokta ondalıklı, Oran'da yüzde puanı.</summary>
    public string InputDegeri => Cozum(SartKatalogu.Cozumle(Tanim, Gecerli) is { } d ? (Tanim.Tur == SartTuru.Oran ? d * 100 : d) : 0);

    public string MinInput => Cozum(Tanim.Alt);

    public string MaxInput => Cozum(Tanim.Ust);

    public string AdimInput => Cozum(Tanim.Adim);

    private string Cozum(decimal deger) =>
        deger.ToString(Tanim.Tur == SartTuru.Ondalik ? "0.00" : "0.##", CultureInfo.InvariantCulture);

    private string AdimMetni => (Tanim.Tur == SartTuru.Ondalik ? Tanim.Adim.ToString("0.00", CultureInfo.GetCultureInfo("tr-TR"))
        : Tanim.Adim.ToString("0.##", CultureInfo.GetCultureInfo("tr-TR"))) + (Tanim.Tur == SartTuru.Oran ? " puan" : "");

    private string Saklanir(decimal deger) => (Tanim.Tur == SartTuru.Oran ? deger / 100 : deger).ToString(CultureInfo.InvariantCulture);
}

public sealed record SartKarti(UygulamaSartlari Uygulama, IReadOnlyList<SartSatiri> Satirlar);

/// <summary>
/// Bölüm başkanının kendi bölümü için otomasyon şart değerlerini değiştirmesi. Bölüm ve fakülte her zaman başkanın
/// kendi kullanıcı kaydından gelir; istekte yalnızca uygulama, anahtar ve değer vardır ve üçü de katalogla doğrulanır
/// (tür, alt/üst sınır, adım). Yetki (politika) sayfada denetlenir. Her değişiklik ve her ret denetim kaydına yazılır.
/// </summary>
public sealed class BolumSartYonetimi(
    ApplicationDbContext db, SartVarsayilanlari varsayilanlar, DenetimKaydedici denetim, TimeProvider zaman)
{
    public async Task<IReadOnlyList<SartKarti>> KartlarAsync(ApplicationUser baskan, CancellationToken cancellationToken)
    {
        var (fakulte, bolum) = (baskan.Fakulte ?? string.Empty, baskan.Bolum ?? string.Empty);
        var yazilanlar = (await db.BolumSartDegerleri.AsNoTracking()
            .Where(d => d.Fakulte == fakulte && d.Bolum == bolum).ToListAsync(cancellationToken))
            // Veritabanı karşılaştırması harf duyarsız olabilir; bölüm ve fakülte birebir aynı olmalı.
            .Where(d => d.Fakulte == fakulte && d.Bolum == bolum)
            .ToDictionary(d => (d.Uygulama, d.Anahtar), d => d.Deger);

        return [.. SartKatalogu.Tumu.Select(u => new SartKarti(u,
            [.. u.Sartlar.Select(s =>
            {
                var varsayilan = varsayilanlar.Al(u.UygulamaKimligi, s.Anahtar);
                var bolumDegeri = s.Degistirilebilir && yazilanlar.TryGetValue((u.UygulamaKimligi, s.Anahtar), out var yazilan);
                return new SartSatiri(s, varsayilan, bolumDegeri ? yazilanlar[(u.UygulamaKimligi, s.Anahtar)] : varsayilan, bolumDegeri);
            })]))];
    }

    public async Task<IslemSonucu> KaydetAsync(
        ApplicationUser baskan, string? uygulama, string? anahtar, string? girdi, CancellationToken cancellationToken)
    {
        if (SartKatalogu.Bul(uygulama) is null)
        {
            return Reddet(baskan, uygulama, anahtar, "bilinmeyen-uygulama", "Bu otomasyon bulunamadı. İşlem yapılmadı.");
        }

        if (SartKatalogu.BulSart(uygulama, anahtar) is not { } sart)
        {
            return Reddet(baskan, uygulama, anahtar, "bilinmeyen-sart", "Bu şart bulunamadı. İşlem yapılmadı.");
        }

        if (!sart.Degistirilebilir)
        {
            return Reddet(baskan, uygulama, anahtar, "sabit-sart", $"{sart.Etiket}: bölüme göre değiştirilemez.");
        }

        var sonuc = SartKatalogu.Dogrula(sart, girdi);
        if (!sonuc.Gecerli)
        {
            return Reddet(baskan, uygulama, anahtar, "gecersiz-deger", sonuc.Hata!);
        }

        var (fakulte, bolum) = (baskan.Fakulte ?? string.Empty, baskan.Bolum ?? string.Empty);
        var mevcut = await MevcutAsync(fakulte, bolum, uygulama!, anahtar!, cancellationToken);
        var eski = mevcut?.Deger ?? varsayilanlar.Al(uygulama!, anahtar!);
        if (eski == sonuc.Deger)
        {
            return new IslemSonucu(true, $"{sart.Etiket}: değer zaten {SartKatalogu.Goster(sart, eski)}; değişiklik yapılmadı.");
        }

        if (mevcut is null)
        {
            mevcut = new BolumSartDegeri { Fakulte = fakulte, Bolum = bolum, Uygulama = uygulama!, Anahtar = anahtar! };
            db.BolumSartDegerleri.Add(mevcut);
        }

        mevcut.Deger = sonuc.Deger!;
        mevcut.DegistirenKullaniciId = baskan.Id;
        mevcut.DegisiklikZamaniUtc = zaman.GetUtcNow().UtcDateTime;
        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException)
        {
            // Benzersiz dizin: aynı değer eşzamanlı olarak yazılmış.
            db.Entry(mevcut).State = EntityState.Detached;
            return Reddet(baskan, uygulama, anahtar, "cakisma", "Değer aynı anda başka bir işlemle değişti. Tekrar dene.");
        }

        denetim.Ekle(DenetimOlayi.BolumSartDegistirildi, DenetimSonucu.Basarili, baskan.Id,
            ayrinti: Ayrinti(baskan, uygulama, anahtar) + $"; eski={eski}; yeni={sonuc.Deger}; sonuc=basarili");
        return new IslemSonucu(true, $"{sart.Etiket}: {SartKatalogu.Goster(sart, sonuc.Deger)} olarak kaydedildi.");
    }

    public async Task<IslemSonucu> VarsayilanaDonAsync(
        ApplicationUser baskan, string? uygulama, string? anahtar, CancellationToken cancellationToken)
    {
        if (SartKatalogu.Bul(uygulama) is null)
        {
            return Reddet(baskan, uygulama, anahtar, "bilinmeyen-uygulama", "Bu otomasyon bulunamadı. İşlem yapılmadı.");
        }

        if (SartKatalogu.BulSart(uygulama, anahtar) is not { } sart)
        {
            return Reddet(baskan, uygulama, anahtar, "bilinmeyen-sart", "Bu şart bulunamadı. İşlem yapılmadı.");
        }

        if (!sart.Degistirilebilir)
        {
            return Reddet(baskan, uygulama, anahtar, "sabit-sart", $"{sart.Etiket}: bölüme göre değiştirilemez.");
        }

        var (fakulte, bolum) = (baskan.Fakulte ?? string.Empty, baskan.Bolum ?? string.Empty);
        if (await MevcutAsync(fakulte, bolum, uygulama!, anahtar!, cancellationToken) is not { } mevcut)
        {
            return new IslemSonucu(true, $"{sart.Etiket}: zaten varsayılan değerde; değişiklik yapılmadı.");
        }

        var eski = mevcut.Deger;
        db.BolumSartDegerleri.Remove(mevcut);
        await db.SaveChangesAsync(cancellationToken);

        var varsayilan = varsayilanlar.Al(uygulama!, anahtar!);
        denetim.Ekle(DenetimOlayi.BolumSartVarsayilanaDondu, DenetimSonucu.Basarili, baskan.Id,
            ayrinti: Ayrinti(baskan, uygulama, anahtar) + $"; eski={eski}; yeni={varsayilan}; sonuc=basarili");
        return new IslemSonucu(true, $"{sart.Etiket}: varsayılan değere ({SartKatalogu.Goster(sart, varsayilan)}) dönüldü.");
    }

    private async Task<BolumSartDegeri?> MevcutAsync(
        string fakulte, string bolum, string uygulama, string anahtar, CancellationToken cancellationToken) =>
        (await db.BolumSartDegerleri
            .Where(d => d.Fakulte == fakulte && d.Bolum == bolum && d.Uygulama == uygulama && d.Anahtar == anahtar)
            .ToListAsync(cancellationToken))
        .FirstOrDefault(d => d.Fakulte == fakulte && d.Bolum == bolum);

    private IslemSonucu Reddet(ApplicationUser baskan, string? uygulama, string? anahtar, string neden, string mesaj)
    {
        denetim.Ekle(DenetimOlayi.BolumYonetimReddedildi, DenetimSonucu.Basarisiz, baskan.Id,
            ayrinti: Ayrinti(baskan, uygulama, anahtar) + $"; sonuc=reddedildi; neden={neden}");
        return new IslemSonucu(false, mesaj);
    }

    /// <summary>İstekten gelen metin olduğu gibi yazılmaz: uygulama ve anahtar yalnızca katalogdaysa yazılır.</summary>
    private static string Ayrinti(ApplicationUser baskan, string? uygulama, string? anahtar) =>
        $"bolum={baskan.Bolum}; fakulte={baskan.Fakulte}; uygulama={(SartKatalogu.Bul(uygulama) is null ? "bilinmiyor" : uygulama)}; "
        + $"anahtar={(SartKatalogu.BulSart(uygulama, anahtar) is null ? "bilinmiyor" : anahtar)}";
}
