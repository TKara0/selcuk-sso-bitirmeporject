using System.Text.Json;
using System.Text.RegularExpressions;

namespace Selcuk.Identity.TekSifre;

/// <summary>Dosyadaki <c>istemci</c> bölümü (yalnızca bu sunucunun kullandığı alanlar).</summary>
public sealed record TekSifreIstemci(
    string ClientId, string Ad, string? Aciklama, string? Ikon, bool Gizli, string? Sir, Uri? AnaSayfa,
    IReadOnlyList<Uri> GirisDonusAdresleri, IReadOnlyList<Uri> CikisDonusAdresleri, Uri? BackChannelAdresi,
    IReadOnlyList<string> CorsKaynaklari, IReadOnlyList<string> Kapsamlar, IReadOnlyList<string> IzinliRoller);

public sealed record TekSifreYeniRol(string Kod, string Ad, string? Aciklama);

public sealed record TekSifreDemoKullanici(
    string KullaniciAdi, string Ad, string Soyad, string? Unvan, string? Eposta, string Tur,
    IReadOnlyList<string> Roller, string? Bolum, string? PersonelNo, string? OgrenciNo);

public sealed record TekSifreIstemciDosyasi(
    string Dosya, TekSifreIstemci Istemci, IReadOnlyList<TekSifreYeniRol> YeniRoller,
    IReadOnlyList<TekSifreDemoKullanici> DemoKullanicilar);

/// <summary>
/// <c>teksifre-istemci.json</c> okuyucusu ve doğrulayıcısı (kendi kodumuz; biçim kitin şemasından özetlendi, kitin
/// hiçbir dosyası kullanılmaz). Dosya yerel, güvenilir yapılandırmadır: yalnızca TekSifre uyum modunda ve yalnızca
/// komut satırı veya ayardaki yoldan okunur. Hata iletisi dosyayı ve alanı adlandırır. Dönüş ve çıkış adresleri
/// yalnızca yerel makineye (localhost, 127.0.0.1) gidebilir; <c>SistemYoneticisi</c> hiçbir uygulamanın izinli rolü
/// olamaz (uygulama erişimi vermez). Sırlar loglanmaz ve hata iletilerine yazılmaz.
/// </summary>
public static partial class TekSifreIstemciOkuyucu
{
    public const string SistemYoneticisi = "SistemYoneticisi";
    public static readonly IReadOnlyList<string> VarsayilanKapsamlar = ["openid", "profile", "email", "roles", "kurum"];
    private static readonly string[] KabulEdilenKapsamlar = ["openid", "profile", "email", "roles", "kurum", "offline_access"];
    private static readonly string[] Turler = ["Ogrenci", "AkademikPersonel", "IdariPersonel"];

    [GeneratedRegex("^[a-z0-9][a-z0-9-]{2,63}$")]
    private static partial Regex IstemciKimligiDeseni();

    [GeneratedRegex("^[A-Z][A-Za-z0-9]{2,49}$")]
    private static partial Regex RolKoduDeseni();

    [GeneratedRegex("^[a-z0-9._-]{3,50}$")]
    private static partial Regex KullaniciAdiDeseni();

    public static TekSifreIstemciDosyasi Oku(string dosya)
    {
        if (!File.Exists(dosya))
        {
            throw new InvalidOperationException($"TekSifre istemci dosyası bulunamadı: {dosya}");
        }

        JsonDocument belge;
        try
        {
            belge = JsonDocument.Parse(File.ReadAllText(dosya),
                new JsonDocumentOptions { AllowTrailingCommas = true, CommentHandling = JsonCommentHandling.Skip });
        }
        catch (JsonException ex)
        {
            throw new InvalidOperationException($"{dosya}: geçerli JSON değil ({ex.Message})");
        }

        using (belge)
        {
            return Coz(dosya, belge.RootElement);
        }
    }

