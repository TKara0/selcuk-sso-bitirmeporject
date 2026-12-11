using System.Security.Claims;
using System.Text.Json;
using Microsoft.AspNetCore.Identity;
using Microsoft.IdentityModel.JsonWebTokens;
using OpenIddict.Abstractions;
using Selcuk.Identity.Data;
using Selcuk.Identity.Oidc;
using static OpenIddict.Abstractions.OpenIddictConstants;

namespace Selcuk.Identity.TekSifre;

/// <summary>
/// TekSifre rol modeli ve bu sunucudaki karşılığı. TekSifre'de bir kullanıcının rolleri yalnızca üç şeydir: kullanıcı
/// türü (<c>Ogrenci</c>, <c>AkademikPersonel</c>, <c>IdariPersonel</c>), kurum görevi <c>BolumBaskani</c> ve kişinin
/// <c>&lt;X&gt;Yoneticisi</c> rolleri; komisyon, kurul, danışmanlık gibi uygulamaya özgü roller uygulamanın kendi
/// işidir. Bizde ise bu roller kimlik sunucusunun kataloğundadır (<c>Selcuk.Roller</c>). Bu sınıf yalnızca TekSifre
/// istemcilerine verilecek kümeyi türetir; katalogdaki komisyon/kurul/danışman/sekreter rolleri hiçbir zaman sızmaz.
/// Eşleme: ogrenci → Ogrenci, akademisyen → AkademikPersonel, personel → IdariPersonel (kullanıcı türü rolü),
/// bolum_baskani → BolumBaskani. Katalogda olmayan TekSifre rolleri (<c>SistemYoneticisi</c>, <c>&lt;X&gt;Yoneticisi</c>)
/// kullanıcının <see cref="RolClaimi"/> claim'lerinde (AspNetUserClaims) saklanır; katalog ve <c>RolDogrulayici</c>
/// etkilenmez, veritabanı şeması değişmez.
/// </summary>
public static class TekSifreRolleri
{
    public const string Ogrenci = "Ogrenci";
    public const string AkademikPersonel = "AkademikPersonel";
    public const string IdariPersonel = "IdariPersonel";
    public const string BolumBaskani = "BolumBaskani";
    public const string SistemYoneticisi = TekSifreIstemciOkuyucu.SistemYoneticisi;

    /// <summary>Kullanıcıya özgü, katalogda olmayan TekSifre rolleri (kullanıcı claim türü).</summary>
    public const string RolClaimi = "teksifre_rol";

    /// <summary>
    /// <see cref="RolClaimi"/> değerlerinden hangilerinin <c>TekSifreUyum:RolAtamalari</c>'ndan geldiğini işaretler
    /// (kullanıcı claim türü): ayardan çıkarılan atama bir sonraki girişte geri alınabilsin diye. Hiçbir token'a gitmez.
    /// </summary>
    public const string RolAtamasiClaimi = "teksifre_rol_atamasi";

    /// <summary>
    /// Kitin ortak kurallarındaki (kurallar.md §2.1, v0.3.2) otomasyon yönetici rolleri. Kitin dosyası kullanılmaz;
    /// adlar burada tutulur. <c>TekSifreUyum:RolAtamalari</c> bunları, yüklenen dosyaların <c>yeniRoller</c>'ini ve
    /// <see cref="SistemYoneticisi"/>'ni verebilir.
    /// </summary>
    public static readonly IReadOnlyList<string> KitYoneticiRolleri =
    [
        "SdsYoneticisi", "IskurYoneticisi", "EtikKurulYoneticisi", "CapYdpKoordinatoru", "DanismanlikYoneticisi",
        "StajYoneticisi", "IntibakYoneticisi", "MezuniyetYoneticisi", "KurulKarariYoneticisi", "MudekYoneticisi",
        "LisansProjeYoneticisi",
    ];

    /// <summary>İsteğe bağlı unvan (ör. "Prof. Dr."); kullanıcı claim türü. Token'da <c>title</c> olarak gider.</summary>
    public const string UnvanClaimi = "unvan";

