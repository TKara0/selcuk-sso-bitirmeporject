using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;
using OpenIddict.Abstractions;
using OpenIddict.Server;
using Selcuk.Identity.Data;
using Selcuk.Identity.Denetim;
using Selcuk.Identity.TekSifre;

namespace Selcuk.Identity.Oidc;

/// <summary>
/// OpenID Connect Back-Channel Logout 1.0 göndericisi. Bir oturum (sid) kapandığında, o oturumda token
/// verilmiş her istemcinin backchannel_logout_uri adresine imzalı bir logout_token POST eder.
/// İmzalama, OpenIddict'in tokenları imzaladığı kimlik bilgisiyle yapılır.
/// </summary>
public sealed class BackChannelLogoutGonderici(
    ApplicationDbContext db,
    IOpenIddictApplicationManager applicationManager,
    IHttpClientFactory httpClientFactory,
    IOptionsMonitor<OpenIddictServerOptions> serverAyarlari,
    YayinlananIssuer issuer,
    DenetimKaydedici denetim,
    TimeProvider zaman,
    ILogger<BackChannelLogoutGonderici> logger)
{
    public const string HttpIstemciAdi = "backchannel-logout";
    public const string OlayAdi = "http://schemas.openid.net/event/backchannel-logout";
    private static readonly TimeSpan TokenOmru = TimeSpan.FromMinutes(2);

    public async Task OturumuKapatAsync(string sid, CancellationToken cancellationToken = default)
    {
        var kayitlar = await db.IstemciOturumlari
            .Where(o => o.Sid == sid && o.KapanmaZamani == null)
            .ToListAsync(cancellationToken);
        if (kayitlar.Count == 0)
        {
            return;
        }

        // Adresler sırayla okunur (DbContext eşzamanlı sorguya izin vermez); bildirimler paralel gönderilir.
        var bildirimler = new List<(IstemciOturumu Kayit, Uri Adres)>();
        foreach (var kayit in kayitlar)
        {
            if (await BackChannelAdresiAsync(kayit.ClientId, cancellationToken) is { } adres)
            {
                bildirimler.Add((kayit, adres));
            }
        }

        // Bir istemcinin hatası diğerlerini engellemez: her gönderim kendi hatasını yakalar.
        await Task.WhenAll(bildirimler.Select(b => BildirAsync(b.Kayit, b.Adres, cancellationToken)));

        var simdi = zaman.GetUtcNow();
        foreach (var kayit in kayitlar)
        {
            kayit.KapanmaZamani = simdi;
        }

        await db.SaveChangesAsync(cancellationToken);
    }

    /// <summary>
    /// Kullanıcının açık tüm oturumlarını (haricSid verilirse o oturum dışında) kapatır ve her birindeki istemcilere
    /// bildirim gönderir. Şifre sıfırlama ve şifre değiştirmede kullanılır.
    /// </summary>
    public async Task KullaniciOturumlariniKapatAsync(string kullaniciId, string? haricSid,
        CancellationToken cancellationToken = default)
    {
        var sidler = await db.IstemciOturumlari
            .Where(o => o.KullaniciId == kullaniciId && o.KapanmaZamani == null && o.Sid != haricSid)
            .Select(o => o.Sid)
            .Distinct()
            .ToListAsync(cancellationToken);

        foreach (var sid in sidler)
        {
            await OturumuKapatAsync(sid, cancellationToken);
        }
    }

    /// <summary>
    /// Kullanıcının yalnızca bir istemcideki açık oturumlarını kapatır: o istemcinin backchannel_logout_uri adresine
    /// her oturum (sid) için logout_token gider ve kayıt kapanır. Kimlik sunucusu oturumu ve başka istemcilerdeki
    /// oturumlar açık kalır. Kapatılan oturum sayısını döndürür.
    /// </summary>
    public async Task<int> KullaniciIstemciOturumlariniKapatAsync(string kullaniciId, string clientId,
        CancellationToken cancellationToken = default)
    {
        var kayitlar = await db.IstemciOturumlari
            .Where(o => o.KullaniciId == kullaniciId && o.ClientId == clientId && o.KapanmaZamani == null)
            .ToListAsync(cancellationToken);
        if (kayitlar.Count == 0)
        {
            return 0;
        }

        if (await BackChannelAdresiAsync(clientId, cancellationToken) is { } adres)
        {
            await Task.WhenAll(kayitlar.Select(k => BildirAsync(k, adres, cancellationToken)));
        }

        var simdi = zaman.GetUtcNow();
        foreach (var kayit in kayitlar)
        {
            kayit.KapanmaZamani = simdi;
        }

        await db.SaveChangesAsync(cancellationToken);
        return kayitlar.Count;
    }

    private async Task<Uri?> BackChannelAdresiAsync(string clientId, CancellationToken cancellationToken)
    {
        var uygulama = await applicationManager.FindByClientIdAsync(clientId, cancellationToken);
        if (uygulama is null)
        {
            return null;
        }

        var ozellikler = await applicationManager.GetPropertiesAsync(uygulama, cancellationToken);
        // https veya (yerel uygulamalar için, RFC 8252) http://127.0.0.1; başka http adresine gönderilmez.
        // TekSifre istemcisi (yalnızca uyum modunda kayıtlı): kayıt yalnızca yerel adresleri kabul ettiği için
        // http://localhost adresine de gönderilir (kitin örnek dosyaları böyle adres kullanır).
        var tekSifre = TekSifreBaslangici.TekSifreIstemcisi(ozellikler);
        return ozellikler.TryGetValue(Istemciler.BackChannelLogoutUriOzelligi, out var deger)
            && Uri.TryCreate(deger.GetString(), UriKind.Absolute, out var adres)
            && (adres.Scheme == Uri.UriSchemeHttps || Istemciler.HttpLoopbackMi(adres)
                || (tekSifre && TekSifreIstemciOkuyucu.YerelAdresMi(adres)))
                ? adres
                : null;
    }

    private async Task BildirAsync(IstemciOturumu kayit, Uri adres, CancellationToken cancellationToken)
    {
        try
        {
            using var icerik = new FormUrlEncodedContent([KeyValuePair.Create("logout_token", LogoutTokenOlustur(kayit))]);
            using var yanit = await httpClientFactory.CreateClient(HttpIstemciAdi)
                .PostAsync(adres, icerik, cancellationToken);

            if (yanit.IsSuccessStatusCode)
            {
                logger.LogInformation("Back-channel logout gönderildi: {ClientId}", kayit.ClientId);
                denetim.Ekle(DenetimOlayi.BackChannelLogoutGonderildi, DenetimSonucu.Basarili,
                    kayit.KullaniciId, kayit.ClientId);
            }
            else
            {
                logger.LogWarning("Back-channel logout {ClientId} istemcisinde başarısız: HTTP {Durum}",
                    kayit.ClientId, (int)yanit.StatusCode);
                denetim.Ekle(DenetimOlayi.BackChannelLogoutBasarisiz, DenetimSonucu.Basarisiz,
                    kayit.KullaniciId, kayit.ClientId, $"http={(int)yanit.StatusCode}");
            }
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
        {
            // Token içeriği loglanmaz; yalnızca istemci ve hata türü.
            logger.LogWarning("Back-channel logout {ClientId} istemcisine ulaşamadı: {Hata}",
                kayit.ClientId, ex.GetType().Name);
            denetim.Ekle(DenetimOlayi.BackChannelLogoutBasarisiz, DenetimSonucu.Basarisiz,
                kayit.KullaniciId, kayit.ClientId, $"hata={ex.GetType().Name}");
        }
    }

    private string LogoutTokenOlustur(IstemciOturumu kayit)
    {
        var ayarlar = serverAyarlari.CurrentValue;
        var simdi = zaman.GetUtcNow().UtcDateTime;

        return new JsonWebTokenHandler().CreateToken(new SecurityTokenDescriptor
        {
            TokenType = "logout+jwt",
            // Keşif belgesi ve id_token'larla aynı değer (uyum modunda yerel TekSifre'nin biçimi).
            Issuer = issuer.Deger,
            Audience = kayit.ClientId,
            IssuedAt = simdi,
            NotBefore = simdi,
            Expires = simdi + TokenOmru,
            SigningCredentials = ayarlar.SigningCredentials.First(),
            // nonce bilerek yok: spesifikasyon logout_token'da nonce'u yasaklar.
            Claims = new Dictionary<string, object>
            {
                [JwtRegisteredClaimNames.Jti] = Guid.NewGuid().ToString("N"),
                [JwtRegisteredClaimNames.Sub] = kayit.KullaniciId,
                [OidcKimlik.SidClaim] = kayit.Sid,
                ["events"] = new Dictionary<string, object> { [OlayAdi] = new Dictionary<string, object>() },
            },
        });
    }
}
