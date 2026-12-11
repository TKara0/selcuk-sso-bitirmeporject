# Fakülte test API'si (dış servis, kullanım sözleşmesi)

`https://tf.selcuk.edu.tr/testapi` (belge: `/openapi.json`, sürüm **2.1.0**, 2026-12-11'de okundu). Fakültenin
yayımladığı, **kurgusal veri** döndüren test servisi; API anahtarı istemez (`/health`: `api_anahtari_gerekli=false`).
Bu belge servisin sözleşmesini ve projenin onu **nasıl kullandığını** kendi cümlelerimizle özetler; diğer dosyalardaki
otomasyon sözleşmelerinden farklı olarak bu API bize ait değildir. Kaynak her zaman servisin kendi `/openapi.json`'ıdır.

Kurallar (`AGENTS.md` kural c): yalnızca Development; kimlik sunucusunun kurumsal girişi; Danışmanlık, Mezuniyet,
ÇAP-Yandal, Lisans Projeleri ve Bölüm Kurul Karar otomasyonları; Demo OBİS anasayfası; API'ye yazma isteği yok (tek POST
girişteki doğrulamadır); belgelenmiş örnek dışında hesap denenmez; otomatik testler ağa çıkmaz.

> **Canlı API'de şifre doğrulama yoktur.** `POST /hesap/dogrula` yalnızca bu test servisinde bulunur. Canlı fakülte
> API'si (`https://tf.selcuk.edu.tr/api`) kurumsal şifreyi doğrulamaz; bu yüzden kurumsal hesapla giriş üretimde bu
> yolla yapılamaz (üretimde bir kimlik federasyonu, ör. üniversitenin kendi IdP'si, gerekir). Proje canlı API'ye istek
> atmaz.

## Ayarlar

| Uygulama | Ayar | Kapalı hali |
|---|---|---|
| Kimlik sunucusu | `KurumsalHesap:Mod=TestApi`, `ApiAdresi`, `OgrenciGirisi` | `Mod=Kapali`, `OgrenciGirisi=false` (appsettings.json) |
| Danışmanlık, Mezuniyet, ÇAP-Yandal, Lisans Projeleri, Bölüm Kurul, Demo OBİS | `FakulteApi:Adres`, `ZamanAsimi` + `VeriKaynagi:Mod=Melez` | `Adres` boş, `Mod=Mock` (appsettings.json) |

Taban adres her uygulamada yapılandırmadandır. `FakulteApi:Adres` Development dışında verilirse uygulama açılmaz.

## Uçlar (sürüm 2.1.0)

| Uç | Parametre | Durum kodları | Yanıt |
|---|---|---|---|
| `GET /health` | – | 200 | `durum`, `surum`, `veri_yuklenme_zamani`, `kayit_sayilari` (bolum, danisman, ogrenci, hesap), `api_anahtari_gerekli`, `veri_hatasi` |
| `GET /ayarlar` | – | 200 | `son_guncelleme`, `bolumler[]` (aşağıda) |
| `GET /birim/{birimkod}/danismanlar` | `birimkod`: 1-10 rakam | 200; 404 birim tanımlı değil; 422 kalıba uymayan kod | `birimkod`, `bolum`, `fakulte`, `danisman_sayisi`, `danismanlar[]` |
| `GET /danisman/{eposta}` | e-posta (büyük/küçük harf duyarsız) | 200; 404 bu e-postayla danışman yok; 422 | `unvan_ad_soyad`, `eposta`, `ogrenci_sayisi`, `ogrenciler[]` (öğrencisi olmayan kayıtlı danışmanda boş dizi) |
| `GET /ogrenci/{ogrenci_no}` | 5-15 rakam | 200; 404 öğrenci yok; 422 | öğrenci ayrıntısı (aşağıda) |
| `POST /hesap/dogrula` | gövde `{eposta, sifre}` | 200 (sonuç gövdede); 422 gövde geçersiz | `eposta`, `dogrulandi` (bool) |

422 gövdesi FastAPI'nin doğrulama hatası biçimindedir (`detail[]`: `loc`, `msg`, `type`); 404 gövdesi `{detail}`.

**Bölüm ayarı** (`/ayarlar` içindeki her satır): `birimkod`, `bolum`, `fakulte`, `bolum_baskani` (unvanlı ad, boş
olabilir), `bolum_baskani_eposta` (boş olabilir), `son_guncelleme`. Ölçülen veride üç bölüm vardır (033001 Bilgisayar,
033002 Elektrik-Elektronik, 033003 Makine Mühendisliği); bölüm adlarında artık " Bölümü" eki yoktur.

**Birim danışmanı** (`danismanlar[]`): `unvan_ad_soyad`, `eposta` (boş olabilir), `ogrenci_sayisi`. Listede **yalnızca
danışmanlık öğrencisi olan öğretim elemanları** vardır; idari personel ve öğrencisi olmayan öğretim elemanı API'de
hiç görünmez.

**Öğrenci** (`/ogrenci` ve `ogrenciler[]`): `ogrenci_no`, `ad`, `soyad`, `cinsiyet`, `fakulte`, `birimkod` (boş
olabilir), `bolum`, `ogretim_turu`, `okul_turu`, `sinif`, `gano`, `akts`, `ogrenim_durumu`, `uyruk`. `/ogrenci`
ayrıca `danisman` (unvanlı ad) ve `danisman_eposta` verir (ikisi de boş olabilir).

`ogrenim_durumu` artık OBS değerleridir (ör. OKUYOR, AKTİF-BEKLEMELİ, KAYIT DONDURMA, ERASMUS(GİDEN), ÖĞRENCİLİK HAKKI
YOK). Kaldırılan alanlar: `ad_soyad`, `mezun_olabilir`, `sicil`, `danisman_sicil`, `unvan`, `birim_adi`.

## Eski uç → yeni uç

| Eski (2.0) | Yeni (2.1.0) | Not |
|---|---|---|
| `GET /birimler` | `GET /ayarlar` | Birim kodu, bölüm, fakülte; ek olarak bölüm başkanı ve e-postası |
| `GET /birim/{kod}/personel` | `GET /birim/{kod}/danismanlar` | Yalnızca danışmanlar; sicil ve ayrı `unvan` yok, `unvan_ad_soyad` + `eposta` |
| `GET /danisman/{sicil}/ogrenciler` | `GET /danisman/{eposta}` | Anahtar sicilden e-postaya geçti; 404 = danışman değil |
| `GET /ogrenci/{no}` | `GET /ogrenci/{no}` | `ad`/`soyad` ayrı; `akts`, `birimkod`, `danisman_eposta` vb. yeni; `mezun_olabilir`, `danisman_sicil` yok |
| `POST /hesap/dogrula` | `POST /hesap/dogrula` | Aynı |

## Projede kullanım

| Uç | `FakulteApiIstemcisi` (otomasyonlar, OBİS) | Kimlik sunucusu | Ekran |
|---|---|---|---|
| `POST /hesap/dogrula` | (yok) | Her kurumsal giriş; kurumsal 2FA kapatma ve kod yenileme | – |
| `GET /ayarlar` | `GetAyarlarAsync` (5 dk önbellek) | Personel girişi (bölüm, başkanlık); her istekte başkanlık denetimi; Bölüm yönetimi kişi listesi (`KurumsalAyarKaynagi`, 5 dk önbellek) | Bölüm/fakülte listelerinin ilk adımı |
| `GET /birim/{kod}/danismanlar` | `GetBirimDanismanlariAsync`, `GetBolumDanismanlariAsync` | Danışman personelin bölümü ve unvanı; Bölüm yönetimi kişi listesi | Danışman atama (adaylar), Lisans eşleştirme (hocalar), Bölüm Kurul üyeleri |
| `GET /danisman/{eposta}` | `GetDanismanAsync` | Danışman mı (404 → değil) | Öğrencilerim, Görüşme notları (öğrenci seçimi); bölüm/fakülte öğrencileri |
| `GET /ogrenci/{no}` | `GetOgrenciAsync` | Öğrenci girişi (kapalı, aşağıda) | Danışmanım; Mezuniyet durumum; ÇAP-Yandal başvuru ve listeleri; OBİS Anasayfa |
| `GET /health`, `GET /openapi.json` | (yok; `start.py` ön kontrolü) | – | – |

**Bölüm ve fakülte öğrencileri.** API'de "bölümün öğrencileri" ucu yoktur. `GetBolumOgrencileriAsync` ve
`GetFakulteOgrencileriAsync`: `/ayarlar`'dan bölümün birim kodu → `/birim/{kod}/danismanlar` → her danışman için
`/danisman/{eposta}`; öğrenciler numaraya göre tekilleştirilir (danışman adı ve e-postasıyla) ve istenen bölüme/fakülteye
süzülür. İstekler sırayladır ve önbelleklidir; ilk başarısız istekte durulur. **Danışmanı olmayan öğrenci bu yolla
görülemez.**

### Ekran başına kaynak

| Ekran (rol) | API'den (uç) | Örnek veriden |
|---|---|---|
| Danışmanlık: Öğrencilerim, Görüşme notları (danışman) | öğrenciler, sınıf, GNO, AKTS, öğrenim durumu (`/danisman/{eposta}`) | görüşme notları, talepler |
| Danışmanlık: Danışmanım (öğrenci) | sınıf, GNO, danışman adı (`/ogrenci/{no}`, `danisman_eposta`) | görüşme geçmişi |
| Danışmanlık: Danışman atama (bölüm başkanı) | adaylar ve bölüm öğrencileri (`/ayarlar` → `/birim/{kod}/danismanlar` → `/danisman/{eposta}`) | kontenjan şartı |
| Mezuniyet adayları (komisyon) | 4. sınıf ve üstü öğrenciler, AKTS, GANO (bölüm öğrencileri yolu); uygunluk = AKTS ≥ gereken ve GANO ≥ alt sınır (öğrencinin bölüm şartlarıyla) | eksik ders, staj (kayıt yoksa "bilgi yok") |
| Dekanlığa gidecek liste (bölüm sekreteri) | aynı adaylardan uygun olanlar | dönem, gönderilenler |
| Gelen mezuniyet listeleri (fakülte sekreteri) | fakültedeki bütün bölümlerin uygun adayları (fakülte öğrencileri yolu) | dönem, diploma hazırlığı |
| Mezuniyet durumum (öğrenci) | GANO, AKTS, hesaplanan uygunluk (`/ogrenci/{no}`) | zorunlu ders ayrıntısı |
| ÇAP-Yandal başvuru, gelen başvurular, başvuru onayı, öğrenci takibi | GANO ve sınıf (`/ogrenci/{no}`; yoksa "örnek veri") | başarı sırası, başvuru ve ilerleme kaydı |
| Lisans Projeleri eşleştirme (bölüm başkanı) | hocalar (bölüm danışmanları), 4. sınıf öğrenciler (bölüm öğrencileri yolu) | eşleşme, kontenjan şartı |
| Bölüm Kurul gündem, oylama, toplantılar | kurul üyeleri ve üye sayısı (bölüm danışmanları) | toplantı, karar, katılım, oranlar |
| OBİS Anasayfa (öğrenci) | numara, sınıf, danışman, GANO (`/ogrenci/{no}`) | diğer sekmeler |

Mezuniyet uygunluğu alanı API'den kalktığı için aday "4. sınıf ve üstü" olarak tanımlanır; bu bir **varsayımdır**
(lisans programı dört yıl). Kurul üyeleri ve Lisans hocaları "bölüm danışmanları"dır: öğrencisi olmayan öğretim elemanı
görünmez (ekranlarda notla belirtilir).

## Alan eşlemesi

| API alanı | Sistemde | Not |
|---|---|---|
| personel `eposta` (küçük harfe çevrilmiş) | personelin kimliği: `AspNetUserLogins` anahtarı, `personel_eposta` claim'i, `EkRoller` ve görev atamalarının anahtarı | Sicil kaldırıldı; eski `sicil` claim'leri silinmez, artık yazılmaz |
| `ogrenci_no` | kullanıcı adı, `ogrenci_no` claim'i | |
| `ad` + `soyad` | `AdSoyad` / öğrenci adı | |
| `unvan_ad_soyad`, `bolum_baskani` | unvan + ad soyad | Unvan `FakulteKurallari.UnvanAyir` ile ayrılır (bilinen akademik unvan önekleri) |
| `fakulte` | `Fakulte` | Aynen |
| `bolum` | `Bolum` | Eski " Bölümü" eki varsa atılır (`FakulteKurallari.BolumAdi`) |
| `bolum_baskani_eposta` | `bolum_baskani` rolü (o bölüm için) | `KurumsalHesap:EkRoller` ile birleşir |
| `sinif`, `gano`, `akts`, `ogrenim_durumu` | Sınıf, GNO, AKTS, öğrenim durumu | 1. sınıfta `gano` 0.00 "henüz yok" sayılır |
| `danisman`, `danisman_eposta` | Danışman adı ve e-postası | |

## Hata ayrımı

| Durum | Otomasyonlar ve OBİS (`FakulteApiIstemcisi`) | Kimlik sunucusu (`KurumsalApiIstemcisi`) |
|---|---|---|
| Sorgu ucunda 404 (`/ogrenci`, `/danisman`, `/birim`) | "Kayıt yok" (`FakulteDurumu.Yok`); bilgi notu yok | Kayıt yok: danışman değil / birim atlanır / öğrenci bulunamadı (genel giriş mesajı) |
| Ağ hatası, zaman aşımı, 5xx | "Fakülte verisine şu an ulaşılamıyor; örnek veri gösteriliyor." | "Kurumsal hesap doğrulama servisine şu an ulaşılamıyor…"; denetim `KurumsalServisHatasi` `tur=ulasilamiyor` |
| 422, yönlendirme, diğer kodlar, sorgu olmayan uçta 404, sözleşmeye uymayan gövde | Genel not "Fakülte verisi şu an kullanılamıyor; örnek veri gösteriliyor."; günlükte ayrı hata **"Fakülte API sözleşmesi uyuşmuyor"** | Genel mesaj "Üniversite hesabıyla giriş şu an tamamlanamadı…"; günlükte **"Fakülte API sözleşmesi uyuşmuyor: {neden}"**; denetim `tur=sozlesme-uyusmuyor` |

Kullanıcıya durum kodu, gövde veya şifre gösterilmez; günlükte yalnızca kısa neden kodu (`http-422`,
`beklenmeyen-yanit`) bulunur, adres ve gövde loglanmaz. Otomasyon istemcisinde başarılı yanıtlar ve 404 5 dakika
bellekte tutulur, hatalar tutulmaz. İstekler yalnızca yapılandırılmış sunucuya gider, yönlendirme izlenmez.

## Öğrenci e-postasıyla giriş

API belgesi öğrenci e-postasının öğrenci numarasına nasıl çevrileceğini **açıkça yazmıyor** (yalnızca örneklerde
`233301905@ogr.selcuk.edu.tr` ve `/ogrenci/233301905` yan yana geçiyor) ve `TEST_VERILERI.md` henüz yok. Kural tahmin
edilmediği için öğrenci kurumsal girişi `KurumsalHesap:OgrenciGirisi=false` ile kapalıdır: `@ogr.selcuk.edu.tr` ile
gelen giriş API'ye hiç gönderilmez, kullanıcı "Öğrenci e-postasıyla giriş şu an kapalı" mesajını görür.
