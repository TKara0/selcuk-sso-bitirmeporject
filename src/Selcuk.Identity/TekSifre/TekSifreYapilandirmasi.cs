namespace Selcuk.Identity.TekSifre;

/// <summary>Gerçek bir kullanıcıya verilen TekSifre rolü: kullanıcı adıyla veya (kurumsal hesapta) sicille.</summary>
public sealed record TekSifreRolAtamasi(string Rol, string? KullaniciAdi, string? Sicil);

/// <summary>
/// Açılışta okunmuş TekSifre uyum yapılandırması: ayarlar, (varsa) doğrulanmış istemci dosyaları ve rol atamaları. Kapalı
/// modda <see cref="Etkin"/> false'tur ve hiçbir dosya okunmaz. Dosyalar Program.cs'te, hizmetler kurulmadan okunur;
/// hatalı dosya veya atama uygulamanın açılışını Türkçe, dosya ve alan adı veren bir iletiyle durdurur.
/// </summary>
public sealed class TekSifreYapilandirmasi
{
    public const string RolAtamalariAyari = TekSifreAyarlari.Bolum + ":RolAtamalari";

    public static TekSifreYapilandirmasi Kapali { get; } = new(TekSifreAyarlari.Kapali, []);

    public TekSifreYapilandirmasi(TekSifreAyarlari ayarlar, IReadOnlyList<TekSifreIstemciDosyasi> dosyalar,
        IReadOnlyList<TekSifreRolAtamasi>? rolAtamalari = null)
    {
        Ayarlar = ayarlar;
        Dosyalar = dosyalar;
        RolAtamalari = rolAtamalari ?? [];
    }

    public TekSifreAyarlari Ayarlar { get; }

    public IReadOnlyList<TekSifreIstemciDosyasi> Dosyalar { get; }

    public IReadOnlyList<TekSifreRolAtamasi> RolAtamalari { get; }

    public bool Etkin => Ayarlar.Etkin;

    /// <summary>Dosyalardaki istemci kimlikleri (bizim aynı adlı otomasyon istemcimiz varsa onu devralır).</summary>
    public IReadOnlySet<string> IstemciKimlikleri =>
        Dosyalar.Select(d => d.Istemci.ClientId).ToHashSet(StringComparer.Ordinal);

    public static TekSifreYapilandirmasi Oku(IConfiguration configuration, IHostEnvironment environment, string[] komutSatiri)
    {
        var ayarlar = TekSifreAyarlari.Oku(configuration, environment, komutSatiri);
        if (!ayarlar.Etkin)
        {
            return Kapali;
        }

        var dosyalar = ayarlar.IstemciDosyalari.Select(TekSifreIstemciOkuyucu.Oku).ToList();
        var yinelenen = dosyalar.GroupBy(d => d.Istemci.ClientId, StringComparer.Ordinal).FirstOrDefault(g => g.Count() > 1);
        if (yinelenen is not null)
        {
            throw new InvalidOperationException(
                $"'{yinelenen.Key}' istemci kimliği birden çok dosyada var: {string.Join(", ", yinelenen.Select(d => d.Dosya))}. " +
                "Her grubun clientId'si farklı olmalı; aynı otomasyonu yapan iki grubu ayrı açılışlarda çalıştır.");
        }

        // Demo kullanıcılarda geçen roller bilinen roller olmalı: yerleşik üçü, BolumBaskani veya yeniRoller'de tanımlı.
        var bilinen = new HashSet<string>(StringComparer.Ordinal)
        {
            TekSifreRolleri.Ogrenci, TekSifreRolleri.AkademikPersonel, TekSifreRolleri.IdariPersonel, TekSifreRolleri.BolumBaskani,
        };
        bilinen.UnionWith(dosyalar.SelectMany(d => d.YeniRoller).Select(r => r.Kod));
        foreach (var dosya in dosyalar)
        {
            foreach (var demo in dosya.DemoKullanicilar)
            {
                var bilinmeyen = demo.Roller.FirstOrDefault(r => !bilinen.Contains(r));
                if (bilinmeyen is not null)
                {
                    throw new InvalidOperationException(
                        $"{dosya.Dosya}: demoKullanicilar '{demo.KullaniciAdi}' için '{bilinmeyen}' rolü tanımlı değil (yeniRoller'e ekleyin).");
                }
            }
        }

        return new TekSifreYapilandirmasi(ayarlar, dosyalar, RolAtamalariniOku(configuration, dosyalar));
    }

