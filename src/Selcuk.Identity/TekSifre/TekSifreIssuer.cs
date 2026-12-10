using Microsoft.Extensions.Options;
using OpenIddict.Server;
using static OpenIddict.Abstractions.OpenIddictConstants;
using static OpenIddict.Server.OpenIddictServerEvents;

namespace Selcuk.Identity.TekSifre;

/// <summary>
/// Bu sunucunun yayınladığı issuer metni: keşif belgesi, imzalanan her token (id_token, access token, refresh token,
/// yetkilendirme kodu), yetkilendirme yanıtındaki <c>iss</c> parametresi (RFC 9207), Back-Channel Logout'un logout_token'ı
/// ve initiate_login'deki <c>iss</c> aynı değeri kullanır. Uyum modu kapalıyken OpenIddict'in değeridir
/// (<c>https://localhost:5001/</c>; hiçbir şey değişmez). Uyum modunda yerel TekSifre'deki biçimdir: kök adres, sonunda
/// "/" olmadan (<see cref="TekSifreAyarlari.Issuer"/>). OpenIddict kök issuer'ı daima "/" ile ürettiği için uyum modunda
/// aşağıdaki üç işleyici yayınlanan değeri değiştirir; gelen token'ların doğrulamasına dokunulmaz (OpenIddict kök issuer'da
/// iki biçimi de kendiliğinden kabul eder, RFC 3986 §6.2.3).
/// </summary>
public sealed class YayinlananIssuer(IOptionsMonitor<OpenIddictServerOptions> serverAyarlari, TekSifreYapilandirmasi tekSifre)
{
    public string Deger => Hesapla(serverAyarlari.CurrentValue, tekSifre);

    public static string Hesapla(OpenIddictServerOptions ayarlar, TekSifreYapilandirmasi tekSifre) =>
        tekSifre.Etkin ? tekSifre.Ayarlar.Issuer : ayarlar.Issuer!.AbsoluteUri;

    /// <summary>OpenIddict'in ürettiği değer bu sunucunun kök issuer'ıysa yerine yayınlanan değer; değilse olduğu gibi.</summary>
    internal static string? Degistir(string? uretilen, OpenIddictServerOptions ayarlar, TekSifreYapilandirmasi tekSifre) =>
        tekSifre.Etkin && ayarlar.Issuer is { } issuer && string.Equals(uretilen, issuer.AbsoluteUri, StringComparison.Ordinal)
            ? tekSifre.Ayarlar.Issuer
            : uretilen;
}

/// <summary>Uyum modunda yayınlanan issuer'ı uygulayan OpenIddict işleyicileri (kapalıyken hiçbir şey yapmazlar).</summary>
public static class TekSifreIssuerIsleyicileri
{
    /// <summary>Keşif belgesi: <c>Metadata</c>'ya yazılan değer standart alanlardan sonra uygulanır.</summary>
    public static OpenIddictServerHandlerDescriptor Kesif { get; } =
        OpenIddictServerHandlerDescriptor.CreateBuilder<HandleConfigurationRequestContext>()
            .UseSingletonHandler<KesifIsleyicisi>()
            .SetOrder(OpenIddictServerHandlers.Discovery.AttachIssuer.Descriptor.Order + 500)
            .SetType(OpenIddictServerHandlerType.Custom)
            .Build();

    /// <summary>
    /// İmzalanacak token: OpenIddict issuer'ı <c>AttachTokenMetadata</c>'da tanımlayıcıya yazar, sonraki adım
    /// (<c>GenerateIdentityModelToken</c>) imzalar; bu işleyici ikisinin arasında çalışır.
    /// </summary>
    public static OpenIddictServerHandlerDescriptor Token { get; } =
        OpenIddictServerHandlerDescriptor.CreateBuilder<GenerateTokenContext>()
            .UseSingletonHandler<TokenIsleyicisi>()
            .SetOrder(OpenIddictServerHandlers.Protection.AttachTokenMetadata.Descriptor.Order + 500)
            .SetType(OpenIddictServerHandlerType.Custom)
            .Build();

    /// <summary>Yetkilendirme yanıtındaki <c>iss</c> (RFC 9207): OpenIddict'in <c>AttachIssuer</c>'ından hemen sonra.</summary>
    public static OpenIddictServerHandlerDescriptor YetkilendirmeYaniti { get; } =
        OpenIddictServerHandlerDescriptor.CreateBuilder<ApplyAuthorizationResponseContext>()
            .UseSingletonHandler<YetkilendirmeYanitiIsleyicisi>()
            .SetOrder(OpenIddictServerHandlers.Authentication.AttachIssuer.Descriptor.Order + 500)
            .SetType(OpenIddictServerHandlerType.Custom)
            .Build();

    public sealed class KesifIsleyicisi(TekSifreYapilandirmasi tekSifre) : IOpenIddictServerHandler<HandleConfigurationRequestContext>
    {
        public ValueTask HandleAsync(HandleConfigurationRequestContext context)
        {
            if (tekSifre.Etkin)
            {
                context.Metadata[Metadata.Issuer] = tekSifre.Ayarlar.Issuer;
            }

            return default;
        }
    }

    public sealed class TokenIsleyicisi(TekSifreYapilandirmasi tekSifre) : IOpenIddictServerHandler<GenerateTokenContext>
    {
        public ValueTask HandleAsync(GenerateTokenContext context)
        {
            if (tekSifre.Etkin)
            {
                context.SecurityTokenDescriptor.Issuer =
                    YayinlananIssuer.Degistir(context.SecurityTokenDescriptor.Issuer, context.Options, tekSifre);
            }

            return default;
        }
    }

    public sealed class YetkilendirmeYanitiIsleyicisi(TekSifreYapilandirmasi tekSifre) : IOpenIddictServerHandler<ApplyAuthorizationResponseContext>
    {
        public ValueTask HandleAsync(ApplyAuthorizationResponseContext context)
        {
            if (tekSifre.Etkin && !string.IsNullOrEmpty(context.Response.Iss))
            {
                context.Response.Iss = YayinlananIssuer.Degistir(context.Response.Iss, context.Options, tekSifre);
            }

            return default;
        }
    }
}
