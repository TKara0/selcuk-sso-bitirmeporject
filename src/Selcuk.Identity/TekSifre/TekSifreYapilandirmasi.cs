namespace Selcuk.Identity.TekSifre;

/// <summary>
/// Açılışta okunmuş TekSifre uyum yapılandırması: ayarlar ve (varsa) doğrulanmış istemci dosyaları. Kapalı modda
/// <see cref="Etkin"/> false'tur ve hiçbir dosya okunmaz. Dosyalar Program.cs'te, hizmetler kurulmadan okunur; hatalı
/// dosya uygulamanın açılışını Türkçe, dosya ve alan adı veren bir iletiyle durdurur.
/// </summary>
public sealed class TekSifreYapilandirmasi
{
    public static TekSifreYapilandirmasi Kapali { get; } = new(TekSifreAyarlari.Kapali, []);

    public TekSifreYapilandirmasi(TekSifreAyarlari ayarlar, IReadOnlyList<TekSifreIstemciDosyasi> dosyalar)
    {
        Ayarlar = ayarlar;
        Dosyalar = dosyalar;
    }

    public TekSifreAyarlari Ayarlar { get; }

    public IReadOnlyList<TekSifreIstemciDosyasi> Dosyalar { get; }

    public bool Etkin => Ayarlar.Etkin;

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
                $"'{yinelenen.Key}' istemci kimliği birden çok dosyada var: {string.Join(", ", yinelenen.Select(d => d.Dosya))}");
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

        return new TekSifreYapilandirmasi(ayarlar, dosyalar);
    }
}