    /// <summary>
    /// <c>TekSifreUyum:RolAtamalari</c>: her kayıtta bir <c>Rol</c> ve tam olarak biri dolu <c>KullaniciAdi</c> veya
    /// <c>Sicil</c>. Rol yalnızca kitin yönetici rollerinden biri, yüklenen dosyaların <c>yeniRoller</c>'inden biri veya
    /// <c>SistemYoneticisi</c> olabilir; kullanıcı türleri, <c>BolumBaskani</c> ve bu sunucunun katalog rolleri buradan
    /// verilemez (onların kaynağı katalog ve bölüm yönetimidir). Kural dışı kayıt açılışı durdurur.
    /// </summary>
    internal static IReadOnlyList<TekSifreRolAtamasi> RolAtamalariniOku(IConfiguration configuration,
        IReadOnlyList<TekSifreIstemciDosyasi> dosyalar)
    {
        var izinli = new HashSet<string>(TekSifreRolleri.KitYoneticiRolleri, StringComparer.Ordinal) { TekSifreRolleri.SistemYoneticisi };
        izinli.UnionWith(dosyalar.SelectMany(d => d.YeniRoller).Select(r => r.Kod));
        var katalogTuru = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            TekSifreRolleri.Ogrenci, TekSifreRolleri.AkademikPersonel, TekSifreRolleri.IdariPersonel, TekSifreRolleri.BolumBaskani,
        };
        katalogTuru.UnionWith(Selcuk.Roller.Tumu);

        var atamalar = new List<TekSifreRolAtamasi>();
        foreach (var kayit in configuration.GetSection(RolAtamalariAyari).GetChildren())
        {
            var alan = $"{RolAtamalariAyari}:{kayit.Key}";
            var rol = kayit["Rol"]?.Trim();
            var kullaniciAdi = Bos(kayit["KullaniciAdi"]);
            var sicil = Bos(kayit["Sicil"]);
            if (string.IsNullOrEmpty(rol))
            {
                throw new InvalidOperationException($"'{alan}:Rol' boş olamaz.");
            }

            if (katalogTuru.Contains(rol))
            {
                throw new InvalidOperationException(
                    $"'{alan}:Rol' = '{rol}' bu sunucunun rol kataloğundan gelir; RolAtamalari ile verilemez " +
                    "(yalnızca kitin <X>Yoneticisi rolleri, dosyalardaki yeniRoller veya SistemYoneticisi).");
            }

            if (!izinli.Contains(rol))
            {
                throw new InvalidOperationException(
                    $"'{alan}:Rol' = '{rol}' bilinmeyen bir TekSifre rolü. İzinli: kitin yönetici rolleri " +
                    $"({string.Join(", ", TekSifreRolleri.KitYoneticiRolleri)}), yüklenen dosyaların yeniRoller'i veya " +
                    $"{TekSifreRolleri.SistemYoneticisi}.");
            }

            if ((kullaniciAdi is null) == (sicil is null))
            {
                throw new InvalidOperationException($"'{alan}' için KullaniciAdi veya Sicil'den tam olarak biri verilmeli.");
            }

            atamalar.Add(new TekSifreRolAtamasi(rol, kullaniciAdi, sicil));
        }

        return atamalar;

        static string? Bos(string? deger) => string.IsNullOrWhiteSpace(deger) ? null : deger.Trim();
    }
}
