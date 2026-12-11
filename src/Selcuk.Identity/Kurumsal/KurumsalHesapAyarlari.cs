using System.Globalization;

namespace Selcuk.Identity.Kurumsal;

/// <summary>
/// "KurumsalHesap" ayarları. Mod "Kapali" (varsayılan) iken kurumsal doğrulama servisine hiç istek gitmez; "TestApi"
/// iken fakültenin kurgusal veri döndüren test API'si kullanılır. Açılışta doğrulanır (<see cref="Oku"/>).
/// </summary>
public sealed class KurumsalHesapAyarlari
{
    public const string Bolum = "KurumsalHesap";
    public const string KapaliModu = "Kapali";
    public const string TestApiModu = "TestApi";

    /// <summary>Kurumsal giriş açık mı (Mod "TestApi").</summary>
    public bool Etkin { get; private init; }

    /// <summary>Servisin kök adresi (sonunda "/"); yalnızca <see cref="Etkin"/> iken dolu.</summary>
    public Uri? ApiAdresi { get; private init; }

    public TimeSpan ZamanAsimi { get; private init; } = TimeSpan.FromSeconds(5);

    public string OgrenciAlanAdi { get; private init; } = "ogr.selcuk.edu.tr";

    public string PersonelAlanAdi { get; private init; } = "selcuk.edu.tr";

    /// <summary>
    /// API'de olmayan idari görev ve komisyon rolleri: kurumsal e-posta (küçük harf) → rol listesi (yerel eşleme). API
    /// 2.1.0'dan beri personel e-postayla tanınır; sicil anahtarı kabul edilmez.
    /// </summary>
    public IReadOnlyDictionary<string, string[]> EkRoller { get; private init; } = new Dictionary<string, string[]>();

    /// <summary>
    /// Öğrenci e-postasıyla (OgrenciAlanAdi) kurumsal giriş açık mı ("KurumsalHesap:OgrenciGirisi", varsayılan false).
    /// Kapalıyken öğrenci e-postası API'ye hiç gönderilmez. Öğrenci e-postasından öğrenci numarasına geçiş kuralı API
    /// belgesinde açıkça yazılı değildir (docs/DECISIONS.md); kural doğrulanmadan açılmaz.
    /// </summary>
    public bool OgrenciGirisi { get; private init; }

    /// <summary>
    /// Öğrenci e-postasından öğrenci numarasına geçiş kuralı ("KurumsalHesap:OgrenciNoKurali"): <see cref="KuralYok"/>
    /// (varsayılan) veya <see cref="KuralEpostaYerelKismi"/>. Öğrenci girişi yalnızca <see cref="OgrenciGirisi"/> açık VE
    /// kural <see cref="KuralEpostaYerelKismi"/> iken yapılır; aksi hâlde öğrenci e-postası API'ye gönderilmez.
    /// Kural, Selçuk'ta öğrenci e-postasının numara@ogr.selcuk.edu.tr biçiminde olduğu varsayımına dayanır ve gerçek test
    /// hesabıyla doğrulanmamıştır.
    /// </summary>
    public string OgrenciNoKurali { get; private init; } = KuralYok;

    public const string KuralYok = "Yok";
    public const string KuralEpostaYerelKismi = "EpostaYerelKismi";

    /// <summary>Öğrenci e-postasıyla kurumsal giriş gerçekten yapılabilir mi (iki ayar birlikte).</summary>
    public bool OgrenciGirisiEtkin => OgrenciGirisi && OgrenciNoKurali == KuralEpostaYerelKismi;

    /// <summary>
    /// Bu öğrenim durumundaki öğrenci kurumsal hesapla giremez ("KurumsalHesap:EngelliOgrenimDurumlari"). Ayar yoksa
    /// <see cref="VarsayilanEngelliDurumlar"/>. API'de bugün görülen engelli durum yalnızca "Pasif"tir.
    /// </summary>
    public IReadOnlySet<string> EngelliOgrenimDurumlari { get; private init; } = new HashSet<string>();

    public static readonly IReadOnlyList<string> VarsayilanEngelliDurumlar = ["Pasif", "Mezun", "İlişiği Kesilmiş"];

    private static readonly StringComparer Tr = StringComparer.Create(CultureInfo.GetCultureInfo("tr-TR"), ignoreCase: true);