    public static TekSifreIstemciDosyasi Coz(string dosya, JsonElement kok)
    {
        if (kok.ValueKind != JsonValueKind.Object)
        {
            throw Hata(dosya, "(kök)", "JSON nesnesi olmalı.");
        }

        if (!kok.TryGetProperty("istemci", out var ist) || ist.ValueKind != JsonValueKind.Object)
        {
            throw Hata(dosya, "istemci", "zorunlu alan eksik.");
        }

        var clientId = Metin(dosya, ist, "istemci.clientId", "clientId", zorunlu: true)!;
        if (!IstemciKimligiDeseni().IsMatch(clientId))
        {
            throw Hata(dosya, "istemci.clientId", "küçük harf, rakam ve tire olmalı, 3-64 karakter (ör. selcuk-sds).");
        }

        var ad = Metin(dosya, ist, "istemci.ad", "ad", zorunlu: true)!;
        if (ad.Length > 100)
        {
            throw Hata(dosya, "istemci.ad", "en fazla 100 karakter olabilir.");
        }

        var aciklama = Metin(dosya, ist, "istemci.aciklama", "aciklama");
        if (aciklama is { Length: > 500 })
        {
            throw Hata(dosya, "istemci.aciklama", "en fazla 500 karakter olabilir.");
        }

        var tur = Metin(dosya, ist, "istemci.tur", "tur", zorunlu: true)!;
        if (tur is not ("gizli" or "acik"))
        {
            throw Hata(dosya, "istemci.tur", "'gizli' veya 'acik' olmalı.");
        }

        var sir = Metin(dosya, ist, "istemci.sir", "sir");
        if (tur == "gizli" && (sir is null || sir.Length < 24))
        {
            throw Hata(dosya, "istemci.sir", "gizli istemcide en az 24 karakterlik yerel geliştirme sırrı gerekli.");
        }

        if (tur == "acik" && sir is not null)
        {
            throw Hata(dosya, "istemci.sir", "açık (sırsız) istemcide sır olamaz.");
        }

        var girisDonus = YerelAdresler(dosya, ist, "girisDonusAdresleri", zorunlu: true);
        var cikisDonus = YerelAdresler(dosya, ist, "cikisDonusAdresleri", zorunlu: false);
        var anaSayfa = YerelAdresler(dosya, ist, "anaSayfa", zorunlu: false, tek: true).FirstOrDefault();
        var backchannel = YerelAdresler(dosya, ist, "backchannelAdresi", zorunlu: false, tek: true).FirstOrDefault();

        var kapsamMetni = Metin(dosya, ist, "istemci.kapsamlar", "kapsamlar");
        var kapsamlar = kapsamMetni is null
            ? VarsayilanKapsamlar
            : kapsamMetni.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Distinct().ToArray();
        foreach (var kapsam in kapsamlar)
        {
            if (!KabulEdilenKapsamlar.Contains(kapsam, StringComparer.Ordinal))
            {
                throw Hata(dosya, "istemci.kapsamlar", $"'{kapsam}' kapsamı desteklenmiyor (openid profile email roles kurum offline_access).");
            }
        }

        if (!kapsamlar.Contains("openid"))
        {
            throw Hata(dosya, "istemci.kapsamlar", "'openid' kapsamı olmalı.");
        }

        var izinliRoller = RolListesi(dosya, ist, "istemci.izinliRoller", "izinliRoller", zorunlu: false, minimum: 0);
        if (izinliRoller.Contains(SistemYoneticisi, StringComparer.Ordinal))
        {
            throw Hata(dosya, "istemci.izinliRoller", $"'{SistemYoneticisi}' uygulama erişimi vermez; izinli rol olamaz.");
        }

        var cors = StringListesi(dosya, ist, "istemci.corsKaynaklari", "corsKaynaklari");

        var yeniRoller = new List<TekSifreYeniRol>();
        if (kok.TryGetProperty("yeniRoller", out var yr))
        {
            if (yr.ValueKind != JsonValueKind.Array)
            {
                throw Hata(dosya, "yeniRoller", "dizi olmalı.");
            }

            var sira = 0;
            foreach (var oge in yr.EnumerateArray())
            {
                var yol = $"yeniRoller[{sira++}]";
                if (oge.ValueKind != JsonValueKind.Object)
                {
                    throw Hata(dosya, yol, "nesne olmalı.");
                }

                var kod = Metin(dosya, oge, yol + ".kod", "kod", zorunlu: true)!;
                RolKodunuDogrula(dosya, yol + ".kod", kod);
                yeniRoller.Add(new TekSifreYeniRol(kod, Metin(dosya, oge, yol + ".ad", "ad", zorunlu: true)!,
                    Metin(dosya, oge, yol + ".aciklama", "aciklama")));
            }
        }

        var demolar = new List<TekSifreDemoKullanici>();
        if (kok.TryGetProperty("demoKullanicilar", out var dk))
        {
            if (dk.ValueKind != JsonValueKind.Array)
            {
                throw Hata(dosya, "demoKullanicilar", "dizi olmalı.");
            }

            var sira = 0;
            foreach (var oge in dk.EnumerateArray())
            {
                var yol = $"demoKullanicilar[{sira++}]";
                if (oge.ValueKind != JsonValueKind.Object)
                {
                    throw Hata(dosya, yol, "nesne olmalı.");
                }

                var kullaniciAdi = Metin(dosya, oge, yol + ".kullaniciAdi", "kullaniciAdi", zorunlu: true)!;
                if (!KullaniciAdiDeseni().IsMatch(kullaniciAdi))
                {
                    throw Hata(dosya, yol + ".kullaniciAdi", "küçük harf, rakam, nokta, alt çizgi veya tire; 3-50 karakter olmalı.");
                }

                var kullaniciTuru = Metin(dosya, oge, yol + ".tur", "tur", zorunlu: true)!;
                if (!Turler.Contains(kullaniciTuru, StringComparer.Ordinal))
                {
                    throw Hata(dosya, yol + ".tur", "Ogrenci, AkademikPersonel veya IdariPersonel olmalı.");
                }

                var roller = RolListesi(dosya, oge, yol + ".roller", "roller", zorunlu: true, minimum: 1);
                if (roller.Contains(SistemYoneticisi, StringComparer.Ordinal))
                {
                    throw Hata(dosya, yol + ".roller", $"'{SistemYoneticisi}' yalnızca yerleşik yonetici hesabına aittir.");
                }

                demolar.Add(new TekSifreDemoKullanici(kullaniciAdi,
                    Metin(dosya, oge, yol + ".ad", "ad", zorunlu: true)!,
                    Metin(dosya, oge, yol + ".soyad", "soyad", zorunlu: true)!,
                    Metin(dosya, oge, yol + ".unvan", "unvan"), Metin(dosya, oge, yol + ".eposta", "eposta"),
                    kullaniciTuru, roller, Metin(dosya, oge, yol + ".bolum", "bolum"),
                    Metin(dosya, oge, yol + ".personelNo", "personelNo"), Metin(dosya, oge, yol + ".ogrenciNo", "ogrenciNo")));
            }
        }

        return new TekSifreIstemciDosyasi(dosya,
            new TekSifreIstemci(clientId, ad, aciklama, Metin(dosya, ist, "istemci.ikon", "ikon"), tur == "gizli", sir,
                anaSayfa, girisDonus, cikisDonus, backchannel, cors, kapsamlar, izinliRoller),
            yeniRoller, demolar);
    }

