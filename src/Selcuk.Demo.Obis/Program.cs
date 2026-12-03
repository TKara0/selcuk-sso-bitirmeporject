using Selcuk.Demo.Obis.Data;
using Selcuk.Istemci.Ortak;
using Selcuk.Otomasyon.Ortak;

var builder = WebApplication.CreateBuilder(args);

// Cookie + OpenID Connect (code + PKCE), claim eşlemeleri ve Back-Channel Logout: Selcuk.Istemci.Ortak.
// Oturum bileti ve token'lar sunucu tarafında saklanır, çerezde yalnızca anahtar kalır (localhost'ta çerez birikimi,
// HTTP 431).
builder.Services.AddSelcukSSO(builder.Configuration, sso => sso.SunucuTarafliOturum = true);
builder.Services.AddRazorPages();
// Notlarım: notlar Demo API'den, oturumdaki access token ile (Authorization: Bearer) sunucu tarafında çekilir.
builder.Services.AddHttpClient(NotlarApiIstemcisi.Ad, client =>
{
    client.BaseAddress = new Uri(builder.Configuration["DemoApi:Adres"] ?? "https://localhost:5201/");
    client.Timeout = TimeSpan.FromSeconds(5);
});
builder.Services.AddScoped<NotlarApiIstemcisi>();
// Anasayfadaki öğrenci tablosu "Melez" modda kurumsal öğrenci için fakülte test API'sinden (FakulteApi:Adres) okur.
builder.Services.AddFakulteApi();
builder.Services.AddSingleton(sp => ObisVeriAyarlari.Oku(sp.GetRequiredService<IConfiguration>()));

var app = builder.Build();

// Geçersiz ayar açılışta durdurur.
app.Services.GetRequiredService<ObisVeriAyarlari>();
app.Services.GetRequiredService<FakulteApiAyarlari>();

app.UseSelcukGuvenlikBasliklari();

if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Hata");
    app.UseHsts();
}

app.UseHttpsRedirection();
app.UseStaticFiles();
app.UseRouting();
app.UseAuthentication();
app.UseAuthorization();

app.MapRazorPages();
app.MapSelcukBackChannelLogout();

app.Run();

public partial class Program;
