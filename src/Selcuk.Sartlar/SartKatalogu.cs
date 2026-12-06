using System.Globalization;

namespace Selcuk.Sartlar;

/// <summary>Bir şart değerinin türü. Oran: kodda ve ayarda 0-1 arası, ekranda yüzde olarak girilir.</summary>
public enum SartTuru
{
    Tamsayi,
    Ondalik,
    Oran,
    Harf,
}

/// <summary>
/// Bir otomasyon şartının tanımı (tek kaynak: hem kimlik sunucusunun doğrulaması hem otomasyonun okuması bunu kullanır).
/// Anahtar, otomasyonun ayar bölümündeki yoldur (ör. "GerekenAkts", "Cap:Kontenjan"). Alt, Ust ve Adim Oran türünde
/// yüzde puanıdır (40, 95, 5), diğerlerinde değerin kendisidir. BolumeGoreMi false ise değer yalnızca appsettings'te
/// kalır ve bölüm başkanı değiştiremez (SabitGerekce nedeni söyler).
/// </summary>
public sealed record SartTanimi(
    string Anahtar, string Etiket, SartTuru Tur, string Birim, decimal Alt, decimal Ust, decimal Adim,
    bool BolumeGoreMi = true, string? SabitGerekce = null)
{
    public bool Degistirilebilir => BolumeGoreMi && Tur != SartTuru.Harf;
}

/// <summary>Bir otomasyonun şart tanımları. UygulamaKimligi, OpenIddict istemci kimliğidir ("Kimlik:ClientId").</summary>
public sealed record UygulamaSartlari(string UygulamaKimligi, string Ad, string AyarBolumu, IReadOnlyList<SartTanimi> Sartlar)
{
    public bool DegistirilebilirVar => Sartlar.Any(s => s.Degistirilebilir);
}

/// <summary>Bir ham değerin doğrulama sonucu; Deger, saklanan ve ayara yazılan değişmez biçimdir (nokta ondalık).</summary>
public sealed record SartSonucu(bool Gecerli, string? Deger, string? Hata)
{
    public static SartSonucu Tamam(string deger) => new(true, deger, null);

    public static SartSonucu Ret(string hata) => new(false, null, hata);
}

/// <summary>
/// Bölüm bazında değiştirilebilen şart değerlerinin kataloğu. Sınırlar kodda sabittir: bölüm başkanı bunların dışına
/// çıkamaz. Varsayılan değerler otomasyonların appsettings.json'ındadır; burada yoktur. Değerler örnektir, gerçek
/// yönetmelik değildir.
/// </summary>
public static class SartKatalogu
{
    public const string YonetmelikSabitiGerekcesi = "Üniversite genelinde yönetmelikle sabittir; bölüme göre değişmez.";

    private const string Gno = "GNO";

