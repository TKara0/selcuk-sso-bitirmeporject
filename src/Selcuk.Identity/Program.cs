using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.CookiePolicy;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;
using OpenIddict.Server;
using Selcuk.Identity;
using Selcuk.Identity.Data;
using Selcuk.Identity.Denetim;
using Selcuk.Identity.Eposta;
using Selcuk.Identity.Hesap;
using Selcuk.Identity.Kurumsal;
using Selcuk.Identity.Oidc;
using Selcuk.Identity.TekSifre;
using Selcuk.Identity.Yonetim;
using static OpenIddict.Abstractions.OpenIddictConstants;

var builder = WebApplication.CreateBuilder(args);

// TekSifre uyum modu (varsayılan kapalı; yalnızca Development/Testing): ayarlar ve istemci dosyaları ilk kullanımda
// (yapılandırma kaynakları tamamlandıktan sonra, en geç uygulama kurulurken) okunur; hatalıysa uygulama açılmaz.
// Kapalıyken aşağıdaki hiçbir ek uygulanmaz.
var tekSifre = new Lazy<TekSifreYapilandirmasi>(
    () => TekSifreYapilandirmasi.Oku(builder.Configuration, builder.Environment, args));
builder.Services.AddSingleton(_ => tekSifre.Value);
builder.Services.AddSingleton<YayinlananIssuer>();

// Uyum modunda sunucu yerel TekSifre'nin yerine geçer: yalnızca TekSifreUyum:Adres'te (varsayılan http://localhost:5000,
// yalnızca loopback; TekSifreAyarlari doğrular) dinler. Koddan verilen uç, launchSettings/ASPNETCORE_URLS adreslerini
// (https://localhost:5001) geçersiz kılar. Mod kapalıyken Kestrel ayarına dokunulmaz.
builder.WebHost.ConfigureKestrel(kestrel =>
{
    if (tekSifre.Value.Etkin)
    {
        var adres = tekSifre.Value.Ayarlar.Adres;
        if (adres.Scheme == Uri.UriSchemeHttps)
        {
            kestrel.ListenLocalhost(adres.Port, uc => uc.UseHttps());
        }
        else
        {
            kestrel.ListenLocalhost(adres.Port);
        }
    }
});

// Çerezlerin Secure ilkesi: her zaman Secure; yalnızca uyum modunda (Development + loopback http) isteğe göre (http'de
// Secure çerez tarayıcıya geri gönderilmez).
CookieSecurePolicy CerezGuvenligi() => tekSifre.Value.Etkin ? CookieSecurePolicy.SameAsRequest : CookieSecurePolicy.Always;

builder.Services.AddDbContext<ApplicationDbContext>(options =>
{
    options.UseSqlServer(builder.Configuration.GetConnectionString("SelcukSSO"));
    options.UseOpenIddict();
});

builder.Services.AddIdentity<ApplicationUser, IdentityRole>(options =>
    {
        options.Password.RequiredLength = 10;
        options.Password.RequireUppercase = true;
        options.Password.RequireLowercase = true;
        options.Password.RequireDigit = true;
        options.Password.RequireNonAlphanumeric = false;

        options.Lockout.MaxFailedAccessAttempts = 5;
        options.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(15);
        options.Lockout.AllowedForNewUsers = true;

        options.User.RequireUniqueEmail = true;

        // Şifre sıfırlama token'ı ayrı sağlayıcıdan: 30 dakika geçerli, güvenlik damgasına bağlı (tek kullanımlık).
        options.Tokens.PasswordResetTokenProvider = SifreSifirlamaTokenSaglayici.Ad;
        // İki aşamalı doğrulama: Identity'nin TOTP (RFC 6238) sağlayıcısı, tekrar oynatma korumasıyla.
        options.Tokens.AuthenticatorTokenProvider = TokenOptions.DefaultAuthenticatorProvider;

        // Oturum çerezindeki claim adları OIDC adlarıyla aynı olsun.
        options.ClaimsIdentity.UserIdClaimType = Claims.Subject;
        options.ClaimsIdentity.UserNameClaimType = Claims.Name;
        options.ClaimsIdentity.RoleClaimType = Claims.Role;
        options.ClaimsIdentity.EmailClaimType = Claims.Email;
    })
    .AddEntityFrameworkStores<ApplicationDbContext>()
    // Kurtarma kodları düz metin değil, IPasswordHasher özetiyle saklanır.
    .AddUserStore<KurtarmaKoduOzetDeposu>()
    .AddTokenProvider<SifreSifirlamaTokenSaglayici>(SifreSifirlamaTokenSaglayici.Ad)
    .AddTokenProvider<TekKullanimlikTotpSaglayici>(TokenOptions.DefaultAuthenticatorProvider)
    .AddErrorDescriber<TurkceIdentityHatalari>();