    /// <summary>Adres yalnızca yerel makineye ait olabilir: http/https, localhost veya 127.0.0.1, parça (#) yok.</summary>
    public static bool YerelAdresMi(Uri adres) =>
        adres.IsAbsoluteUri && adres.Scheme is "http" or "https"
        && (adres.Host.Equals("localhost", StringComparison.OrdinalIgnoreCase) || adres.Host == "127.0.0.1")
        && string.IsNullOrEmpty(adres.Fragment) && string.IsNullOrEmpty(adres.UserInfo);

    public static bool RolKoduGecerliMi(string kod) => RolKoduDeseni().IsMatch(kod);

    private static void RolKodunuDogrula(string dosya, string alan, string kod)
    {
        if (!RolKoduDeseni().IsMatch(kod))
        {
            throw Hata(dosya, alan, "rol kodu büyük harfle başlamalı; harf ve rakamdan oluşmalı, 3-50 karakter, Türkçe karakter yok.");
        }
    }

    private static IReadOnlyList<string> RolListesi(string dosya, JsonElement nesne, string alan, string ad, bool zorunlu, int minimum)
    {
        var liste = StringListesi(dosya, nesne, alan, ad);
        if (zorunlu && !nesne.TryGetProperty(ad, out _))
        {
            throw Hata(dosya, alan, "zorunlu alan eksik.");
        }

        if (liste.Count < minimum)
        {
            throw Hata(dosya, alan, $"en az {minimum} rol olmalı.");
        }

        foreach (var rol in liste)
        {
            RolKodunuDogrula(dosya, alan, rol);
        }

        return liste;
    }