    public static readonly IReadOnlyList<UygulamaSartlari> Tumu =
    [
        new("staj-otomasyonu", "Staj Otomasyonu", "", []),
        new("intibak-otomasyonu", "İntibak Otomasyonu", "IntibakSartlari",
        [
            new("MuafiyetIcinEnDusukNot", "Muafiyet için en düşük harf notu", SartTuru.Harf, "harf notu", 0, 0, 0,
                BolumeGoreMi: false, SabitGerekce: "Harf notu eşiği üniversite genelinde yönetmelikle sabittir."),
            new("EnFazlaMuafAkts", "Bir başvuruda en fazla muaf AKTS", SartTuru.Tamsayi, "AKTS", 30, 240, 1),
        ]),
        new("mezuniyet-otomasyonu", "Mezuniyet Otomasyonu", "MezuniyetSartlari",
        [
            new("GerekenAkts", "Gereken toplam AKTS", SartTuru.Tamsayi, "AKTS", 180, 300, 1),
            new("GnoAltSiniri", "Mezuniyet GNO alt sınırı", SartTuru.Ondalik, Gno, 2.00m, 4.00m, 0.05m),
        ]),
        new("cap-yandal-otomasyonu", "ÇAP-Yandal Otomasyonu", "CapYandalSartlari",
        [
            new("Cap:BasvuruGnoAltSiniri", "ÇAP başvuru GNO alt sınırı", SartTuru.Ondalik, Gno, 3.00m, 4.00m, 0.05m),
            new("Cap:BasariYuzdesiUstSiniri", "ÇAP başarı sırası (sınıfın ilk yüzdesi)", SartTuru.Tamsayi, "%", 1, 20, 1),
            new("Cap:DevamGnoAltSiniri", "ÇAP devam GNO alt sınırı", SartTuru.Ondalik, Gno, 2.50m, 4.00m, 0.05m),
            new("Cap:Kontenjan", "ÇAP kontenjanı", SartTuru.Tamsayi, "öğrenci", 1, 50, 1),
            new("Yandal:BasvuruGnoAltSiniri", "Yandal başvuru GNO alt sınırı", SartTuru.Ondalik, Gno, 2.50m, 4.00m, 0.05m),
            new("Yandal:DevamGnoAltSiniri", "Yandal devam GNO alt sınırı", SartTuru.Ondalik, Gno, 2.00m, 4.00m, 0.05m),
            new("Yandal:Kontenjan", "Yandal kontenjanı", SartTuru.Tamsayi, "öğrenci", 1, 50, 1),
        ]),
        new("etik-kurul-otomasyonu", "Etik Kurul Otomasyonu", "EtikKurulSartlari",
        [
            new("IncelemeSuresiHedefiGun", "İnceleme süresi hedefi", SartTuru.Tamsayi, "gün", 7, 180, 1),
            new("KararIcinGerekenGorusSayisi", "Karar için gereken üye görüşü", SartTuru.Tamsayi, "görüş", 1, 9, 1),
        ]),
        new("bolum-kurul-otomasyonu", "Bölüm Kurul Karar Otomasyonu", "ToplantiSartlari",
        [
            new("YeterSayiOrani", "Toplantı yeter sayısı oranı", SartTuru.Oran, "%", 0, 0, 0,
                BolumeGoreMi: false, SabitGerekce: "Toplantı yeter sayısı yönetmelikle sabittir (üye tamsayısının yarıdan fazlası)."),
            new("KararCogunluguOrani", "Karar çoğunluğu oranı", SartTuru.Oran, "%", 0, 0, 0,
                BolumeGoreMi: false, SabitGerekce: "Karar çoğunluğu yönetmelikle sabittir (katılanların yarıdan fazlası)."),
        ]),
        new("lisans-projeleri-otomasyonu", "Lisans Projeleri Otomasyonu", "ProjeSartlari",
        [
            new("HocaBasinaEnFazlaProje", "Hoca başına en fazla proje", SartTuru.Tamsayi, "proje", 1, 10, 1),
            new("OgrenciBasinaTercihSayisi", "Öğrenci başına konu tercihi", SartTuru.Tamsayi, "tercih", 1, 10, 1),
        ]),
        new("danismanlik-otomasyonu", "Öğrenci Danışmanlık Otomasyonu", "DanismanlikSartlari",
        [
            new("DanismanBasinaEnFazlaOgrenci", "Danışman başına en fazla öğrenci", SartTuru.Tamsayi, "öğrenci", 1, 40, 1),
            new("GorusmeAraligiHedefiGun", "Görüşme aralığı hedefi", SartTuru.Tamsayi, "gün", 14, 365, 1),
            new("GnoUyariSiniri", "GNO uyarı sınırı", SartTuru.Ondalik, Gno, 2.00m, 4.00m, 0.05m),
        ]),
        new("iskur-otomasyonu", "İŞKUR Otomasyonu", "IskurSartlari",
        [
            new("AylikEnFazlaDevamSaati", "Aylık en fazla devam saati", SartTuru.Tamsayi, "saat", 0, 0, 0,
                BolumeGoreMi: false, SabitGerekce: "Aylık saat sınırını İŞKUR programı belirler; bölüme göre değişmez."),
            new("DevamsizlikUyariEsigi", "Devamsızlık uyarı eşiği (devam oranı)", SartTuru.Oran, "%", 50, 100, 5),
        ]),
        new("mudek-otomasyonu", "MÜDEK Otomasyonu", "MudekSartlari",
        [
            new("DersCiktisiBasariEsigi", "Ders çıktısı başarı eşiği", SartTuru.Oran, "%", 40, 90, 5),
            new("ProgramCiktisiHedefOrani", "Program çıktısı hedef oranı", SartTuru.Oran, "%", 50, 95, 5),
        ]),
        new("sinav-analizi-otomasyonu", "Sınav Başarısı Analizi Otomasyonu", "SinavSartlari",
        [
            new("GecmeNotu", "Geçme notu", SartTuru.Harf, "harf notu", 0, 0, 0,
                BolumeGoreMi: false, SabitGerekce: "Geçme notu üniversite genelinde yönetmelikle sabittir."),
            new("BasariHedefiOrani", "Başarı hedefi (geçme oranı)", SartTuru.Oran, "%", 50, 95, 5),
        ]),
    ];

    public static UygulamaSartlari? Bul(string? uygulama) =>
        Tumu.FirstOrDefault(u => string.Equals(u.UygulamaKimligi, uygulama, StringComparison.Ordinal));

    public static SartTanimi? BulSart(string? uygulama, string? anahtar) =>
        Bul(uygulama)?.Sartlar.FirstOrDefault(s => string.Equals(s.Anahtar, anahtar, StringComparison.Ordinal));

