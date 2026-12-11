using Microsoft.AspNetCore.Mvc.RazorPages;
using Selcuk.Demo.Obis.Data;
using Selcuk.Istemci.Ortak;
using Selcuk.Otomasyon.Ortak;

namespace Selcuk.Demo.Obis.Pages;

/// <summary>
/// Anasayfa. Herkese açık karşılama (girişsiz); girişli öğrenci ve akademisyen için kimlik bilgileri id_token'daki
/// claim'lerden (name, preferred_username, fakulte, bolum, email) gelir; danışman ve sınıf örnek veridir. "Melez" modda
/// ogrenci_no claim'i olan (kurumsal) öğrencinin Öğrenci No, Sınıf, Danışman ve GANO'su fakülte API'sindendir.
/// </summary>
public class IndexModel(FakulteApiIstemcisi fakulteApi, FakulteApiAyarlari fakulteAyarlari, ObisVeriAyarlari veri) : PageModel
{
    /// <summary>Doluysa tablodaki öğrenci bilgileri fakülte API'sindendir.</summary>
    public FakulteOgrenci? FakulteKaydi { get; private set; }

    /// <summary>API istenip alınamadıysa gösterilecek bilgi notu.</summary>
    public string? FakulteNotu { get; private set; }

    public bool Melez => veri.Melez;

    public const string Yok = "—";

    public string AdSoyad => User.Identity?.Name ?? Yok;

    public string KullaniciAdi => Claim("preferred_username");

    public string Fakulte => Claim("fakulte");

    public string Bolum => Claim("bolum");

    public string Eposta => Claim("email");

    public bool Ogrenci => User.IsInRole(Roller.Ogrenci);

    public bool Akademisyen => User.IsInRole(Roller.Akademisyen);

    public OgrenciKaydi Kayit => OrnekOgrenciVerisi.Bul(User);

    private string Claim(string ad) => User.FindFirst(ad)?.Value is { Length: > 0 } deger ? deger : Yok;

    public async Task OnGetAsync()
    {
        if (!Melez || !fakulteAyarlari.Etkin || !Ogrenci || KurumsalKimlik.OgrenciNo(User) is not { } ogrenciNo)
        {
            return;
        }

        var sonuc = await fakulteApi.GetOgrenciAsync(ogrenciNo, HttpContext.RequestAborted);
        FakulteKaydi = sonuc.Veri;
        FakulteNotu = sonuc.Durum switch
        {
            FakulteDurumu.Ulasilamiyor => "Fakülte verisine şu an ulaşılamıyor; örnek veri gösteriliyor.",
            FakulteDurumu.SozlesmeUyusmuyor => "Fakülte verisi şu an kullanılamıyor; örnek veri gösteriliyor.",
            FakulteDurumu.Yok => "Kayıt yok.",
            _ => null,
        };
    }
}
