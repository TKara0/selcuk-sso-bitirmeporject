using System.Collections.Immutable;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Selcuk.Identity.Data;
using Selcuk.Identity.TekSifre;

namespace Selcuk.Identity.Yonetim;

/// <summary>
/// Bölüm başkanının daralttığı uygulama erişiminin tek karar noktası. Kural: kişinin, istemcinin genel izinliRoller
/// listesinde olan ve kendi bölümü için kapatılmamış en az bir rolü varsa girer; yoksa girmez. Yalnızca bölüm
/// otomasyonlarına (<see cref="OtomasyonKimlikleri"/>) ve kullanıcı kaydında bölümü olan kişilere uygulanır; kampüs
/// uygulamaları, Demo API, Tek Kapı ve TekSifre istemcileri kapsam dışıdır. Genel listeyi bu servis değiştirmez:
/// kısıt yalnızca daraltır. <see cref="KilitliRoller"/> hiçbir zaman kapalı sayılmaz.
/// </summary>
public sealed class BolumErisimi(ApplicationDbContext db)
{
    /// <summary>Bölüm başkanının erişimini kapatabileceği 11 bölüm otomasyonu (Uygulamalarım sırasıyla).</summary>
    public static readonly IReadOnlyList<string> OtomasyonKimlikleri =
    [
        Istemciler.IntibakOtomasyonuClientId, Istemciler.StajOtomasyonuClientId, Istemciler.MezuniyetOtomasyonuClientId,
        Istemciler.CapYandalOtomasyonuClientId, Istemciler.DanismanlikOtomasyonuClientId,
        Istemciler.LisansProjeleriOtomasyonuClientId, Istemciler.IskurOtomasyonuClientId,
        Istemciler.EtikKurulOtomasyonuClientId, Istemciler.BolumKurulOtomasyonuClientId,
        Istemciler.MudekOtomasyonuClientId, Istemciler.SinavAnaliziOtomasyonuClientId,
    ];

    /// <summary>
    /// Kapatılamayan roller: başkanın kendi bölümündeki yönetimini ve otomasyonlardaki yerini kaybetmesini önler
    /// (bolum_baskani) ve fakülte kapsamlı görevi bölüm başkanının yetkisinden çıkarır (fakulte_sekreteri).
    /// </summary>
    public static readonly IReadOnlyList<string> KilitliRoller = [Roller.BolumBaskani, Roller.FakulteSekreteri];

    public static bool Kilitli(string? rol) =>
        rol is not null && KilitliRoller.Contains(rol, StringComparer.OrdinalIgnoreCase);

    /// <summary>İstemci kapsamda mı: 11 otomasyondan biri ve TekSifre uyum modunda kaydedilmiş bir istemci değil.</summary>
    public static bool KapsamdaMi(string? istemciKimligi, ImmutableDictionary<string, JsonElement> ozellikler) =>
        istemciKimligi is not null && OtomasyonKimlikleri.Contains(istemciKimligi, StringComparer.Ordinal)
        && !TekSifreBaslangici.TekSifreIstemcisi(ozellikler);

    /// <summary>
    /// Saf kural: genel liste izinli rol içeriyorsa ve kişinin o listeyle eşleşen rollerinin hepsi kapalıysa true
    /// (kısıt yüzünden girmez). Eşleşen rolü hiç olmayan kişi zaten genel izinle reddedilir; kullanıcı adıyla izinli
    /// kişi ve boş genel liste (herkes) kısıttan etkilenmez.
    /// </summary>
    public static bool Engelli(IReadOnlySet<string>? izinliRoller, IReadOnlySet<string>? izinliKullaniciAdlari,
        string? kullaniciAdi, IEnumerable<string> roller, IReadOnlySet<string> kapaliRoller)
    {
        if (izinliRoller is not { Count: > 0 })
        {
            return false;
        }

        if (kullaniciAdi is not null && izinliKullaniciAdlari?.Contains(kullaniciAdi) == true)
        {
            return false;
        }

        var eslesen = roller.Where(izinliRoller.Contains).ToList();
        return eslesen.Count > 0 && eslesen.All(r => kapaliRoller.Contains(r) && !Kilitli(r));
    }

    /// <summary>Kullanıcının bölümü kuralın uygulanacağı biçimde dolu mu (bölüm boşsa kural uygulanmaz).</summary>
    public static bool BolumuVar(ApplicationUser user) => !string.IsNullOrWhiteSpace(user.Bolum);

    /// <summary>Bir bölümün kapattığı roller, istemci kimliğine göre (harf duyarsız rol kümeleri; kilitli roller dahil edilmez).</summary>
    public async Task<IReadOnlyDictionary<string, HashSet<string>>> KapaliRollerAsync(
        string? fakulte, string? bolum, CancellationToken cancellationToken = default)
    {
        var sonuc = new Dictionary<string, HashSet<string>>(StringComparer.Ordinal);
        var (f, b) = (fakulte ?? string.Empty, bolum ?? string.Empty);
        if (b.Length == 0)
        {
            return sonuc;
        }

        var satirlar = await db.BolumErisimKisitlari.AsNoTracking()
            .Where(k => k.Fakulte == f && k.Bolum == b)
            .ToListAsync(cancellationToken);
        // Veritabanı karşılaştırması harf duyarsız olabilir; bölüm ve fakülte birebir aynı olmalı.
        foreach (var satir in satirlar.Where(k => k.Fakulte == f && k.Bolum == b && !Kilitli(k.Rol)))
        {
            if (!sonuc.TryGetValue(satir.ClientId, out var kume))
            {
                sonuc[satir.ClientId] = kume = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            }

            kume.Add(satir.Rol);
        }

        return sonuc;
    }

    /// <summary>
    /// Kullanıcı bu istemciye yalnızca bölüm kısıtı yüzünden mi giremiyor (genel izin var, kısıt kapatmış). İstemci
    /// kapsamda değilse veya kullanıcının bölümü yoksa her zaman false. Uygulamalarım gibi çok istemcili yerler
    /// <see cref="KapaliRollerAsync"/> sonucunu bir kez alıp bu işlevi her kart için çağırır.
    /// </summary>
    public static bool EngelliMi(IReadOnlyDictionary<string, HashSet<string>> kapaliRoller, string? istemciKimligi,
        ImmutableDictionary<string, JsonElement> ozellikler, ApplicationUser user, IEnumerable<string> roller) =>
        KapsamdaMi(istemciKimligi, ozellikler) && BolumuVar(user)
        && kapaliRoller.TryGetValue(istemciKimligi!, out var kume)
        && Engelli(Oidc.IstemciErisimi.Liste(ozellikler, Istemciler.IzinliRollerOzelligi),
            Oidc.IstemciErisimi.Liste(ozellikler, Istemciler.IzinliKullaniciAdlariOzelligi),
            user.UserName, roller, kume);

    public async Task<bool> EngelliMiAsync(string? istemciKimligi, ImmutableDictionary<string, JsonElement> ozellikler,
        ApplicationUser user, IEnumerable<string> roller, CancellationToken cancellationToken = default) =>
        KapsamdaMi(istemciKimligi, ozellikler) && BolumuVar(user)
        && EngelliMi(await KapaliRollerAsync(user.Fakulte, user.Bolum, cancellationToken), istemciKimligi, ozellikler, user, roller);
}
