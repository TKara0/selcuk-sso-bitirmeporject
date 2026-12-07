using Microsoft.EntityFrameworkCore;

namespace Selcuk.Identity.Data;

/// <summary>Bekleyen (uygulanmamış) migration'ları bulur ve uygular; dotnet-ef aracı gerekmez.</summary>
public interface IMigrasyonKaynagi
{
    /// <summary>Veritabanında uygulanmamış migration adları (sıralı). Veritabanına bağlanılamazsa istisna fırlatır.</summary>
    Task<IReadOnlyList<string>> BekleyenleriAlAsync(CancellationToken iptal = default);

    /// <summary>Bekleyenleri <c>Database.Migrate()</c> ile uygular; uygulananların adlarını döner.</summary>
    Task<IReadOnlyList<string>> UygulaAsync(CancellationToken iptal = default);
}

/// <summary><see cref="ApplicationDbContext"/> üzerinden gerçek uygulama.</summary>
public sealed class EfMigrasyonKaynagi(ApplicationDbContext db) : IMigrasyonKaynagi
{
    public async Task<IReadOnlyList<string>> BekleyenleriAlAsync(CancellationToken iptal = default)
        => (await db.Database.GetPendingMigrationsAsync(iptal)).ToList();

    public async Task<IReadOnlyList<string>> UygulaAsync(CancellationToken iptal = default)
    {
        var bekleyen = await BekleyenleriAlAsync(iptal);
        if (bekleyen.Count > 0)
        {
            db.Database.Migrate();
        }

        return bekleyen;
    }
}

/// <summary>
/// Komut satırı seçenekleri (<c>--migration-durumu</c>, <c>--migration-uygula</c>) ve açılış denetimi.
/// Seçenekler işini yapıp çıkış kodu döner, web sunucusunu başlatmaz. Çıkış kodları: 0 tamam, 3 bekleyen migration var
/// (yalnızca durum ve açılış denetimi), 4 veritabanına bağlanılamadı, 5 migration uygulanamadı, 2 hatalı kullanım.
/// </summary>
public static class MigrasyonKomutlari
{
    public const string DurumSecenegi = "--migration-durumu";
    public const string UygulaSecenegi = "--migration-uygula";

    public const int Tamam = 0;
    public const int HataliKullanim = 2;
    public const int Bekliyor = 3;
    public const int BaglanilamadiKodu = 4;
    public const int UygulanamadiKodu = 5;

    public const string Cozum =
        "Çözüm: python start.py --kurulum   veya   dotnet run --project src/Selcuk.Identity -- --migration-uygula";

    /// <summary>Seçenek verildiyse "durum" veya "uygula"; hiçbiri yoksa null; ikisi birlikte "hata".</summary>
    public static string? Secenek(IEnumerable<string> args)
    {
        var liste = args.ToList();
        var durum = liste.Contains(DurumSecenegi, StringComparer.Ordinal);
        var uygula = liste.Contains(UygulaSecenegi, StringComparer.Ordinal);
        if (durum && uygula)
        {
            return "hata";
        }

        return durum ? "durum" : uygula ? "uygula" : null;
    }

    /// <summary>Açılış denetimi yalnızca SQL Server'da çalışır (test fabrikaları SQLite + EnsureCreated kullanır, migration geçmişi yoktur).</summary>
    public static bool Gerekli(ApplicationDbContext db) => db.Database.IsSqlServer();

    public static async Task<int> CalistirAsync(string secenek, IMigrasyonKaynagi kaynak, TextWriter cikti, CancellationToken iptal = default)
    {
        switch (secenek)
        {
            case "durum":
                {
                    var (kod, bekleyen) = await DurumAsync(kaynak, cikti, iptal);
                    if (kod != Tamam)
                    {
                        return kod;
                    }

                    if (bekleyen.Count == 0)
                    {
                        cikti.WriteLine("Veritabanı güncel: bekleyen migration yok.");
                        return Tamam;
                    }

                    BekleyenleriYaz(bekleyen, cikti);
                    cikti.WriteLine(Cozum);
                    return Bekliyor;
                }
            case "uygula":
                {
                    var (kod, bekleyen) = await DurumAsync(kaynak, cikti, iptal);
                    if (kod != Tamam)
                    {
                        return kod;
                    }

                    if (bekleyen.Count == 0)
                    {
                        cikti.WriteLine("Veritabanı zaten güncel: uygulanacak migration yok.");
                        return Tamam;
                    }

                    try
                    {
                        var uygulanan = await kaynak.UygulaAsync(iptal);
                        cikti.WriteLine($"{uygulanan.Count} migration uygulandı:");
                        foreach (var ad in uygulanan)
                        {
                            cikti.WriteLine($"  - {ad}");
                        }

                        return Tamam;
                    }
                    catch (Exception ex)
                    {
                        cikti.WriteLine($"Migration uygulanamadı ({ex.GetType().Name}): {ex.Message}");
                        return UygulanamadiKodu;
                    }
                }
            default:
                cikti.WriteLine($"Geçersiz kullanım: {DurumSecenegi} ve {UygulaSecenegi} birlikte verilemez.");
                return HataliKullanim;
        }
    }

    /// <summary>
    /// Açılış denetimi: bekleyen migration varsa 3, veritabanına bağlanılamıyorsa 4, yoksa 0. Hata mesajı Türkçe ve
    /// çözümü söyler; bağlantı dizesi hiçbir yerde yazılmaz.
    /// </summary>
    public static async Task<int> AcilisDenetimiAsync(IMigrasyonKaynagi kaynak, TextWriter hata, CancellationToken iptal = default)
    {
        var (kod, bekleyen) = await DurumAsync(kaynak, hata, iptal);
        if (kod != Tamam)
        {
            return kod;
        }

        if (bekleyen.Count == 0)
        {
            return Tamam;
        }

        hata.WriteLine("Kimlik sunucusu başlatılamadı: veritabanında uygulanmamış migration var. Sistem sessizce eksik tablolarla açılmaz.");
        BekleyenleriYaz(bekleyen, hata);
        hata.WriteLine(Cozum);
        return Bekliyor;
    }

    private static async Task<(int Kod, IReadOnlyList<string> Bekleyen)> DurumAsync(IMigrasyonKaynagi kaynak, TextWriter cikti, CancellationToken iptal)
    {
        try
        {
            return (Tamam, await kaynak.BekleyenleriAlAsync(iptal));
        }
        catch (Exception ex)
        {
            cikti.WriteLine($"Veritabanına bağlanılamadı ({ex.GetType().Name}): {ex.Message}");
            cikti.WriteLine("SQL Server LocalDB çalışıyor mu? (sqllocaldb info MSSQLLocalDB; sqllocaldb start MSSQLLocalDB) "
                            + "Bağlantı dizesini ConnectionStrings:SelcukSSO ile kontrol et.");
            return (BaglanilamadiKodu, []);
        }
    }

    private static void BekleyenleriYaz(IReadOnlyList<string> bekleyen, TextWriter cikti)
    {
        cikti.WriteLine($"Bekleyen migration ({bekleyen.Count}):");
        foreach (var ad in bekleyen)
        {
            cikti.WriteLine($"  - {ad}");
        }
    }
}