    /// <summary>
    /// Kullanıcının girdiği metni doğrular (tür, alt/üst sınır, adım) ve saklanacak değişmez biçimi verir. Ondalık
    /// girdide virgül de kabul edilir; Oran girdisi yüzde puanıdır ("65" → "0.65"). Hata iletisi kullanıcıya gösterilir.
    /// </summary>
    public static SartSonucu Dogrula(SartTanimi sart, string? girdi)
    {
        if (!sart.Degistirilebilir)
        {
            return SartSonucu.Ret("Bu şart bölüme göre değiştirilemez.");
        }

        var metin = (girdi ?? string.Empty).Trim().Replace(',', '.');
        if (!decimal.TryParse(metin, NumberStyles.AllowDecimalPoint | NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var sayi))
        {
            return SartSonucu.Ret($"{sart.Etiket}: sayı girmelisin.");
        }

        if (sart.Tur == SartTuru.Tamsayi && sayi != decimal.Truncate(sayi))
        {
            return SartSonucu.Ret($"{sart.Etiket}: tam sayı girmelisin.");
        }

        if (sayi < sart.Alt || sayi > sart.Ust)
        {
            return SartSonucu.Ret($"{sart.Etiket}: {Goster(sart.Tur, sart.Alt)} ile {Goster(sart.Tur, sart.Ust)} arasında olmalı.");
        }

        if ((sayi - sart.Alt) % sart.Adim != 0)
        {
            return SartSonucu.Ret($"{sart.Etiket}: {Goster(sart.Tur, sart.Alt)}'dan başlayarak {Goster(sart.Tur, sart.Adim)} adımlarla girilmeli.");
        }

        return SartSonucu.Tamam(Sakla(sart.Tur, sayi));
    }

    /// <summary>Saklanan değişmez metin ("0.65", "3.05", "240") → ekranda düzenlenen metin (yüzde puanı, virgüllü).</summary>
    public static string Duzenle(SartTanimi sart, string saklanan) =>
        Cozumle(sart, saklanan) is { } d ? Goster(sart.Tur, sart.Tur == SartTuru.Oran ? d * 100 : d, birimsiz: true) : saklanan;

    /// <summary>Saklanan değer geçerli mi (katalog sınırları içinde ve adıma uyuyor mu)? Otomasyon ve sunucu aynı kuralı uygular.</summary>
    public static bool SaklananGecerli(SartTanimi sart, string? saklanan, out string? normal)
    {
        normal = null;
        if (!sart.Degistirilebilir || saklanan is null || Cozumle(sart, saklanan) is not { } d)
        {
            return false;
        }

        var girdi = (sart.Tur == SartTuru.Oran ? d * 100 : d).ToString(CultureInfo.InvariantCulture);
        var sonuc = Dogrula(sart, girdi);
        normal = sonuc.Deger;
        return sonuc.Gecerli;
    }

    /// <summary>Saklanan değişmez metni sayıya çevirir; Oran'da 0-1 oranı, diğerlerinde değerin kendisi.</summary>
    public static decimal? Cozumle(SartTanimi sart, string? saklanan) =>
        sart.Tur != SartTuru.Harf
        && decimal.TryParse(saklanan, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var d) ? d : null;

    /// <summary>Ekranda gösterim: birimiyle ("%65", "3,05 GNO" yerine "3,05", "240 AKTS"). Harf değerler olduğu gibi.</summary>
    public static string Goster(SartTanimi sart, string? saklanan)
    {
        if (saklanan is null)
        {
            return "—";
        }

        if (sart.Tur == SartTuru.Harf || Cozumle(sart, saklanan) is not { } d)
        {
            return saklanan;
        }

        return sart.Tur == SartTuru.Oran
            ? "%" + Goster(sart.Tur, d * 100, birimsiz: true)
            : sart.Tur == SartTuru.Ondalik ? Goster(sart.Tur, d, birimsiz: true) : $"{Goster(sart.Tur, d, birimsiz: true)} {sart.Birim}";
    }

    private static string Goster(SartTuru tur, decimal deger, bool birimsiz = false) =>
        tur is SartTuru.Ondalik ? deger.ToString("0.00", CultureInfo.GetCultureInfo("tr-TR"))
        : deger.ToString("0.##", CultureInfo.GetCultureInfo("tr-TR"));

    private static string Sakla(SartTuru tur, decimal girilen) => tur switch
    {
        SartTuru.Oran => (girilen / 100).ToString("0.00##", CultureInfo.InvariantCulture),
        SartTuru.Ondalik => girilen.ToString("0.00", CultureInfo.InvariantCulture),
        _ => girilen.ToString("0", CultureInfo.InvariantCulture),
    };
}