    private static List<string> StringListesi(string dosya, JsonElement nesne, string alan, string ad)
    {
        var sonuc = new List<string>();
        if (!nesne.TryGetProperty(ad, out var dizi) || dizi.ValueKind == JsonValueKind.Null)
        {
            return sonuc;
        }

        if (dizi.ValueKind != JsonValueKind.Array)
        {
            throw Hata(dosya, alan, "dizi olmalı.");
        }

        foreach (var oge in dizi.EnumerateArray())
        {
            if (oge.ValueKind != JsonValueKind.String || string.IsNullOrWhiteSpace(oge.GetString()))
            {
                throw Hata(dosya, alan, "yalnızca boş olmayan metinler içerebilir.");
            }

            sonuc.Add(oge.GetString()!.Trim());
        }

        return sonuc;
    }

    private static string? Metin(string dosya, JsonElement nesne, string alan, string ad, bool zorunlu = false)
    {
        if (!nesne.TryGetProperty(ad, out var deger) || deger.ValueKind == JsonValueKind.Null)
        {
            return zorunlu ? throw Hata(dosya, alan, "zorunlu alan eksik.") : null;
        }

        if (deger.ValueKind != JsonValueKind.String)
        {
            throw Hata(dosya, alan, "metin olmalı.");
        }

        var metin = deger.GetString()!.Trim();
        if (metin.Length == 0)
        {
            return zorunlu ? throw Hata(dosya, alan, "boş olamaz.") : null;
        }

        return metin;
    }

    private static List<Uri> YerelAdresler(string dosya, JsonElement ist, string ad, bool zorunlu, bool tek = false)
    {
        var alan = "istemci." + ad;
        var adresler = new List<Uri>();
        if (!ist.TryGetProperty(ad, out var deger) || deger.ValueKind == JsonValueKind.Null)
        {
            return zorunlu ? throw Hata(dosya, alan, "zorunlu alan eksik.") : adresler;
        }

        IEnumerable<JsonElement> ogeler;
        if (tek)
        {
            ogeler = [deger];
        }
        else if (deger.ValueKind == JsonValueKind.Array)
        {
            ogeler = deger.EnumerateArray().ToList();
        }
        else
        {
            throw Hata(dosya, alan, "dizi olmalı.");
        }

        foreach (var oge in ogeler)
        {
            if (oge.ValueKind != JsonValueKind.String || !Uri.TryCreate(oge.GetString(), UriKind.Absolute, out var adres))
            {
                throw Hata(dosya, alan, "geçerli bir adres olmalı.");
            }

            if (!YerelAdresMi(adres))
            {
                throw Hata(dosya, alan,
                    $"'{adres.GetLeftPart(UriPartial.Authority)}' kabul edilmez: adres yalnızca yerel makineye (localhost veya 127.0.0.1, http/https) ait olabilir.");
            }

            adresler.Add(adres);
        }

        if (zorunlu && adresler.Count == 0)
        {
            throw Hata(dosya, alan, "en az bir adres olmalı.");
        }

        return adresler;
    }

    private static InvalidOperationException Hata(string dosya, string alan, string neden) =>
        new($"{dosya}: '{alan}' {neden}");
}