builder.Services.AddOptions<IkiAdimAyarlari>().Configure<IConfiguration>(IkiAdimAyarlari.Oku);

// "Bu cihazı hatırla" çerezi (Identity TwoFactorRememberMe): IkiAdimCihazHatirlamaGun (varsayılan 30) gün.
builder.Services.AddOptions<CookieAuthenticationOptions>(IdentityConstants.TwoFactorRememberMeScheme)
    .Configure<IOptions<IkiAdimAyarlari>>((options, ikiAdim) =>
        options.ExpireTimeSpan = TimeSpan.FromDays(ikiAdim.Value.CihazHatirlamaGun));

// Kimlik sunucusu oturumu ve istemci çerezleri aynı süreyi kullanır (istemcide Kimlik:OturumSuresi).
var oturumSuresi = builder.Configuration.GetValue<TimeSpan?>("Oturum:Sure") ?? TimeSpan.FromHours(8);

builder.Services.ConfigureApplicationCookie(options =>
{
    options.Cookie.Name = "SelcukSSO.Oturum";
    options.Cookie.HttpOnly = true;
    options.Cookie.SecurePolicy = CerezGuvenligi();
    // Lax: istemci uygulamadan /connect/authorize'a yapılan yönlendirmede oturum çerezi gönderilebilsin.
    options.Cookie.SameSite = SameSiteMode.Lax;
    options.ExpireTimeSpan = oturumSuresi;
    options.SlidingExpiration = true;
    // TekSifre sözleşmesi: oturumsuz authorize isteği tam olarak /giris'e yönlenir (yalnızca uyum modunda).
    options.LoginPath = tekSifre.Value.Etkin ? "/giris" : "/Account/Login";
    options.LogoutPath = "/connect/logout";
    options.AccessDeniedPath = "/Account/AccessDenied";
    // Her oturuma bir oturum kimliği (sid) verilir; id_token'a ve Back-Channel Logout'a girer. Uyum modunda ayrıca
    // TekSifreUyum:RolAtamalari kullanıcıya uygulanır (kapalıyken hiçbir şey yapmaz).
    options.Events.OnSigningIn = async context =>
    {
        await OturumKimligi.OturumAcilirkenAsync(context);
        await TekSifreRolAtamalari.OturumAcilirkenAsync(context);
    };
    // Güvenlik damgası her istekte kontrol edilir: şifre değişince diğer oturumlar hemen kapanır.
    options.Events.OnValidatePrincipal = OturumDamgasi.DogrulaAsync;
});

builder.Services.Configure<SecurityStampValidatorOptions>(options =>
    options.OnRefreshingPrincipal = OturumKimligi.PrincipalYenilenirkenAsync);

builder.Services.TryAddSingleton(TimeProvider.System);
builder.Services.AddHttpClient(BackChannelLogoutGonderici.HttpIstemciAdi,
    client => client.Timeout = TimeSpan.FromSeconds(5));
builder.Services.AddScoped<BackChannelLogoutGonderici>();
builder.Services.AddScoped<IstemciErisimi>();
builder.Services.AddScoped<OturumKapatici>();
builder.Services.AddScoped<TokenIptali>();
builder.Services.AddScoped<YenilemeUstSiniri>();

// OpenIddict budaması: süresi dolmuş/iptal edilmiş token'lar ve yetim yetkilendirmeler TokenBudama:Aralik (1 gün) aralıkla.
builder.Services.AddSingleton<TokenBudamaHizmeti>();
builder.Services.AddHostedService(sp => sp.GetRequiredService<TokenBudamaHizmeti>());

