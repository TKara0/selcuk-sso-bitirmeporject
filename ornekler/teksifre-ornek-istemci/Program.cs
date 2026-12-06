using TekSifre.Client.AspNetCore;

// En küçük TekSifre istemcisi (standart mod): giriş, çıkış, oturum bilgisi ve back-channel logout uçlarını paket açar.
// İstemci sırrı appsettings'te değil user-secrets'tadır (indir.ps1 üretir): TekSifre:ClientSecret.
var builder = WebApplication.CreateBuilder(args);
builder.Services.AddTekSifre(builder.Configuration);
builder.Services.AddAuthorization();

var app = builder.Build();
app.UseTekSifre();
app.MapTekSifreEndpoints();   // /api/auth/login, /logout, /me, /backchannel-logout

app.MapGet("/", () => Results.Text("TekSifre örnek istemcisi. Giriş: /api/auth/login?returnUrl=%2Fapi%2Fauth%2Fme"));

app.Run();
