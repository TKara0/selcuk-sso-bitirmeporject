# API_ENDPOINTS

Kimlik sunucusu `https://localhost:5001` (geliştirme). Ayrıntı: README > Mimari özet / Token yaşam döngüsü;
otomasyon API sözleşmeleri (henüz uygulanmamış): [api-sozlesmeleri/](api-sozlesmeleri/).

## Kimlik sunucusu (OpenIddict)

| Uç nokta | Method | Amaç / kimlik doğrulama | Notlar |
|---|---|---|---|
| `/.well-known/openid-configuration` | GET | Discovery; herkese açık | `backchannel_logout_supported: true`; yalnızca `S256` |
| `/.well-known/jwks` | GET | İmza anahtarları; herkese açık | |
| `/connect/authorize` | GET | Giriş + onay; kullanıcı oturumu | `code_challenge` (S256) zorunlu; `prompt=login` "hesabı değiştir"; `error=access_denied` izinsiz kullanıcı |
| `/connect/token` | POST | `authorization_code`, `refresh_token`; gizli istemci secret, `tek-kapi` public | Refresh yalnızca `offline_access` (demo-obis, demo-yemekhane); hata `invalid_grant` (izin, `amr`, mutlak süre, kullanılmış refresh) |
| `/connect/userinfo` | GET/POST | Bearer access token | `profile`: name/fakulte/bolum, kurumsal hesapta `sicil` veya `ogrenci_no` (access token'da yok); `roles`: role |
| `/connect/logout` | GET/POST | End-session; `post_logout_redirect_uri` | Back-Channel Logout gönderir, o `sid` token'larını iptal eder |
| `/connect/revoke` | POST | RFC 7009; gizli istemci | Çıkışta refresh iptali |

Kapsamlar (`Program.cs` `RegisterScopes`): `openid profile email roles offline_access`; ayrıca `notlar.oku` (aud
`demo-api`), `<otomasyon>.oku/.yaz` (aud `<otomasyon>-api`; ör. `cap-yandal.*`, `etik-kurul.*`, `bolum-kurul.*`, `lisans-projeleri.*`, `danismanlik.*`, `iskur.*`, `mudek.*`, `sinav-analizi.*`). Hangi istemcinin hangi
kapsamı alabildiği `Data/Istemciler.cs`'te. Token ömürleri: access 15 dk, refresh 8 sa, mutlak 12 sa (`Tokenlar:*`).

### Kimlik sunucusu sayfaları (Razor)

`/` Uygulamalarım (kartlar istemci `grup` özelliğine göre h2 başlıklı gruplarda) · `/Account/Login` · `/Account/IkiAdim` · `/Account/EkDogrulama` · `/Account/SifremiUnuttum` ·
`/Account/SifreSifirla` · `/Account/Hesabim` · `/Account/SifreDegistir` · `/Account/IkiAdimDogrulama` ·
`/Account/GuvenlikGecmisi` · `/Account/AccessDenied` · `/Yonetim/Bolum` · `/Hata`. POST'lar antiforgery'lidir; giriş, 2FA, şifre
sayfaları IP + sayfa başına dakikada 10 POST (aşılırsa 429). Giriş alanı kullanıcı adı veya üniversite e-postası kabul
eder; e-posta yalnızca `KurumsalHesap:Mod=TestApi` iken kurumsal yola gider.

### TekSifre uyum modu uçları (R21; yalnızca `TekSifreUyum:Etkin=true`, Development)

Kapalıyken hepsi 404. Ayrıntı [teksifre-uyumu.md](teksifre-uyumu.md).

R24: bu modda sunucu yerel TekSifre'nin yerine yalnızca `TekSifreUyum:Adres`'te (varsayılan `http://localhost:5000`, yalnızca
loopback) dinler; discovery'deki `issuer` sonda `/` olmadan (`http://localhost:5000`). Uç adları bizimkidir ve discovery'den
okunur: `/connect/endsession` yerine `/connect/logout`, `/connect/revocation` yerine `/connect/revoke`, JWKS
`/.well-known/jwks`; introspection yok (kit kullanmaz). Mod kapalıyken https://localhost:5001 ve issuer `https://localhost:5001/`.

| Uç | Method | Amaç | Notlar |
|---|---|---|---|
| `/giris` | GET/POST | TekSifre giriş formu (`girisFormu`; `UserName`, `Password`, antiforgery) | Başarıda 3xx; mevcut `LoginModel` mantığı (kurumsal giriş, kilit, istek sınırı 10/dk, denetim); 2FA açıksa `/giris/dogrulama` |
| `/giris/dogrulama` | GET | 2FA ikinci adımına yönlendirme | Mevcut `/Account/IkiAdim`'e 302 |
| `/hesabim` | GET | Oturum açıkken 200 (Uygulamalarım içeriği + `/cikis` formu) | Oturumsuzken `/giris`'e 302; `no-store` |
| `/cikis` | POST | Oturumu kapatır, Back-Channel Logout gönderir, token'ları iptal eder | Antiforgery zorunlu (belirteçsiz 400); GET oturumu kapatmaz (`/hesabim`'e 302) |
| `/connect/authorize` | GET | Oturumsuzsa `/giris`; yetkisiz kullanıcıda 403 "erişim yok" sayfası | Bilinmeyen `client_id` → 400 "client_id gecersiz", kayıtsız `redirect_uri` → 400 "redirect_uri kayitli degil" |
| `/connect/logout` | GET | TekSifre istemcisinin geçerli `id_token_hint`'i ve aynı kullanıcıyla onaysız çıkış | Diğer isteklerde onay sayfası (form `cikisOnayFormu`) |