// E-posta: Development'ta App_Data/eposta/ klasörüne .eml, diğer ortamlarda SMTP. Gönderim arka planda (kuyruk).
builder.Services.Configure<EpostaAyarlari>(builder.Configuration.GetSection(EpostaAyarlari.Bolum));
if (builder.Environment.IsDevelopment())
{
    builder.Services.AddSingleton<IEpostaGonderici, DosyaEpostaGonderici>();
}
else
{
    builder.Services.AddSingleton<IEpostaGonderici, SmtpEpostaGonderici>();
}

builder.Services.AddSingleton<EpostaKuyrugu>();
builder.Services.AddHostedService<EpostaGonderimHizmeti>();

builder.Services.AddScoped<SahteSifreDogrulayici>();
builder.Services.AddScoped<SifreDegisikligi>();
builder.Services.AddScoped<RolDegisikligiIslemi>();
builder.Services.AddScoped<IkiAdimIslemleri>();
builder.Services.AddHizSiniri(builder.Configuration, builder.Environment);

// Kurumsal hesapla giriş (KurumsalHesap): şifreyi fakülte test API'si doğrular. Varsayılan kapalı. İstemci yönlendirme
// izlemez, yalnızca yapılandırılmış sunucuya istek atabilir ve hiçbir istek/yanıt loglamaz.
builder.Services.AddSingleton(sp => KurumsalHesapAyarlari.Oku(sp.GetRequiredService<IConfiguration>(),
    sp.GetRequiredService<IHostEnvironment>()));
builder.Services.AddTransient<YalnizApiSunucusu>();
builder.Services.AddHttpClient(KurumsalApiIstemcisi.HttpIstemciAdi, (sp, client) =>
    {
        var ayarlar = sp.GetRequiredService<KurumsalHesapAyarlari>();
        client.BaseAddress = ayarlar.ApiAdresi;
        client.Timeout = ayarlar.ZamanAsimi;
        client.MaxResponseContentBufferSize = 1024 * 1024;
    })
    .ConfigurePrimaryHttpMessageHandler(() => new SocketsHttpHandler { AllowAutoRedirect = false, UseCookies = false })
    .AddHttpMessageHandler<YalnizApiSunucusu>()
    .RemoveAllLoggers();
builder.Services.AddScoped<KurumsalApiIstemcisi>();
builder.Services.AddScoped<KurumsalAyarKaynagi>();
builder.Services.AddScoped<KurumsalOturumAcici>();
builder.Services.AddScoped<KurumsalGiris>();

// Bölüm yönetimi (/Yonetim/Bolum): görev ve komisyon atama; "BolumBaskani" politikası her istekte güncel kaynağa bakar.
builder.Services.AddMemoryCache();
builder.Services.AddBolumYonetimi();
// Bölüm şart değerleri: varsayılanların aynası (SartVarsayilanlari), başkanın değiştirmesi ve otomasyonların okuma ucu.
builder.Services.AddSingleton<SartVarsayilanlari>();
builder.Services.AddScoped<BolumSartYonetimi>();

// Var olmayan kullanıcı adı ve kullanılmış TOTP kodları için anahtarlı özet (HMAC-SHA256). Anahtar Development dışında
// zorunludur; yoksa uygulama açılmaz (aşağıda, Build'den hemen sonra çözümlenir).
builder.Services.AddSingleton(sp => AnahtarliOzet.Olustur(sp.GetRequiredService<IConfiguration>(),
    sp.GetRequiredService<IHostEnvironment>(), sp.GetRequiredService<ILogger<AnahtarliOzet>>()));

// Denetim kaydı: sayfalar kuyruğa bırakır, arka plan hizmeti yazar; eski kayıtlar günde bir kez silinir (KVKK).
builder.Services.AddHttpContextAccessor();
builder.Services.AddSingleton<DenetimKaydedici>();
builder.Services.AddHostedService<DenetimYazmaHizmeti>();
builder.Services.AddSingleton<DenetimTemizlemeHizmeti>();
builder.Services.AddHostedService(sp => sp.GetRequiredService<DenetimTemizlemeHizmeti>());

// X-Forwarded-For ve X-Forwarded-Proto yalnızca GuvenilenProxyler listesindeki adreslerden kabul edilir (boşsa hiç).
builder.Services.AddOptions<ForwardedHeadersOptions>().Configure<IConfiguration>(GuvenilenProxyler.Yapilandir);

