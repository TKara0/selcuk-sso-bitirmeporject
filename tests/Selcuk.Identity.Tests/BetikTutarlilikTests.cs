using System.Text.RegularExpressions;
using Selcuk.Identity.Data;

namespace Selcuk.Identity.Tests;

/// <summary>
/// R27: uygulamaları başlatan iki yardımcı betik (scripts/ekran-goruntuleri.mjs, scripts/olcum-calistir.ps1) migration'ı
/// dotnet-ef yerine kimlik sunucusunun --migration-uygula seçeneğiyle uygular, çıkış kodlarını (0, 4, 5) koddaki
/// sabitlerle aynı ele alır ve yalnızca kendi başlattığı süreçleri PID kaydından (run-all.ps1 -ArkaPlan +
/// durdur-hepsi.ps1) kapatır. Betikler çalıştırılmaz; metinleri okunur (ağ ve süreç yok).
/// </summary>
public sealed class BetikTutarlilikTests
{
    private static string DepoKoku()
    {
        for (var dizin = new DirectoryInfo(AppContext.BaseDirectory); dizin is not null; dizin = dizin.Parent)
        {
            if (File.Exists(Path.Combine(dizin.FullName, "SelcukSSO.sln")))
            {
                return dizin.FullName;
            }
        }

        throw new FileNotFoundException("Depo kökü (SelcukSSO.sln) bulunamadı.");
    }

    private static string Oku(string yol) => File.ReadAllText(Path.Combine(DepoKoku(), yol));

    [Fact]
    public void Ekran_goruntuleri_betigi_migration_uygula_secenegini_kullanir_ve_cikis_kodlarini_ayirir()
    {
        var js = Oku("scripts/ekran-goruntuleri.mjs");

        Assert.Contains($"'--', '{MigrasyonKomutlari.UygulaSecenegi}'", js);
        Assert.DoesNotContain("'database', 'update'", js);
        Assert.Matches($@"case {MigrasyonKomutlari.Tamam}:", js);
        Assert.Matches($@"case {MigrasyonKomutlari.BaglanilamadiKodu}:.*bağlanılamadı", js);
        Assert.Matches($@"case {MigrasyonKomutlari.UygulanamadiKodu}:.*uygulanamadı", js);
        // Migration, uygulamalar başlamadan önce uygulanır.
        Assert.True(js.IndexOf("migrationUygula(ORTAM)", StringComparison.Ordinal)
                    < js.IndexOf("'run-all.ps1'", StringComparison.Ordinal));
    }

    [Fact]
    public void Olcum_betigi_migration_uygula_secenegini_kullanir_ve_cikis_kodlarini_ayirir()
    {
        var ps = Oku("scripts/olcum-calistir.ps1");

        Assert.Contains($"-- {MigrasyonKomutlari.UygulaSecenegi}", ps);
        Assert.DoesNotContain("dotnet ef", ps);
        Assert.Matches($@"(?m)^\s*{MigrasyonKomutlari.Tamam} \{{ \}}", ps);
        Assert.Matches($@"\b{MigrasyonKomutlari.BaglanilamadiKodu} \{{\s*Write-Host '[^\n]*bağlanılamadı", ps);
        Assert.Matches($@"\b{MigrasyonKomutlari.UygulanamadiKodu} \{{\s*Write-Host '[^\n]*uygulanamadı", ps);
        Assert.True(ps.IndexOf(MigrasyonKomutlari.UygulaSecenegi, StringComparison.Ordinal)
                    < ps.IndexOf("'run-all.ps1'", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("scripts/ekran-goruntuleri.mjs")]
    [InlineData("scripts/olcum-calistir.ps1")]
    public void Betik_yalnizca_kendi_baslattigi_surecleri_PID_kaydindan_kapatir(string yol)
    {
        var metin = Oku(yol);

        // Uygulamalar PID kaydıyla başlar ve yalnızca o kayıttan kapatılır.
        Assert.Matches(@"'-TarayiciAcma',?\s*'-ArkaPlan'|-TarayiciAcma -ArkaPlan", metin);
        Assert.Contains("durdur-hepsi.ps1", metin);
        Assert.Contains("run-all.pids", metin);
        // Komut satırı eşleştirmesi (kapatma komutunun kendi powershell'ini de yakalıyordu) ve taskkill yok.
        Assert.DoesNotContain("taskkill", metin);
        Assert.DoesNotMatch(new Regex(@"CommandLine\s+-like"), metin);
        // Kapatma son finally içinde (hata olsa da) ve bitişte portlar denetlenir.
        var sonrasi = metin[metin.LastIndexOf("finally", StringComparison.Ordinal)..];
        Assert.Contains("durdur-hepsi.ps1", sonrasi);
        Assert.Matches("portDoluMu|Get-NetTCPConnection", sonrasi);
    }
}