Ek kapsam `kurum`; TekSifre istemcilerine ek claim'ler: `given_name`, `family_name`, `email_verified`, `user_type`, `title`,
`student_no`, `personnel_no`, `department`; `role` JSON dizisi. `response_mode=form_post` ilan edilmez.

### Bölüm yönetimi (`/Yonetim/Bolum`)

Oturum + `BolumBaskani` politikası (her istekte: güncel başkanlık, dolu `Bolum`, en çok 15 dk `auth_time`). Başkan
değilse 403; doğrulama eskiyse girişe yönlendirme (POST tekrarlanmaz); bölüm boşsa GET bilgi ekranı, POST 403. POST'lar
antiforgery ve istek sınırı altındadır. Kurallar: [roller.md](roller.md#bölüm-yönetimi-başkanın-görev-ataması).

| İstek | Parametre | Yaptığı |
|---|---|---|
| GET | – | Bölümün kişi listesi ve son 20 değişiklik |
| GET | `kisi`, isteğe bağlı `kaldir` | Kişinin görevleri; `kaldir` verilirse onay adımı |
| POST `?handler=Ekle` | `kisi`, `rol` | Görev verir |
| POST `?handler=Kaldir` | `kisi`, `rol` | Görevi kaldırır |

`kisi`: `y:<kullanıcı id>` (yerel) veya `s:<sicil>` (kurumsal). İstekten bölüm alınmaz.

### Bölüm şart değerleri (R20)

**Ekran** `/Yonetim/Bolum/Sartlar` ("Şart değerleri" sekmesi): aynı politika ("BolumBaskani"), antiforgery ve istek sınırı
(`HassasForm`). Bölüm başkanın kendi kaydından gelir; formda bölüm alanı yoktur.

| İstek | Parametre | Yaptığı |
|---|---|---|
| GET | – | Otomasyon başına kart: etiket, birim, varsayılan, geçerli değer, kaynak ("Varsayılan"/"Bölüm"), sınır |
| POST `?handler=Kaydet` | `uygulama`, `anahtar`, `deger` | Değeri katalogla doğrular (tür, alt/üst sınır, adım) ve bölüm için yazar |
| POST `?handler=Varsayilan` | `uygulama`, `anahtar` | Bölüm değerini siler; varsayılana dönülür |

**Okuma ucu** (otomasyonlar için; herkese açık değil): `GET /api/bolum-sartlari/{uygulama}?fakulte=&bolum=`.

- Token: otomasyonun kendi `client_credentials` token'ı (`POST /connect/token`, `scope=bolum-ayarlari.oku`; yalnızca bu
  tek kapsam istenebilir). Makine token'ında kullanıcı yoktur: `sub` = `client_id`; kullanıcı token'ı kabul edilmez.
  Yalnızca `Istemciler.OtomasyonTanimi` ile kaydedilen ve kataloğunda değiştirilebilir şartı olan otomasyonlar bu
  grant'i ve kapsamı alır (Staj'ın değiştirilebilir şartı yoktur: grant da yoktur).
