using Selcuk.Identity.Data;

namespace Selcuk.Identity.Denetim;

/// <summary>Güvenlik geçmişi sayfasında gösterilen Türkçe olay adları.</summary>
public static class DenetimOlaylari
{
    public static string Ad(DenetimOlayi olay, DenetimSonucu sonuc)
    {
        var basarili = sonuc == DenetimSonucu.Basarili;
        return olay switch
        {
            DenetimOlayi.GirisBasarili => "Giriş yapıldı",
            DenetimOlayi.GirisBasarisiz => "Başarısız giriş denemesi",
            DenetimOlayi.HesapKilitlendi => "Hesap geçici olarak kilitlendi",
            DenetimOlayi.IkiAdimBasarili => "İki aşamalı doğrulama başarılı",
            DenetimOlayi.IkiAdimBasarisiz => "Hatalı doğrulama kodu",
            DenetimOlayi.KurtarmaKoduKullanildi => "Kurtarma kodu kullanıldı",
            DenetimOlayi.IkiAdimKoduTekrarKullanildi => "2FA kodu tekrar kullanıldı",
            DenetimOlayi.IkiAdimKurulumuBaslatildi => "İki aşamalı doğrulama kurulumu başlatıldı (yeni anahtar)",
            DenetimOlayi.EkDogrulama => basarili
                ? "Uygulama için ek doğrulama yapıldı (iki aşamalı)" : "Ek doğrulama başarısız (hatalı kod)",
            DenetimOlayi.IkiAdimAcildi => basarili
                ? "İki aşamalı doğrulama açıldı" : "İki aşamalı doğrulama açılamadı (hatalı kod)",
            DenetimOlayi.IkiAdimKapatildi => basarili
                ? "İki aşamalı doğrulama kapatıldı" : "İki aşamalı doğrulamayı kapatma reddedildi",
            DenetimOlayi.KurtarmaKodlariYenilendi => basarili
                ? "Kurtarma kodları yenilendi" : "Kurtarma kodlarını yenileme reddedildi",
            DenetimOlayi.Cikis => "Çıkış yapıldı",
            DenetimOlayi.SifreSifirlamaIstendi => "Şifre sıfırlama bağlantısı istendi",
            DenetimOlayi.SifreSifirlandi => basarili ? "Şifre sıfırlandı" : "Geçersiz şifre sıfırlama bağlantısı",
            DenetimOlayi.SifreDegisti => basarili ? "Şifre değiştirildi" : "Şifre değiştirme reddedildi",
            DenetimOlayi.OnayVerildi => "Uygulamaya erişim izni verildi",
            DenetimOlayi.OnayReddedildi => "Uygulamaya erişim izni reddedildi",
            DenetimOlayi.TokenVerildi => "Uygulamaya giriş yapıldı",
            DenetimOlayi.IstemciErisimiReddedildi => "İstemciye erişim reddedildi",
            DenetimOlayi.IstemciMfaGerekli => "Uygulama iki aşamalı doğrulama istedi",
            DenetimOlayi.RefreshTokenTekrarKullanildi => "Refresh token tekrar kullanıldı",
            DenetimOlayi.MutlakOturumSuresiDoldu => "Uygulama oturumunun en uzun süresi doldu",
            DenetimOlayi.BackChannelLogoutGonderildi => "Uygulamaya çıkış bildirimi gönderildi",
            DenetimOlayi.BackChannelLogoutBasarisiz => "Uygulamaya çıkış bildirimi ulaştırılamadı",
            DenetimOlayi.HizSiniriAsildi => "Çok fazla istek (geçici engel)",
            DenetimOlayi.RolDegisti => "Rollerin değişti; açık oturumların kapatıldı",
            DenetimOlayi.KurumsalGirisBasarili => "Kurumsal hesapla giriş yapıldı",
            DenetimOlayi.KurumsalGirisBasarisiz => "Başarısız kurumsal giriş denemesi",
            DenetimOlayi.KurumsalServisHatasi => "Kurumsal doğrulama servisine ulaşılamadı",
            DenetimOlayi.KurumsalGirisEngellendi => "Kurumsal giriş öğrenim durumu nedeniyle reddedildi",
            DenetimOlayi.BolumGorevAtandi => "Bölüm görevi atadın",
            DenetimOlayi.BolumGorevKaldirildi => "Bölüm görevi kaldırdın",
            DenetimOlayi.BolumYonetimReddedildi => "Bölüm yönetimi işlemi reddedildi",
            DenetimOlayi.BolumSartDegistirildi => "Bölüm şart değeri değiştirdin",
            DenetimOlayi.BolumSartVarsayilanaDondu => "Bölüm şart değerini varsayılana döndürdün",
            DenetimOlayi.BolumErisimKapatildi => "Bölüm için uygulama erişimini kapattın",
            DenetimOlayi.BolumErisimAcildi => "Bölüm için uygulama erişimini yeniden açtın",
            _ => olay.ToString(),
        };
    }
}
