using Selcuk.Demo.Obis.Pages;

namespace Selcuk.Demo.Obis.Tests;

/// <summary>Token İnceleme'de kurumsal kimlik claim'lerinin Türkçe açıklaması var.</summary>
public sealed class TokenKurumsalClaimTests
{
    [Theory]
    [InlineData("sicil", "sicil numarası")]
    [InlineData("ogrenci_no", "öğrenci numarası")]
    public void Kurumsal_claimlerin_aciklamasi_var(string ad, string beklenen)
    {
        var aciklama = TokenIncelemeModel.AciklamaBul(ad);

        Assert.NotEqual(TokenIncelemeModel.AciklamaYok, aciklama);
        Assert.Contains(beklenen, aciklama);
    }
}
