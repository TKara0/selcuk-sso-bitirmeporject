namespace Selcuk.Demo.Obis.Data;

/// <summary>
/// "VeriKaynagi:Mod": "Mock" (varsayılan; örnek veri) veya "Melez" (Anasayfa'daki öğrenci bilgileri kurumsal öğrenci
/// için fakülte API'sinden). Notlar bundan bağımsız olarak Demo API'dendir.
/// </summary>
public sealed record ObisVeriAyarlari(bool Melez)
{
    public static ObisVeriAyarlari Oku(IConfiguration configuration) => configuration["VeriKaynagi:Mod"] switch
    {
        null or "Mock" => new(false),
        "Melez" => new(true),
        var mod => throw new InvalidOperationException($"'VeriKaynagi:Mod' ayarı geçersiz ('{mod}'): \"Mock\" veya \"Melez\" olmalı."),
    };
}