    // TekSifre claim adları (OIDC standart adları dışındakiler).
    public const string GivenName = "given_name";
    public const string FamilyName = "family_name";
    public const string EmailVerified = "email_verified";
    public const string UserType = "user_type";
    public const string Title = "title";
    public const string StudentNo = "student_no";
    public const string PersonnelNo = "personnel_no";
    public const string Department = "department";
    public const string KurumKapsami = "kurum";

    public static readonly IReadOnlySet<string> KurumClaimleri =
        new HashSet<string>(StringComparer.Ordinal) { UserType, Title, StudentNo, PersonnelNo, Department };

    /// <summary>Kullanıcının TekSifre rolleri: türü, BolumBaskani, sonra saklı roller; yinelenen yok.</summary>
    public static IReadOnlyList<string> Hesapla(IEnumerable<string> katalogRolleri, IEnumerable<Claim> kullaniciClaimleri)
    {
        var roller = katalogRolleri.ToHashSet(StringComparer.Ordinal);
        var sonuc = new List<string>();
        if (roller.Contains(Selcuk.Roller.Ogrenci))
        {
            sonuc.Add(Ogrenci);
        }

        if (roller.Contains(Selcuk.Roller.Akademisyen))
        {
            sonuc.Add(AkademikPersonel);
        }

        if (roller.Contains(Selcuk.Roller.Personel))
        {
            sonuc.Add(IdariPersonel);
        }

        if (roller.Contains(Selcuk.Roller.BolumBaskani))
        {
            sonuc.Add(BolumBaskani);
        }

        sonuc.AddRange(kullaniciClaimleri.Where(c => c.Type == RolClaimi).Select(c => c.Value));
        return sonuc.Distinct(StringComparer.Ordinal).ToArray();
    }

    /// <summary>Kullanıcı türü rolü (ilk üçten biri); yoksa null (ör. yalnızca yönetici hesabı).</summary>
    public static string? KullaniciTuru(IEnumerable<string> tekSifreRolleri) =>
        tekSifreRolleri.FirstOrDefault(r => r is Ogrenci or AkademikPersonel or IdariPersonel);

    /// <summary>"Ad Soyad" metnini böler: son sözcük soyad, öncesi ad. Tek sözcükte yalnızca ad.</summary>
    public static (string Ad, string? Soyad) AdiBol(string? adSoyad)
    {
        var temiz = string.Join(' ', (adSoyad ?? string.Empty).Split(' ', StringSplitOptions.RemoveEmptyEntries));
        var son = temiz.LastIndexOf(' ');
        return son < 0 ? (temiz, null) : (temiz[..son], temiz[(son + 1)..]);
    }

    /// <summary>Bölüm adı: kurumsal hesapta gelen sondaki " Bölümü" atılır (varsa).</summary>
    public static string? BolumAdi(string? bolum)
    {
        if (string.IsNullOrWhiteSpace(bolum))
        {
            return null;
        }

        var ad = bolum.Trim();
        return ad.EndsWith(" Bölümü", StringComparison.Ordinal) ? ad[..^" Bölümü".Length] : ad;
    }