builder.Services.AddAntiforgery(options =>
{
    options.Cookie.Name = "SelcukSSO.Antiforgery";
    options.Cookie.HttpOnly = true;
    options.Cookie.SecurePolicy = CerezGuvenligi();
    options.Cookie.SameSite = SameSiteMode.Strict;
});

// Uygulamadaki tüm çerezler için alt sınır (Identity'nin dış giriş çerezleri dahil).
builder.Services.Configure<CookiePolicyOptions>(options =>
{
    options.Secure = CerezGuvenligi();
    options.HttpOnly = HttpOnlyPolicy.Always;
    options.MinimumSameSitePolicy = SameSiteMode.Lax;
});

builder.Services.AddHsts(options =>
{
    options.MaxAge = TimeSpan.FromDays(365);
    options.IncludeSubDomains = true;
});

builder.Services.AddOpenIddict()
    .AddCore(options => options.UseEntityFrameworkCore().UseDbContext<ApplicationDbContext>())
    .AddServer(options =>
    {
        var issuer = builder.Configuration["OpenIddict:Issuer"]
            ?? throw new InvalidOperationException("'OpenIddict:Issuer' ayarı tanımlı değil.");
        options.SetIssuer(new Uri(issuer));

        options.SetAuthorizationEndpointUris("connect/authorize")
               .SetTokenEndpointUris("connect/token")
               .SetUserInfoEndpointUris("connect/userinfo")
               .SetEndSessionEndpointUris("connect/logout")
               // RFC 7009: gizli istemciler çıkışta refresh token'larını iptal eder (OpenIddict işler, passthrough yok).
               .SetRevocationEndpointUris("connect/revoke");

        // Token ömürleri (Tokenlar bölümü). Access token kısa: JWT durumsuzdur, iptal edilse de süresi dolana kadar
        // kaynak sunucusunca kabul edilebilir. Refresh token kimlik sunucusu oturumuyla aynı süre (varsayılan 8 saat).
        options.SetAccessTokenLifetime(
            builder.Configuration.GetValue<TimeSpan?>("Tokenlar:AccessTokenSuresi") ?? TimeSpan.FromMinutes(15));
        options.SetRefreshTokenLifetime(
            builder.Configuration.GetValue<TimeSpan?>("Tokenlar:RefreshTokenSuresi") ?? oturumSuresi);
        // Kayan (rolling) refresh token OpenIddict'te varsayılan: her kullanımda yenisi verilir, eskisi "redeemed"
        // işaretlenir. Varsayılan 30 saniyelik tekrar kullanım payı kapatılır: kullanılmış bir refresh token hiçbir
        // zaman kabul edilmez; gelirse OpenIddict yetkilendirmenin tüm token'larını iptal eder (RefreshTokenTekrarDenetimi
        // denetim kaydını yazar). Eşzamanlı yenileme istemci tarafında tek uçuşla önlenir (Selcuk.Istemci.Ortak).
        // Kayan sürenin mutlak üst sınırı (Tokenlar:MutlakOturumSuresi, 12 saat) token uç noktasında: YenilemeUstSiniri.
        options.SetRefreshTokenReuseLeeway(null);
        options.AddEventHandler(RefreshTokenTekrarDenetimi.Descriptor);

        // Yalnızca Authorization Code (+ PKCE) ve Refresh Token. Implicit ve password grant kapalı.
        options.AllowAuthorizationCodeFlow()
               .AllowRefreshTokenFlow()
               // Yalnızca bölüm şart değerlerini okuyan makine token'ı (TokenAsync yalnızca bolum-ayarlari.oku verir; her
               // istemci için ayrıca grant izni gerekir: yalnızca bölüme göre şartı olan otomasyonlarda var).
               .AllowClientCredentialsFlow();
        options.RequireProofKeyForCodeExchange();
        // Yalnızca S256: "plain" yöntemi code_verifier'ı açıkta taşıdığı için kabul edilmez.
        options.Configure(server => server.CodeChallengeMethods.Remove(CodeChallengeMethods.Plain));

        options.RegisterScopes(Scopes.OpenId, Scopes.Profile, Scopes.Email, Scopes.Roles, Scopes.OfflineAccess,
            Istemciler.NotlarOkuKapsami, Istemciler.BolumAyarlariOkuKapsami, Istemciler.StajOkuKapsami, Istemciler.StajYazKapsami,
            Istemciler.IntibakOkuKapsami, Istemciler.IntibakYazKapsami, Istemciler.MezuniyetOkuKapsami,
            Istemciler.MezuniyetYazKapsami, Istemciler.CapYandalOkuKapsami, Istemciler.CapYandalYazKapsami,
            Istemciler.EtikKurulOkuKapsami, Istemciler.EtikKurulYazKapsami, Istemciler.BolumKurulOkuKapsami,
            Istemciler.BolumKurulYazKapsami, Istemciler.LisansProjeleriOkuKapsami, Istemciler.LisansProjeleriYazKapsami,
            Istemciler.DanismanlikOkuKapsami, Istemciler.DanismanlikYazKapsami, Istemciler.IskurOkuKapsami, Istemciler.IskurYazKapsami,
            Istemciler.MudekOkuKapsami, Istemciler.MudekYazKapsami, Istemciler.SinavAnaliziOkuKapsami, Istemciler.SinavAnaliziYazKapsami);
        options.RegisterClaims(Claims.Subject, Claims.Name, Claims.Email, Claims.Role,
            OidcKimlik.FakulteClaim, OidcKimlik.BolumClaim, OidcKimlik.SicilClaim, OidcKimlik.OgrenciNoClaim,
            OidcKimlik.PersonelEpostaClaim, OidcKimlik.SidClaim, Claims.AuthenticationMethodReference);

        // TekSifre uyum modu: "kurum" kapsamı ve TekSifre claim'leri (yalnızca TekSifre istemcilerine verilir). AddServer
        // gecikmesiz çalıştığı için mod, yapılandırma tamamlandıktan sonra çalışan Configure içinde okunur.
        options.Configure(server =>
        {
            if (!tekSifre.Value.Etkin)
            {
                return;
            }

            // Issuer yerel TekSifre'nin adresidir (OpenIddict:Issuer yerine). Yayınlanan biçim (sonda "/" yok)
            // TekSifreIssuerIsleyicileri'nde uygulanır.
            server.Issuer = tekSifre.Value.Ayarlar.Adres;
            server.Scopes.Add(TekSifreRolleri.KurumKapsami);
            foreach (var claim in new[]
            {
                TekSifreRolleri.GivenName, TekSifreRolleri.FamilyName, TekSifreRolleri.EmailVerified, TekSifreRolleri.UserType,
                TekSifreRolleri.Title, TekSifreRolleri.StudentNo, TekSifreRolleri.PersonnelNo, TekSifreRolleri.Department,
            })
            {
                server.Claims.Add(claim);
            }

            // form_post yanıtı OpenIddict'te satır içi betikle otomatik gönderilir; CSP (satır içi betik yok, gevşetilmez)
            // bunu engeller. Kit paketi de query kullanır; bu modda yalnızca query ve fragment kalır.
            server.ResponseModes.Remove(ResponseModes.FormPost);
        });

        // Uyum modunda yayınlanan issuer (keşif, imzalanan token'lar, yetkilendirme yanıtındaki iss) yerel TekSifre'nin
        // biçimindedir; mod kapalıyken işleyiciler hiçbir şeyi değiştirmez.
        options.AddEventHandler(TekSifreIssuerIsleyicileri.Kesif)
               .AddEventHandler(TekSifreIssuerIsleyicileri.Token)
               .AddEventHandler(TekSifreIssuerIsleyicileri.YetkilendirmeYaniti);

        // Tanı metinleri (TekSifre sözleşmesi, yalnızca uyum modunda): bilinmeyen istemci ve kayıtsız dönüş adresi ayrı,
        // okunur 400 yanıtı verir. Mod kapalıyken işleyici hiçbir şeyi değiştirmez.
        options.AddEventHandler<OpenIddictServerEvents.ApplyAuthorizationResponseContext>(handler =>
            handler.UseInlineHandler(context =>
            {
                if (!tekSifre.Value.Etkin)
                {
                    return default;
                }

                var aciklama = context.Response.ErrorDescription;
                if (context.Response.Error == Errors.InvalidClient
                    || (context.Response.Error == Errors.InvalidRequest
                        && aciklama?.Contains("'client_id' is invalid", StringComparison.Ordinal) == true))
                {
                    context.Response.ErrorDescription = "client_id gecersiz";
                }
                else if (context.Response.Error == Errors.InvalidRequest
                    && aciklama?.Contains("'redirect_uri' is not valid", StringComparison.Ordinal) == true)
                {
                    context.Response.ErrorDescription = "redirect_uri kayitli degil";
                }

                return default;
            }));

        // OIDC Back-Channel Logout 1.0 desteği discovery'de ilan edilir (gönderim: BackChannelLogoutGonderici).
        options.AddEventHandler<OpenIddictServerEvents.HandleConfigurationRequestContext>(handler =>
            handler.UseInlineHandler(context =>
            {
                context.Metadata["backchannel_logout_supported"] = true;
                context.Metadata["backchannel_logout_session_supported"] = true;
                return default;
            }));

        // OpenIddict http adresleri sunucu adına bakmadan kabul eder. http yalnızca 127.0.0.1 loopback'te (RFC 8252,
        // yerel uygulamalar) kabul edilir; istemci kaydında da denetlenir (Istemciler.AdresleriDogrula). Hata istemciye
        // yönlendirilmeden döner.
        options.AddEventHandler<OpenIddictServerEvents.ValidateAuthorizationRequestContext>(handler =>
            handler.UseInlineHandler(context =>
            {
                if (!HttpAdresiUygun(context.Request.RedirectUri))
                {
                    context.Reject(Errors.InvalidRequest, "redirect_uri https veya http://127.0.0.1 olmalıdır.");
                }

                return default;
            }));
        options.AddEventHandler<OpenIddictServerEvents.ValidateEndSessionRequestContext>(handler =>
            handler.UseInlineHandler(context =>
            {
                if (!HttpAdresiUygun(context.Request.PostLogoutRedirectUri))
                {
                    context.Reject(Errors.InvalidRequest, "post_logout_redirect_uri https veya http://127.0.0.1 olmalıdır.");
                }

                return default;
            }));

        // TekSifre uyum modunda kitin örnek dosyalarındaki http://localhost adresleri de kabul edilir (adres yine
        // istemci kaydında birebir eşleşmelidir; kayıt yalnızca yerel makine adreslerini içerir).
        bool HttpAdresiUygun(string? adres) =>
            !Uri.TryCreate(adres, UriKind.Absolute, out var uri)
            || uri.Scheme != Uri.UriSchemeHttp
            || Istemciler.HttpLoopbackMi(uri)
            || (tekSifre.Value.Etkin && uri.Host.Equals("localhost", StringComparison.OrdinalIgnoreCase));

        if (builder.Environment.IsDevelopment())
        {
            options.AddDevelopmentEncryptionCertificate()
                   .AddDevelopmentSigningCertificate();
        }
        else if (builder.Environment.IsEnvironment("Testing"))
        {
            options.AddEphemeralEncryptionKey()
                   .AddEphemeralSigningKey();
        }
        else
        {
            throw new InvalidOperationException(
                "Production imzalama/şifreleme sertifikaları henüz yapılandırılmadı (README > Yapılacaklar).");
        }

        // Access token'lar imzalı ama şifresiz JWT: içerikleri jwt.io vb. ile incelenebilir.
        options.DisableAccessTokenEncryption();

        options.UseAspNetCore()
               .EnableAuthorizationEndpointPassthrough()
               .EnableTokenEndpointPassthrough()
               .EnableUserInfoEndpointPassthrough()
               .EnableEndSessionEndpointPassthrough();
    })
    // Kaynak sunucusu tarafı: bölüm şart değerlerini okuma ucu (Oidc/BolumSartOkuma) kendi access token'larını doğrular.
    .AddValidation(options =>
    {
        options.UseLocalServer();
        options.UseAspNetCore();
    });