    /// <summary>Ayarları okur ve doğrular; geçersizse Türkçe hatayla durur.</summary>
    public static KurumsalHesapAyarlari Oku(IConfiguration configuration, IHostEnvironment environment)
    {
        var bolum = configuration.GetSection(Bolum);
        var mod = bolum["Mod"] ?? KapaliModu;
        if (mod == KapaliModu)
        {
            return new KurumsalHesapAyarlari();
        }

        if (mod != TestApiModu)
        {
            throw Hata($"Mod '{KapaliModu}' veya '{TestApiModu}' olmalıdır (verilen: '{mod}').");
        }

        // Test API'si yalnızca geliştirmede kullanılır ("Testing" otomatik testlerdir; onlarda istek sahte handler'a gider).
        if (!environment.IsDevelopment() && !environment.IsEnvironment("Testing"))
        {
            throw Hata($"'{TestApiModu}' modu yalnızca Development ortamında kullanılabilir.");
        }

        if (!Uri.TryCreate(bolum["ApiAdresi"]?.TrimEnd('/') + "/", UriKind.Absolute, out var adres)
            || adres.Scheme != Uri.UriSchemeHttps
            || adres.UserInfo.Length != 0 || adres.Query.Length != 0 || adres.Fragment.Length != 0)
        {
            throw Hata("ApiAdresi https ile başlayan mutlak bir adres olmalıdır.");
        }

        var zamanAsimi = TimeSpan.FromSeconds(5);
        if (bolum["ZamanAsimi"] is { } metin
            && (!TimeSpan.TryParse(metin, CultureInfo.InvariantCulture, out zamanAsimi) || zamanAsimi <= TimeSpan.Zero))
        {
            throw Hata("ZamanAsimi sıfırdan büyük bir süre olmalıdır (ör. 00:00:05).");
        }

        var ogrenci = AlanAdi(bolum, "OgrenciAlanAdi", "ogr.selcuk.edu.tr");
        var personel = AlanAdi(bolum, "PersonelAlanAdi", "selcuk.edu.tr");
        if (ogrenci == personel)
        {
            throw Hata("OgrenciAlanAdi ve PersonelAlanAdi farklı olmalıdır.");
        }

        var ekRoller = new Dictionary<string, string[]>(StringComparer.Ordinal);
        foreach (var kayit in bolum.GetSection("EkRoller").GetChildren())
        {
            // Anahtar personelin kurumsal e-postasıdır (sicil artık yoktur); büyük/küçük harf duyarsız eşleşir.
            var eposta = kayit.Key.Trim().ToLowerInvariant();
            if (!eposta.EndsWith("@" + personel, StringComparison.Ordinal) || eposta.Length <= personel.Length + 1)
            {
                throw Hata($"EkRoller anahtarı '{kayit.Key}' bir personel e-postası (...@{personel}) olmalıdır; sicil kullanılamaz.");
            }

            var roller = kayit.Get<string[]>() ?? [];
            // Kullanıcı türü API'deki unvandan gelir; eşlemeyle yalnızca görev ve komisyon rolü verilir.
            if (roller.FirstOrDefault(r => Roller.Bul(r) is null or { Katman: RolKatmani.KullaniciTuru }) is { } gecersiz)
            {
                throw Hata($"EkRoller:{kayit.Key} içindeki '{gecersiz}' bir görev veya komisyon rolü değil.");
            }

            ekRoller[eposta] = roller;
        }

        var ogrenciGirisi = false;
        if (bolum["OgrenciGirisi"] is { } ogrenciMetni && !bool.TryParse(ogrenciMetni, out ogrenciGirisi))
        {
            throw Hata("OgrenciGirisi true veya false olmalıdır.");
        }

        var ogrenciNoKurali = bolum["OgrenciNoKurali"] ?? KuralYok;
        if (ogrenciNoKurali is not (KuralYok or KuralEpostaYerelKismi))
        {
            throw Hata($"OgrenciNoKurali '{KuralYok}' veya '{KuralEpostaYerelKismi}' olmalıdır (verilen: '{ogrenciNoKurali}').");
        }

        var durumBolumu = bolum.GetSection("EngelliOgrenimDurumlari");
        if (durumBolumu.Value is { Length: > 0 })
        {
            throw Hata("EngelliOgrenimDurumlari bir dizi olmalıdır.");
        }

        var durumlar = durumBolumu.GetChildren().Select(d => d.Value?.Trim() ?? string.Empty).ToList();
        if (durumlar.Count == 0)
        {
            durumlar = [.. VarsayilanEngelliDurumlar];
        }

        // Devam eden durumlar yanlışlıkla engellenirse bütün öğrenciler dışarıda kalır.
        if (durumlar.Any(d => d.Length == 0 || Tr.Equals(d, "Aktif")))
        {
            throw Hata("EngelliOgrenimDurumlari boş değer veya 'Aktif' içeremez.");
        }

        return new KurumsalHesapAyarlari
        {
            Etkin = true,
            EngelliOgrenimDurumlari = durumlar.ToHashSet(Tr),
            ApiAdresi = adres,
            ZamanAsimi = zamanAsimi,
            OgrenciAlanAdi = ogrenci,
            PersonelAlanAdi = personel,
            EkRoller = ekRoller,
            OgrenciGirisi = ogrenciGirisi,
            OgrenciNoKurali = ogrenciNoKurali,
        };
    }

    private static string AlanAdi(IConfigurationSection bolum, string anahtar, string varsayilan)
    {
        var deger = (bolum[anahtar] ?? varsayilan).Trim().ToLowerInvariant();
        return deger.Length > 0 && !deger.Contains('@') ? deger : throw Hata($"{anahtar} boş olamaz ve '@' içeremez.");
    }

    private static InvalidOperationException Hata(string mesaj) => new($"'{Bolum}' ayarı geçersiz: {mesaj}");
}