- `client_id` ↔ `{uygulama}` denetimi: başka uygulamanın değeri okunamaz (403 + `IstemciErisimiReddedildi`,
  `uc=bolum-sart-oku`, `neden=token|baska-uygulama`). Kapsamsız istek 401/403; uygulamanın değiştirilebilir şartı yoksa 404;
  `fakulte` veya `bolum` yoksa 400.
- Yanıt: `{ "degerler": { "<anahtar>": "<değer>" } }`; yalnızca o fakülte+bölüm için yazılmış, geçerli ve değiştirilebilir
  değerler (varsayılanlar otomasyonun appsettings'indedir). Kişisel veri yok; `Cache-Control: no-store`.

### Bölüm uygulama erişimi (R22)

**Ekran** `/Yonetim/Bolum/Erisim` ("Uygulama erişimi" sekmesi): aynı politika ("BolumBaskani"), antiforgery ve istek sınırı
(`HassasForm`). Fakülte ve bölüm başkanın kendi kaydından gelir; formda yalnızca uygulama kimliği ve rol vardır, ikisi de
sunucuda doğrulanır (11 otomasyondan biri; rol o uygulamanın genel `izinliRoller` listesinde; kilitli rol değil).
Kurallar: [roller.md](roller.md#bölüm-yönetimi-uygulama-erişimi-r22).

| İstek | Parametre | Yaptığı |
|---|---|---|
| GET | – | Otomasyon başına kart; her genel izinli rol bir satır (durum "Açık" / "Bölüm için kapalı" / "Kilitli", bölümdeki kişi sayısı) |
| GET | `onayUygulama`, `onayRol` | Aynı sayfa + o satır için kapatma onayı ("Bu işlem X kişinin bu uygulamadaki açık oturumunu kapatır."); hiçbir şey değiştirmez |
| POST `?handler=Kapat` | `uygulama`, `rol` | Erişimi kapatır; erişimini tamamen kaybedenlerin o uygulamadaki oturumlarını ve token'larını sonlandırır |
| POST `?handler=Ac` | `uygulama`, `rol` | Kapalılık kaydını siler; hiçbir oturumu kapatmaz |

`/connect/authorize` bölüm kısıtı yüzünden reddedildiğinde istemciye `access_denied` dönmek yerine 403 "Erişim reddedildi"
sayfası ve yalnızca "Bölümün bu uygulamaya erişimi kapattı. Bilgi için bölüm başkanlığına başvur." cümlesini (genel "yetkin yok" cümlesi çıkmaz) gösterir; token ve
refresh token isteği `invalid_grant` verir. Denetim: `BolumErisimKapatildi`, `BolumErisimAcildi`,
`IstemciErisimiReddedildi` (`neden=bolum_kisiti`).

## Demo API (`https://localhost:5201`)

| Endpoint | Method | Auth | Yanıt |
|---|---|---|---|
| `/api/notlar` | GET | Bearer JWT: `aud=demo-api`, `typ=at+jwt`, scope ⊇ `notlar.oku`, rol `ogrenci` | 200 `{ ogrenci, donem, notlar[] }` (yalnızca token `sub`'ının notları); 401 token yok/hatalı; 403 kapsam/rol yok |

Parametreyle başka kullanıcı istenemez; `no-store` ve güvenlik başlıkları eklenir; hata ayrıntısı döndürülmez.

## Alt uygulama uç noktaları (`Selcuk.Istemci.Ortak` / Otomasyon.Ortak)

| Yol | Method | Amaç |
|---|---|---|
| `/signout-backchannel` | POST | Back-Channel Logout alıcısı: `logout_token` doğrular (imza, iss, aud, iat, typ, events, nonce yok, sid/sub, jti tekrarı); JWKS alınamazsa 503; 400 geçersiz |
| `/signin-oidc`, `/signout-callback-oidc` | GET | OIDC dönüşleri; hata → `/GirisHatasi` |
| `/Giris` | GET | Giriş başlatma (`iss` doğrulanır, yanlışsa 400) |
| `/Cikis` | POST | RP-initiated logout |
| `/Profilim`, `/Hata`, `/ErisimReddedildi` | GET | Ortak sayfalar |

## Dış servis: fakülte test API'si (kurumsal hesapla giriş)

`https://tf.selcuk.edu.tr/testapi` (`KurumsalHesap:ApiAdresi`; belge `/openapi.json`). Kurgusal veri döndüren test
servisi, API anahtarı yok. Yalnızca Development'ta çağrılır; otomatik testler sahte handler kullanır. Aşağıdaki tablo
kimlik sunucusunundur. Danışmanlık, Mezuniyet ve Demo OBİS anasayfası ("Melez" mod) aynı GET uçlarını okur; hangi ekranın
hangi alanı kullandığı: [api-sozlesmeleri/fakulte-test-api.md](api-sozlesmeleri/fakulte-test-api.md).

| Uç nokta | Method | Ne zaman | Kullanılan alanlar |
|---|---|---|---|
| `/hesap/dogrula` | POST `{ eposta, sifre }` | Her kurumsal giriş; kurumsal hesapta 2FA kapatma ve kod yenileme | `eposta`, `dogrulandi` (HTTP her iki durumda 200) |
| `/ogrenci/{ogrenci_no}` | GET | Öğrenci girişi (404 = kişi yok) | `ogrenci_no`, `ad_soyad`, `fakulte`, `bolum` |
| `/birimler`, `/birim/{birimkod}/personel` | GET | Personel girişi (bütün birimler, sırayla); bölüm yönetimi ekranı (5 dk önbellek) | `birimkod`, `birim_adi`, `fakulte`; `sicil`, `unvan`, `ad_soyad` |
| `/danisman/{sicil}/ogrenciler` | GET | Akademisyen girişi (404 = danışman değil) | `ogrenciler` boş mu |
| `/health`, `/openapi.json` | GET | Yalnızca `start.py` (ön kontrol, örnek hesap satırı) | `durum`; örnek istek |

Beklenmeyen durum kodu, yönlendirme, bozuk gövde veya zaman aşımı (`ZamanAsimi`, 5 sn) servis hatasıdır.

## Otomasyon API'leri

Hiçbiri **yok** (yalnızca sözleşme belgeleri). Otomasyonlar `VeriKaynagi:Mod=Api` ile Bearer access token kullanacak
şekilde hazırlanmıştır.

| Otomasyon (port) | `aud` | Kapsamlar | Sözleşme |
|---|---|---|---|
| İntibak (5301) | `intibak-api` | `intibak.oku`, `intibak.yaz` | [intibak.md](api-sozlesmeleri/intibak.md) |
| Staj (5302) | `staj-api` | `staj.oku`, `staj.yaz` | [staj.md](api-sozlesmeleri/staj.md) |
| Etik Kurul (5303) | `etik-kurul-api` | `etik-kurul.oku`, `etik-kurul.yaz` | [etik-kurul.md](api-sozlesmeleri/etik-kurul.md) |
| Mezuniyet (5304) | `mezuniyet-api` | `mezuniyet.oku`, `mezuniyet.yaz` | [mezuniyet.md](api-sozlesmeleri/mezuniyet.md) |
| Bölüm Kurul Karar (5305) | `bolum-kurul-api` | `bolum-kurul.oku`, `bolum-kurul.yaz` | [bolum-kurul.md](api-sozlesmeleri/bolum-kurul.md) |
| Öğrenci Danışmanlık (5306) | `danismanlik-api` | `danismanlik.oku`, `danismanlik.yaz` | [danismanlik.md](api-sozlesmeleri/danismanlik.md) |
| İŞKUR (5307) | `iskur-api` | `iskur.oku`, `iskur.yaz` | [iskur.md](api-sozlesmeleri/iskur.md) |
| MÜDEK (5308) | `mudek-api` | `mudek.oku`, `mudek.yaz` | [mudek.md](api-sozlesmeleri/mudek.md) |
| Lisans Projeleri (5309) | `lisans-projeleri-api` | `lisans-projeleri.oku`, `lisans-projeleri.yaz` | [lisans-projeleri.md](api-sozlesmeleri/lisans-projeleri.md) |
| Sınav Başarısı Analizi (5310) | `sinav-analizi-api` | `sinav-analizi.oku`, `sinav-analizi.yaz` | [sinav-analizi.md](api-sozlesmeleri/sinav-analizi.md) |
| ÇAP-Yandal (5311) | `cap-yandal-api` | `cap-yandal.oku`, `cap-yandal.yaz` | [cap-yandal.md](api-sozlesmeleri/cap-yandal.md) |