// OpenIddict https dışındaki istekleri reddeder (taşıma güvenliği şartı). Bu şart yalnızca uyum modunda kalkar: sunucu
// o zaman yalnızca loopback http adresinde (yerel TekSifre'nin adresi) dinler. Diğer bütün durumlarda şart sürer.
builder.Services.Configure<OpenIddict.Server.AspNetCore.OpenIddictServerAspNetCoreOptions>(options =>
{
    if (tekSifre.Value.Etkin && tekSifre.Value.Ayarlar.Adres.Scheme == Uri.UriSchemeHttp)
    {
        options.DisableTransportSecurityRequirement = true;
    }
});

builder.Services.AddRazorPages().AddRazorPagesOptions(options =>
{
    // TekSifre uyum modu kapalıyken /giris, /giris/dogrulama, /hesabim ve /cikis yoktur (404).
    if (!tekSifre.Value.Etkin)
    {
        options.Conventions.AddFolderRouteModelConvention("/Uyum", model => model.Selectors.Clear());
    }
});
builder.Services.AddHostedService<BaslangicVerisi>();
// BaslangicVerisi'nden sonra: roller ve kapsamlar hazırken TekSifre istemcilerini ve demo kullanıcıları ekler (kapalıysa boş).
builder.Services.AddHostedService<TekSifreBaslangici>();