    /// <summary>
    /// TekSifre istemcisine verilecek kimliği hazırlar: <paramref name="identity"/> üzerindeki rolleri TekSifre
    /// rolleriyle (daima JSON dizisi) değiştirir ve TekSifre claim'lerini ekler. <see cref="OidcKimlik.KullaniciClaimleriniEkleAsync"/>
    /// çağrıldıktan sonra kullanılır; mevcut 14 istemcinin yolu bu sınıfı hiç çağırmaz.
    /// </summary>
    public static async Task KimligiHazirlaAsync(ClaimsIdentity identity, ApplicationUser user, UserManager<ApplicationUser> userManager)
    {
        var claimler = await userManager.GetClaimsAsync(user);
        var roller = Hesapla(await userManager.GetRolesAsync(user), claimler);
        var (ad, soyad) = AdiBol(user.AdSoyad);

        identity.RemoveClaims(Claims.Role);
        identity.AddClaim(new Claim(Claims.Role, JsonSerializer.Serialize(roller), JsonClaimValueTypes.JsonArray));
        // Kurumsal claim'ler (fakulte, bolum, sicil, ogrenci_no, personel_eposta) TekSifre istemcisine gitmez; yerlerini
        // aşağıdakiler alır. personnel_no yalnızca sicil claim'inden gelir; sicili olmayan (API 2.1.0 sonrası kurumsal)
        // personelde yoktur, e-postadan uydurulmaz (e-posta zaten email claim'indedir).
        identity.RemoveClaims(OidcKimlik.FakulteClaim).RemoveClaims(OidcKimlik.BolumClaim)
                .RemoveClaims(OidcKimlik.SicilClaim).RemoveClaims(OidcKimlik.OgrenciNoClaim)
                .RemoveClaims(OidcKimlik.PersonelEpostaClaim);

        identity.SetClaim(GivenName, string.IsNullOrEmpty(ad) ? null : ad)
                .SetClaim(FamilyName, soyad)
                .SetClaim(UserType, KullaniciTuru(roller))
                .SetClaim(Title, claimler.FirstOrDefault(c => c.Type == UnvanClaimi)?.Value)
                .SetClaim(StudentNo, claimler.FirstOrDefault(c => c.Type == OidcKimlik.OgrenciNoClaim)?.Value)
                .SetClaim(PersonnelNo, claimler.FirstOrDefault(c => c.Type == OidcKimlik.SicilClaim)?.Value)
                .SetClaim(Department, BolumAdi(user.Bolum));
        // email_verified bir mantıksal değerdir (OIDC Core 5.1): metin değil JSON boolean olarak yazılır.
        // Yetkilendirme kodundaki kimlik bu claim'i zaten taşır (authorize'da eklenir); iki kez yazılırsa JSON dizisi olur.
        identity.RemoveClaims(EmailVerified);
        identity.AddClaim(new Claim(EmailVerified, user.EmailConfirmed ? "true" : "false", ClaimValueTypes.Boolean));
    }

    /// <summary>userinfo yanıtı için aynı bilgiler (kapsama göre).</summary>
    public static async Task BilgiEkleAsync(IDictionary<string, object> bilgi, ClaimsPrincipal principal, ApplicationUser user,
        UserManager<ApplicationUser> userManager)
    {
        var claimler = await userManager.GetClaimsAsync(user);
        var roller = Hesapla(await userManager.GetRolesAsync(user), claimler);

        if (principal.HasScope(Scopes.Profile))
        {
            var (ad, soyad) = AdiBol(user.AdSoyad);
            if (!string.IsNullOrEmpty(ad))
            {
                bilgi[GivenName] = ad;
            }

            if (soyad is not null)
            {
                bilgi[FamilyName] = soyad;
            }
        }

        if (principal.HasScope(Scopes.Email))
        {
            bilgi[EmailVerified] = user.EmailConfirmed;
        }

        if (principal.HasScope(Scopes.Roles))
        {
            bilgi[Claims.Role] = roller;
        }

        if (principal.HasScope(KurumKapsami))
        {
            Ekle(bilgi, UserType, KullaniciTuru(roller));
            Ekle(bilgi, Title, claimler.FirstOrDefault(c => c.Type == UnvanClaimi)?.Value);
            Ekle(bilgi, StudentNo, claimler.FirstOrDefault(c => c.Type == OidcKimlik.OgrenciNoClaim)?.Value);
            Ekle(bilgi, PersonnelNo, claimler.FirstOrDefault(c => c.Type == OidcKimlik.SicilClaim)?.Value);
            Ekle(bilgi, Department, BolumAdi(user.Bolum));
        }

        // Kurumsal claim'ler (fakulte, bolum, sicil, ogrenci_no, personel_eposta) TekSifre yanıtında yoktur; "department"
        // bölümün adıdır.
        foreach (var ad in new[] { OidcKimlik.FakulteClaim, OidcKimlik.BolumClaim, OidcKimlik.SicilClaim, OidcKimlik.OgrenciNoClaim,
                     OidcKimlik.PersonelEpostaClaim })
        {
            bilgi.Remove(ad);
        }
    }

    private static void Ekle(IDictionary<string, object> bilgi, string ad, string? deger)
    {
        if (!string.IsNullOrEmpty(deger))
        {
            bilgi[ad] = deger;
        }
    }
}
