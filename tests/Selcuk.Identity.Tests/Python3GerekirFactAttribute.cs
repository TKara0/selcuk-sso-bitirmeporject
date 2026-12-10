using System.Diagnostics;

namespace Selcuk.Identity.Tests;

/// <summary>
/// Python 3 isteyen test (start.py'yi çalıştıran StartPy testi). Python 3 bulunamazsa test kırmızıya düşmez, anlaşılır
/// bir nedenle atlanır. Python varken davranış <see cref="FactAttribute"/> ile aynıdır. Denetim keşifte bir kez yapılır:
/// komut "--version" ile çalıştırılır ve çıktı "Python 3" ile başlamalıdır (Windows'taki Microsoft Store takma adı
/// başlar ama Python değildir; o da "bulunamadı" sayılır). Ağa çıkmaz.
/// </summary>
public sealed class Python3GerekirFactAttribute : FactAttribute
{
    public const string AtlamaNedeni = "Python 3 bulunamadı; start.py testleri atlandı";

    public const string VarsayilanKomut = "python";

    private static readonly Lazy<bool> VarsayilanVar = new(() => Python3Var(VarsayilanKomut));

    /// <param name="komut">Python komutu; testler var olmayan bir komutla atlamayı doğrular.</param>
    public Python3GerekirFactAttribute(string komut = VarsayilanKomut)
    {
        var var = komut == VarsayilanKomut ? VarsayilanVar.Value : Python3Var(komut);
        if (!var)
        {
            Skip = AtlamaNedeni;
        }
    }

    /// <summary>Komut çalışıyor ve "--version" çıktısı "Python 3" ile başlıyor mu.</summary>
    public static bool Python3Var(string komut)
    {
        try
        {
            var bilgi = new ProcessStartInfo(komut, ["--version"])
            {
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                CreateNoWindow = true,
            };
            using var islem = Process.Start(bilgi);
            if (islem is null)
            {
                return false;
            }

            var hataOkuma = islem.StandardError.ReadToEndAsync();
            var cikti = islem.StandardOutput.ReadToEnd() + hataOkuma.Result;
            if (!islem.WaitForExit(10_000))
            {
                islem.Kill(entireProcessTree: true);
                return false;
            }

            return islem.ExitCode == 0 && cikti.TrimStart().StartsWith("Python 3", StringComparison.Ordinal);
        }
        catch (Exception e) when (e is System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            return false;
        }
    }
}