var app = builder.Build();

// Migration denetimi (hiçbir hosted service başlamadan, web sunucusu açılmadan önce). Komut satırı seçenekleri işini
// yapıp çıkar (dotnet-ef gerekmez); normal açılışta yalnızca SQL Server'da bekleyen migration varsa dur.
// Test fabrikaları SQLite + EnsureCreated kullanır: migration geçmişi yoktur, denetim onlar için çalışmaz.
{
    var migrasyonSecenegi = MigrasyonKomutlari.Secenek(args);
    using var migrasyonKapsami = app.Services.CreateScope();
    var migrasyonKaynagi = new EfMigrasyonKaynagi(migrasyonKapsami.ServiceProvider.GetRequiredService<ApplicationDbContext>());
    if (migrasyonSecenegi is not null)
    {
        return await MigrasyonKomutlari.CalistirAsync(migrasyonSecenegi, migrasyonKaynagi, Console.Out);
    }

    if (MigrasyonKomutlari.Gerekli(migrasyonKapsami.ServiceProvider.GetRequiredService<ApplicationDbContext>()))
    {
        var migrasyonKodu = await MigrasyonKomutlari.AcilisDenetimiAsync(migrasyonKaynagi, Console.Error);
        if (migrasyonKodu != MigrasyonKomutlari.Tamam)
        {
            app.Logger.LogCritical("Açılış durduruldu: veritabanı migration denetimi başarısız (çıkış kodu {Kod}). Ayrıntı yukarıdaki mesajda.", migrasyonKodu);
            return migrasyonKodu;
        }
    }
}

