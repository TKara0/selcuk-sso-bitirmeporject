# Fakülte test API'si (dış servis, kullanım sözleşmesi)

`https://tf.selcuk.edu.tr/testapi` (belge: `/openapi.json`). Fakültenin yayımladığı, **kurgusal veri** döndüren test
servisi; API anahtarı yoktur. Bu belge projenin servisi **nasıl kullandığını** yazar; diğer dosyalardaki otomasyon
sözleşmelerinden farklı olarak bu API bize ait değildir.

Kurallar (`AGENTS.md` kural c): yalnızca Development; kimlik sunucusunun kurumsal girişi; Danışmanlık, Mezuniyet,
ÇAP-Yandal, Lisans Projeleri ve Bölüm Kurul Karar otomasyonları; Demo OBİS anasayfası; API'ye yazma isteği yok (tek POST girişteki doğrulamadır); belgelenmiş örnek
dışında hesap denenmez; otomatik testler ağa çıkmaz.

## Ayarlar

| Uygulama | Ayar | Kapalı hali |
|---|---|---|
| Kimlik sunucusu | `KurumsalHesap:Mod=TestApi`, `ApiAdresi` | `Mod=Kapali` (appsettings.json) |
| Danışmanlık, Mezuniyet, ÇAP-Yandal, Lisans Projeleri, Bölüm Kurul, Demo OBİS | `FakulteApi:Adres`, `ZamanAsimi` + `VeriKaynagi:Mod=Melez` | `Adres` boş, `Mod=Mock` (appsettings.json) |

`FakulteApi:Adres` Development dışında verilirse uygulama açılmaz.

## Uçlar

| Uç | İstemci yöntemi (`FakulteApiIstemcisi`) | Kimlik sunucusu | Uygulama ekranı |
|---|---|---|---|
| `POST /hesap/dogrula` | (yok) | Her kurumsal giriş; kurumsal 2FA kapatma ve kod yenileme | – |
| `GET /ogrenci/{ogrenci_no}` | `GetOgrenciAsync` | Öğrenci girişi (profil, öğrenim durumu) | Danışmanım; Mezuniyet durumum; ÇAP-Yandal başvuru, gelen başvurular, öğrenci takibi, başvuru onayı; OBİS Anasayfa |
| `GET /danisman/{sicil}/ogrenciler` | `GetDanismanOgrencileriAsync` | Akademisyen girişi (danışman mı) | Öğrenci listesi; Görüşme notları (öğrenci seçimi); Danışman atama; bölüm/fakülte öğrencileri (Mezuniyet listeleri, Lisans eşleştirme) |
| `GET /birimler` | `GetBirimlerAsync` | Personel girişi | Bölüm → birim kodu, fakülte → birimler |
| `GET /birim/{birimkod}/personel` | `GetBirimPersoneliAsync` | Personel girişi | Danışman adayları; Lisans eşleştirme hocaları; kurul üyeleri; bölüm öğrencilerinin danışmanları |
| `GET /health`, `GET /openapi.json` | (yok; `start.py`) | – | – |

## Bölüm ve fakülte öğrencileri

API'de "bölümün öğrencileri" ucu yoktur. `FakulteApiIstemcisi` yardımcıları: `GetBolumAkademikPersoneliAsync`,
`GetBolumOgrencileriAsync`, `GetFakulteOgrencileriAsync`. Bölüm adı `GET /birimler` ile birim koduna çevrilir, birimin
akademik personelinin her biri için danışmanlık listesi alınır, öğrenciler numaraya göre tekilleştirilir (danışman
bilgisiyle) ve istenen bölüme/fakülteye süzülür. İstekler sırayladır ve önbelleklidir; ilk ulaşılamayan istekte durulur.
**Danışmanı olmayan öğrenci bu yolla görülemez.**

## Ekran başına kaynak

| Ekran (rol) | API'den | Örnek veriden |
|---|---|---|
| Mezuniyet adayları (komisyon) | adaylar (`ogrenim_durumu` "Mezuniyet Aşamasında" veya `mezun_olabilir`), `gano`, uygunluk | AKTS, eksik ders, staj (kayıt yoksa "bilgi yok") |
| Dekanlığa gidecek liste (bölüm sekreteri) | aynı adaylardan mezun olabilir olanlar, `gano` | dönem, AKTS, gönderilenler |
| Gelen mezuniyet listeleri (fakülte sekreteri) | fakültedeki bütün bölümlerin mezun olabilir adayları, bölüm, `gano` | dönem, diploma hazırlığı |
| ÇAP-Yandal başvuru (öğrenci) | `gano` | başarı sırası (yoksa "bilgi yok"), programlar |
| ÇAP-Yandal gelen başvurular, başvuru onayı, öğrenci takibi | başvuranın `gano` ve `sinif` (API'de yoksa "örnek veri") | başvuru ve ilerleme kaydı |
| Lisans Projeleri eşleştirme (bölüm başkanı) | hocalar (akademik personel), `sinif` 4 öğrenciler | eşleşme (yoksa "eşleşmedi"), kontenjan şartı |
| Bölüm Kurul gündem, oylama, toplantı ve gündem | kurul üyeleri ve üye sayısı (akademik personel) | toplantı, karar, katılım, oranlar |

Danışmanlık, Mezuniyet durumum ve OBİS anasayfa: aşağıdaki alan eşlemesi ve README.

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
