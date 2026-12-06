using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.EntityFrameworkCore;
using OpenIddict.Abstractions;
using OpenIddict.Server.AspNetCore;
using OpenIddict.Validation.AspNetCore;
using Selcuk.Identity.Data;
using Selcuk.Identity.Denetim;
using Selcuk.Sartlar;
using static OpenIddict.Abstractions.OpenIddictConstants;

namespace Selcuk.Identity.Oidc;

/// <summary>
/// Bölüm şart değerlerini otomasyonlara veren korumalı okuma ucu: GET /api/bolum-sartlari/{uygulama}?fakulte=&amp;bolum=.
/// Erişim: otomasyonun kendi client_credentials token'ı (kapsam bolum-ayarlari.oku, kullanıcı yok: sub = client_id).
/// Token'ın client_id'si yol'daki uygulama ile aynı olmalıdır; bir otomasyon başka bir otomasyonun değerini okuyamaz
/// (403 + denetim kaydı). Yalnızca başkanın bölüm için yazdığı (varsayılandan farklı) ve katalogda değiştirilebilir
/// olan değerler döner; varsayılan her otomasyonun kendi appsettings'indedir. Yanıt kişisel veri içermez.
/// </summary>
public static class BolumSartOkuma
{
    public const string Yol = "api/bolum-sartlari/{uygulama}";

    public static IEndpointRouteBuilder MapBolumSartOkuma(this IEndpointRouteBuilder app)
    {
        app.MapGet(Yol, OkuAsync).RequireAuthorization(new AuthorizeAttribute
        {
            AuthenticationSchemes = OpenIddictValidationAspNetCoreDefaults.AuthenticationScheme,
        });
        return app;
    }

    /// <summary>client_credentials: yalnızca bolum-ayarlari.oku kapsamı ve yalnızca kaydı olan istemci için.</summary>
    internal static async Task<IResult> MakineTokeniAsync(
        OpenIddictRequest request,
        IOpenIddictApplicationManager applicationManager,
        IOpenIddictScopeManager scopeManager,
        DenetimKaydedici denetim)
    {
        var clientId = request.ClientId;
        if (clientId is null || await applicationManager.FindByClientIdAsync(clientId) is null)
        {
            return OidcUcNoktalari.Reddet(Errors.InvalidClient, "İstemci bulunamadı.");
        }

        // Makine token'ı yalnızca şart değerlerini okumak içindir; başka kapsam (openid, <ad>.oku…) verilmez.
        var kapsamlar = request.GetScopes();
        if (kapsamlar.Length != 1 || kapsamlar[0] != Istemciler.BolumAyarlariOkuKapsami)
        {
            denetim.Ekle(DenetimOlayi.IstemciErisimiReddedildi, DenetimSonucu.Basarisiz, null, clientId, "uc=token-makine");
            return OidcUcNoktalari.Reddet(Errors.InvalidScope, $"Yalnızca '{Istemciler.BolumAyarlariOkuKapsami}' kapsamı istenebilir.");
        }

        var kimlik = new ClaimsIdentity(OpenIddictServerAspNetCoreDefaults.AuthenticationScheme, Claims.Name, Claims.Role);
        // sub = client_id: kullanıcı tokenı değil, makine tokenı (uç nokta bunu ister).
        kimlik.SetClaim(Claims.Subject, clientId);
        kimlik.SetScopes(kapsamlar);
        kimlik.SetResources(await scopeManager.ListResourcesAsync(kimlik.GetScopes()).ToListAsync());
        kimlik.SetDestinations(_ => [Destinations.AccessToken]);

        denetim.Ekle(DenetimOlayi.TokenVerildi, DenetimSonucu.Basarili, null, clientId, "grant_type=client_credentials");
        return Results.SignIn(new ClaimsPrincipal(kimlik), authenticationScheme: OpenIddictServerAspNetCoreDefaults.AuthenticationScheme);
    }

    private static async Task<IResult> OkuAsync(
        string uygulama, string? fakulte, string? bolum, HttpContext context, ApplicationDbContext db, DenetimKaydedici denetim)
    {
        var kullanici = context.User;
        var clientId = kullanici.GetClaim(Claims.ClientId) ?? kullanici.GetPresenters().FirstOrDefault();
        // Yalnızca makine token'ı (sub = client_id) ve yalnızca bolum-ayarlari.oku kapsamı; kullanıcı token'ı kabul edilmez.
        if (clientId is null || kullanici.GetClaim(Claims.Subject) != clientId || !kullanici.HasScope(Istemciler.BolumAyarlariOkuKapsami))
        {
            Reddedildi(denetim, clientId, "token");
            return Results.Forbid(Ozellikler(Errors.InsufficientScope), [OpenIddictValidationAspNetCoreDefaults.AuthenticationScheme]);
        }

        if (!string.Equals(clientId, uygulama, StringComparison.Ordinal))
        {
            Reddedildi(denetim, clientId, "baska-uygulama");
            return Results.Forbid(Ozellikler(Errors.InsufficientScope), [OpenIddictValidationAspNetCoreDefaults.AuthenticationScheme]);
        }

        if (SartKatalogu.Bul(uygulama) is not { DegistirilebilirVar: true } katalog)
        {
            return Results.NotFound();
        }

        if (string.IsNullOrWhiteSpace(fakulte) || string.IsNullOrWhiteSpace(bolum))
        {
            return Results.BadRequest(new { hata = "fakulte ve bolum gerekli" });
        }

        var satirlar = await db.BolumSartDegerleri.AsNoTracking()
            .Where(d => d.Uygulama == uygulama && d.Fakulte == fakulte && d.Bolum == bolum)
            .ToListAsync();
        // Veritabanı karşılaştırması harf duyarsız olabilir; bölüm ve fakülte birebir aynı olmalı.
        var degerler = satirlar
            .Where(d => d.Fakulte == fakulte && d.Bolum == bolum)
            .Where(d => SartKatalogu.BulSart(uygulama, d.Anahtar) is { Degistirilebilir: true } sart
                && SartKatalogu.SaklananGecerli(sart, d.Deger, out _))
            .ToDictionary(d => d.Anahtar, d => d.Deger, StringComparer.Ordinal);

        context.Response.Headers.CacheControl = "no-store";
        return Results.Ok(new { uygulama = katalog.UygulamaKimligi, fakulte, bolum, degerler });
    }

    private static void Reddedildi(DenetimKaydedici denetim, string? clientId, string neden) =>
        denetim.Ekle(DenetimOlayi.IstemciErisimiReddedildi, DenetimSonucu.Basarisiz, null, clientId, $"uc=bolum-sart-oku; neden={neden}");

    private static Microsoft.AspNetCore.Authentication.AuthenticationProperties Ozellikler(string hata) =>
        new(new Dictionary<string, string?>
        {
            [OpenIddictValidationAspNetCoreConstants.Properties.Error] = hata,
        });
}