if (tekSifre.Value.Etkin)
{
    app.Logger.LogWarning("TekSifre uyum modu AÇIK ({Dosya} istemci dosyası): yalnızca yerel geliştirme içindir.",
        tekSifre.Value.Dosyalar.Count);
}

// Fail fast: HMAC anahtarı eksik veya geçersizse ilk istekte değil, açılışta dur.
app.Services.GetRequiredService<AnahtarliOzet>();
// Kurumsal hesap ayarları da açılışta doğrulanır.
app.Services.GetRequiredService<KurumsalHesapAyarlari>();
// Bölüm şart değerlerinin varsayılan aynası da açılışta doğrulanır (eksik veya katalog sınırı dışıysa açılış durur).
app.Services.GetRequiredService<SartVarsayilanlari>();

// İlk sırada: istek sınırı ve denetim kaydı gerçek istemci IP'sini görsün.
app.UseForwardedHeaders();
app.UseGuvenlikBasliklari();

if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Hata");
    app.UseHsts();
}

// Uyum modunda sunucunun https ucu yoktur (yalnızca loopback http); yönlendirilecek bir adres olmadığı için atlanır.
if (!tekSifre.Value.Etkin)
{
    app.UseHttpsRedirection();
}

app.UseCookiePolicy();
app.UseStaticFiles();
app.UseRouting();
// Yalnızca Development + Olcum:HizSiniriGevset=true iken ölçüm hesaplarının giriş POST'ları sayılmaz (README > Ölçüm).
if (app.Services.GetRequiredService<OlcumGevsetmesi>().Etkin)
{
    app.Logger.LogWarning("Ölçüm modu: giriş sayfasının istek sınırı ölçüm hesapları (olcum.kullanici.*) için gevşetildi.");
}

app.UseOlcumGevsetmesi();
app.UseRateLimiter();
app.UseAuthentication();
app.UseAuthorization();

app.MapRazorPages();
app.MapOidcUcNoktalari();
app.MapBolumSartOkuma();

app.Run();
return 0;

public partial class Program;
