# Fakülte test API'si (dış servis, kullanım sözleşmesi)

`https://tf.selcuk.edu.tr/testapi` (belge: `/openapi.json`). Fakültenin yayımladığı, **kurgusal veri** döndüren test
servisi; API anahtarı yoktur. Bu belge projenin servisi **nasıl kullandığını** yazar; diğer dosyalardaki otomasyon
sözleşmelerinden farklı olarak bu API bize ait değildir.

Kurallar (`AGENTS.md` kural c): yalnızca Development; kimlik sunucusunun kurumsal girişi, Danışmanlık ve Mezuniyet
otomasyonları ile Demo OBİS anasayfası; API'ye yazma isteği yok (tek POST girişteki doğrulamadır); belgelenmiş örnek
dışında hesap denenmez; otomatik testler ağa çıkmaz.

## Ayarlar

| Uygulama | Ayar | Kapalı hali |
|---|---|---|
| Kimlik sunucusu | `KurumsalHesap:Mod=TestApi`, `ApiAdresi` | `Mod=Kapali` (appsettings.json) |
| Danışmanlık, Mezuniyet, Demo OBİS | `FakulteApi:Adres`, `ZamanAsimi` + `VeriKaynagi:Mod=Melez` | `Adres` boş, `Mod=Mock` (appsettings.json) |

`FakulteApi:Adres` Development dışında verilirse uygulama açılmaz.

## Uçlar

| Uç | İstemci yöntemi (`FakulteApiIstemcisi`) | Kimlik sunucusu | Uygulama ekranı |
|---|---|---|---|
| `POST /hesap/dogrula` | (yok) | Her kurumsal giriş; kurumsal 2FA kapatma ve kod yenileme | – |
| `GET /ogrenci/{ogrenci_no}` | `GetOgrenciAsync` | Öğrenci girişi (profil, öğrenim durumu) | Danışmanım; Mezuniyet durumum; OBİS Anasayfa |
| `GET /danisman/{sicil}/ogrenciler` | `GetDanismanOgrencileriAsync` | Akademisyen girişi (danışman mı) | Öğrenci listesi; Görüşme notları (öğrenci seçimi); Danışman atama |
| `GET /birimler` | `GetBirimlerAsync` | Personel girişi | Danışman atama (bölüm → birim kodu) |
| `GET /birim/{birimkod}/personel` | `GetBirimPersoneliAsync` | Personel girişi | Danışman atama (danışman adayları) |
| `GET /health`, `GET /openapi.json` | (yok; `start.py`) | – | – |

## Alan eşlemesi

| API alanı | Sistemde | Not |
|---|---|---|
| `ogrenci_no` | kullanıcı adı, `ogrenci_no` claim'i | 9 haneli |
| `sicil` | `sicil` claim'i; Melez Danışmanlık'ta danışman kimliği | `EkRoller` anahtarı da sicildir |
| `ad_soyad` | `AdSoyad` / öğrenci adı | Danışman adaylarında `unvan` + `ad_soyad` |
| `fakulte` | `Fakulte` | Aynen |
| `bolum`, `birim_adi` | `Bolum` | Sondaki " Bölümü" atılır (`Selcuk.FakulteKurallari`) |
| `unvan` | Kullanıcı türü; danışman adayı süzmesi | `FakulteKurallari.AkademikUnvanlar` |
| `sinif`, `gano`, `ogrenim_durumu` | Sınıf, GNO, öğrenim durumu | 1. sınıfta `gano` 0.00 "henüz yok" sayılır |
| `mezun_olabilir` | Mezuniyet uygunluğu | AKTS ve ders ayrıntısı API'de yok |
| `danisman`, `danisman_sicil` | Danışman adı ve kimliği | |

`ogrenim_durumu` değerleri (2026-12-03 verisi): Aktif, Mezuniyet Aşamasında, Pasif, Kayıt Dondurmuş.

## Hata davranışı (otomasyonlar ve OBİS)

İstemci hata fırlatmaz. `404` → "Kayıt yok."; yönlendirme, 5xx, diğer durum kodları, bozuk gövde, zaman aşımı veya
bağlantı hatası → "Fakülte verisine şu an ulaşılamıyor; örnek veri gösteriliyor." ve ekran Mock davranışına döner.
Başarılı yanıtlar ve 404 5 dakika bellekte tutulur; hatalar tutulmaz. İstek yalnızca yapılandırılmış sunucuya giden
GET'tir, yönlendirme izlenmez, adres ve gövde loglanmaz.
