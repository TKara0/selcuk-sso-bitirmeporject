# AGENTS.md

Bu dosya, bu depoda çalışan yapay zekâ kodlama ajanları ve geliştiriciler için yönergeleri içerir.

## Projenin amacı

"Tek Şifre Giriş Sistemi" bir bitirme projesidir: fakülte ve bölüm web uygulamaları için merkezi bir kimlik
doğrulama ve yetkilendirme sunucusu. Öğrenciler, akademisyenler ve idari personel tek kullanıcı adı ve şifreyle tüm
alt uygulamalara OpenID Connect üzerinden giriş yapar. Oturum yönetimi token tabanlıdır (JWT).

## Mimari

- `src/Selcuk.Identity`: ASP.NET Core (.NET 10) kimlik sunucusu.
  - **ASP.NET Core Identity**: kullanıcılar (`ApplicationUser`: `AdSoyad`, `Fakulte`, `Bolum`), roller (katalog
    `Selcuk.Roller`; açılışta hepsi oluşturulur, bir kullanıcının birden çok rolü olabilir), şifre politikası, hesap
    kilitleme.
  - **Kurumsal hesapla giriş** (`Kurumsal/`, ayar `KurumsalHesap`: `Mod` Kapali|TestApi, `ApiAdresi`, `ZamanAsimi`,
    `OgrenciAlanAdi`, `PersonelAlanAdi`, `EkRoller` personel e-postası → rol, `OgrenciGirisi` varsayılan false, `OgrenciNoKurali` Yok|EpostaYerelKismi varsayılan Yok; öğrenci girişi ikisi birlikte açıkken, yerel kısım 5-15 rakamsa numara, önce `hesap/dogrula` sonra `/ogrenci/{no}`; R27: ekran/ölçüm betikleri `-ArkaPlan` + PID kaydıyla kapatır ve `--migration-uygula` kullanır, TekSifre örnek kitleri depo dışında `%LOCALAPPDATA%\selcuk-sso\teksifre`): appsettings.json'da Kapali, yalnızca
    appsettings.Development.json'da TestApi; açılışta doğrulanır (https, süre > 0, Development/Testing dışında TestApi
    yok). Giriş alanı "Kullanıcı adı veya üniversite e-postası" (`YerlesimTests` giriş sayfasında "kurumsal" kelimesini
    yasaklar); iki alan adından biriyle biten değer `KurumsalGiris`'e gider, diğer her şey yerel yoldur. Şifreyi fakülte
    test API'si doğrular (POST `hesap/dogrula`), hiçbir yerde saklanmaz, her girişte yeniden sorulur. İlk girişte
    `PasswordHash` boş kullanıcı + `AspNetUserLogins` kaydı (`KurumsalHesap`, e-posta); kullanıcı adı öğrenci numarası
    veya e-postanın yerel kısmı; ad, fakülte, bölüm (sondaki " Bölümü" atılır) her girişte API'den. API 2.1.0 (R26):
    personelin kimliği küçük harfli e-posta; kişi `/danisman/{eposta}` + `/birim/{kod}/danismanlar` ile tam bir bölümde
    bulunmalı (bulunamazsa/birden çoksa ret); öğrenci girişi API belgesi e-posta→numara kuralı vermediği için kapalı.
    Roller her girişte hesaplanır (öğrenci; akademik unvan → akademisyen, değilse personel; danışmanlık öğrencisi varsa
    danisman; `/ayarlar` `bolum_baskani_eposta` → o bölümde bolum_baskani (5 dk önbellek, API kapalıyken verilmez);
    `EkRoller`), değişirse `RolDegisikligiIslemi`. Sorgu ucunda 404 kayıt yok; ağ/zaman aşımı/5xx ulaşılamıyor; 422 ve
    beklenmeyen kod ayrı "sözleşme uyuşmuyor" logu (`KurumsalApiIstemcisi`). Kilit (kilitliyse API'ye sorulmaz), istek sınırı (API'den önce) ve 2FA
    yerel girişteki gibi (`KurumsalOturumAcici`); servis hatasında ret + ayrı mesaj. Denetim: `KurumsalGirisBasarili`,
    `KurumsalGirisBasarisiz`, `KurumsalServisHatasi`. Yerel şifresi olmayan hesaba şifremi unuttum, sıfırlama ve
    değiştirme kapalıdır; 2FA kapatma ve kurtarma kodu yenileme şifreyi API'ye sorar. HttpClient yönlendirme izlemez,
    yalnızca `ApiAdresi` sunucusuna gider (`YalnizApiSunucusu`), istek loglamaz. Yerel hesap hiçbir zaman devralınmaz.
    `EngelliOgrenimDurumlari` (varsayılan Pasif, Mezun, İlişiği Kesilmiş) içindeki öğrenci giremez (genel mesaj, denetim
    `KurumsalGirisEngellendi`). Her girişte `personel_eposta` veya `ogrenci_no` kullanıcı claim'i (AspNetUserClaims) yenilenir (eski `sicil` claim'i silinmez, yazılmaz; TekSifre `personnel_no` yalnızca ondan);
    yalnızca `profile` kapsamıyla id_token ve userinfo'da, access token'da yok.
  - **Bölüm yönetimi** (`Yonetim/`, sayfa `Pages/Yonetim/Bolum`): bölüm başkanı kendi bölümündeki akademisyen ve
    personele `Roller.BolumBaskaniAtayabilir` (danisman, bolum_sekreteri, intibak/staj/mezuniyet/mudek komisyonu,
    etik_kurul_uyesi, bolum_kurulu_uyesi) görevlerini verir/kaldırır; `bolum_baskani` ve `fakulte_sekreteri` yalnızca
    seed, `KurumsalHesap:EkRoller` veya (başkanlık) fakülte API'sinin `/ayarlar`'ı ile. "BolumBaskani" politikası her GET/POST'ta üç şart ister: güncel kaynakta
    başkanlık (çerez claim'i değil), kullanıcı kaydında dolu `Bolum` (istekten bölüm alınmaz), en çok 15 dk `auth_time`
    (yalnızca şifre, girişin ikinci adımı ve kurumsal giriş yeniler). Yerel atama `RolDegisikligiIslemi`; kurumsal atama
    e-postayla `BolumGorevAtamalari` tablosunda (migration `BolumGorevAtamaEpostasi` eski sicil kayıtlarını taşır, eşlenemeyeni silmez ve göstermez; kişi listesi `/birim/{kod}/danismanlar`, ekranda yalnızca danışmanlar notu), her girişte hesaplanan roller + `EkRoller` + atamalar. Fakülte sistemi ve
    yapılandırma rolleri salt okunur; başkan kendi rollerini değiştiremez. Denetim: `BolumGorevAtandi`,
    `BolumGorevKaldirildi`, `BolumYonetimReddedildi`. Bağlantı yalnızca başkana (hesap menüsü, Uygulamalarım). Genel bir
    yönetici rolü yoktur. **Uygulama erişimi** sekmesi (`Pages/Yonetim/Bolum/Erisim`, tablo `BolumErisimKisitlari`):
    başkan kendi bölümündeki kullanıcılar için hangi rolün hangi bölüm otomasyonuna girebileceğini kapatır ve yeniden
    açar; yalnızca daraltır (rol, uygulamanın genel `izinliRoller` listesinde olmalı), yalnızca 11 bölüm otomasyonu
    (kampüs uygulamaları, Demo API ve TekSifre istemcileri kapsam dışı), kilitli roller `bolum_baskani` ve
    `fakulte_sekreteri`. Karar tek yerde (`Yonetim/BolumErisimi`): genel listede olan ve bölüm için kapatılmamış en az
    bir rolü olan girer; `IstemciErisimi` (authorize, token, refresh), Uygulamalarım kartları ve ekran sayımı bunu
    kullanır. Kısıt yüzünden reddedilen 403 ekranında genel "yetkin yok" cümlesi yerine yalnızca kısıt cümlesini görür (`neden=bolum_kisiti`). Kapatınca yalnızca etkilenen
    kişilerin o uygulamadaki oturumu/token'ları kapanır (Back-Channel Logout); açınca hiçbir oturum kapanmaz. Denetim:
    `BolumErisimKapatildi`, `BolumErisimAcildi`. Otomasyonların menü yetkisi değişmez.
  - **TekSifre uyum modu** (isteğe bağlı, yalnızca Development/Testing; `TekSifreUyum:Etkin`, varsayılan kapalı): fakülte
    grubunun TekSifre kitiyle yazdığı otomasyonlar hiçbir ayarı değiştirmeden bağlanır: sunucu bu modda yerel TekSifre'nin
    yerine yalnızca `TekSifreUyum:Adres`'te (varsayılan http://localhost:5000, yalnızca loopback; http yalnızca bu modda,
    Development ve loopback'te) dinler, issuer sonda `/` olmadan yayınlanır (`TekSifre/TekSifreIssuer.cs`), çerezler
    `SameAsRequest`; bizim uygulamalarımız loopback http Authority'yi Development'ta kabul eder (`Selcuk.Istemci.Ortak/YerelHttpAdresi`: Uygulamalarım bağlantısı, bölüm şartı okuması; R25); Development'ta var olan TekSifre demo hesaplarının parolası açılışta DemoParola'ya eşitlenir (kilit değişmez, günlükte yalnızca sayı); aynı client_id'li dosya 11 otomasyondan birini o açılışta devralır (mod kapanınca koddaki hâline döner);
    `TekSifreUyum:RolAtamalari` kitin yönetici rollerini/yeniRoller'i verir; `start.py --teksifre` dosya veya klasör alır
    (`/giris`, `/giris/dogrulama`, `/hesabim`, `/cikis`, `kurum` kapsamı, `form_post`). `teksifre-istemci.json` dosyaları
    açılışta OpenIddict'e `kaynak=teksifre-istemci` işaretiyle kaydedilir; demo parolası yalnızca user-secrets'ta
    (`TekSifreUyum:DemoParola`). `scripts/run-all.ps1 -TekSifreIstemci <dosya>` ile açılır; kitin hiçbir dosyası depoda
    yoktur. Kapalıyken hiçbir davranış değişmez. Ayrıntı: [docs/teksifre-uyumu.md](docs/teksifre-uyumu.md).
  - **OpenIddict Server**: authorize, token, userinfo, end-session, revocation (`/connect/revoke`, RFC 7009) ve
    discovery uç noktaları. Authorization Code + PKCE (zorunlu, yalnızca S256) ve Refresh Token akışları.
    `profile` kapsamıyla `name`, `fakulte`, `bolum`; `roles` kapsamıyla `role` claim'leri verilir (bütün roller, id_token
    ve access token'da; tek rolde metin, çokta JSON dizisi).
  - **Token yaşam döngüsü**: access token imzalı JWT, 15 dk (`Tokenlar:AccessTokenSuresi`), küçültülmüş: profil/e-posta
    yok, yalnızca sub, role, scope, sid, client_id, aud (+ OpenIddict `oi_*`); profil id_token'da ve userinfo'da
    (`OidcKimlik.Hedefler`). Refresh token yalnızca `offline_access` ile (demo-obis, demo-yemekhane; tek-kapi değil),
    8 saat (`Tokenlar:RefreshTokenSuresi`), kayan; tekrar kullanım payı kapalı (`SetRefreshTokenReuseLeeway(null)`):
    kullanılmış refresh token gelirse OpenIddict zincirin tüm token'larını iptal eder, `RefreshTokenTekrarDenetimi`
    denetim kaydı yazar. Mutlak üst sınır `Tokenlar:MutlakOturumSuresi` (12 saat, ilk girişten = ad-hoc yetkilendirmenin
    oluşturulma zamanı): OpenIddict'te kayan + mutlak ayarı olmadığı için token uç noktası `Oidc/YenilemeUstSiniri` ile
    kalan süreyi hesaplar; dolduysa `invalid_grant` + `MutlakOturumSuresiDoldu` denetim kaydı, dolmadıysa refresh ve
    access token ömrü kalan süreyle kısaltılır (`SetRefreshTokenLifetime`/`SetAccessTokenLifetime`). Budama:
    `Oidc/TokenBudamaHizmeti` (BackgroundService, Quartz yok) açılışta ve `TokenBudama:Aralik` (1 gün) aralıkla
    OpenIddict `PruneAsync` (önce token, sonra yetkilendirme); yalnızca `TokenBudama:EnAzYas` (14 gün, en az mutlak
    oturum süresi) öncesi kayıtlar. Authorize her kodda kalıcı onaydan ayrı, `sid` özellikli bir ad-hoc yetkilendirme açar
    (`Oidc/TokenIptali`); çıkışta (o sid), şifre ve 2FA değişikliklerinde (mevcut sid hariç / sıfırlamada hepsi) bu
    yetkilendirmeler ve token'ları iptal edilir. `notlar.oku` kapsamı (`demo-api` kaynağı) açılışta her ortamda
    oluşturulur. `OpenIddict.Server.OpenIddictServerDispatcher` logu Warning (OpenIddict `code_verifier`'ı maskelemiyor).
  - **Oturum ve tek çıkış**: her kimlik sunucusu oturumuna bir `sid` verilir (`Oidc/OturumKimligi.cs`) ve id_token'a
    yazılır. Token uç noktası hangi istemciye token verildiğini `IstemciOturumlari` tablosuna kaydeder. Çıkışta
    `BackChannelLogoutGonderici` o sid'deki her istemcinin `backchannel_logout_uri`'sine imzalı `logout+jwt`
    gönderir (OIDC Back-Channel Logout 1.0). Discovery'de `backchannel_logout_supported` ilan edilir.
  - **İstemciler**: tanımlar `Data/Istemciler.cs` içinde. `demo-obis` ve `demo-yemekhane` (gizli istemci, PKCE
    zorunlu, explicit onay) Development'ta açılışta oluşturulur veya güncellenir; secret'lar user-secrets'tan
    okunur. `tek-kapi`: kullanıcının bilgisayarındaki ayrı Node.js köprüsü (bu depoda değil; ESSO geçiş aracı, kimlik
    sunucusu üniversite şifrelerini görmez); public istemci (secret yok), native, PKCE zorunlu, explicit onay,
    `openid profile roles`, adresler `http://127.0.0.1:4545/...` (RFC 8252 loopback); izinli kullanıcılar
    `Istemciler:TekKapi:IzinliKullaniciAdlari` (appsettings.Development.json; boşsa varsayılan `["203011001"]`).
    Özel ayarlar (`backchannel_logout_uri`, `client_uri`, `initiate_login_uri`, `aciklama`, `izinliRoller`,
    `izinliKullaniciAdlari`, `vurgu`) OpenIddict `Properties` alanında. `demo-obis`: simge "OB", vurgu `obis` (kendi
    arayüzündeki şerit mavisi #2A6AB0); `demo-yemekhane`: "YM", vurgu `nar` (#9C3D54); kontrast en az 4,5:1 (açık ve koyu). `staj-otomasyonu` (gizli, Development'ta
    kaydedilir, secret user-secrets): `izinliRoller` ogrenci, staj_komisyonu, bolum_sekreteri, bolum_baskani; `vurgu`
    "zeytin" (Uygulamalarım simgesi, `IndexModel.VurguRenkleri` + site.css); `staj.oku`/`staj.yaz` kapsamları
    (`aud` `staj-api`, her ortamda açılışta oluşturulur; API henüz yok). `intibak-otomasyonu` (5301),
    `mezuniyet-otomasyonu` (5304), `cap-yandal-otomasyonu` (5311): aynı biçimde (`Istemciler.OtomasyonTanimi`),
    `izinliRoller` sırasıyla ogrenci/intibak_komisyonu/bolum_baskani/bolum_sekreteri/fakulte_sekreteri,
    ogrenci/mezuniyet_komisyonu/bolum_sekreteri/fakulte_sekreteri, ogrenci/cap_yandal_koordinatoru/bolum_baskani/
    bolum_sekreteri; `vurgu` eflatun/bakir/hardal; kapsamlar `<ad>.oku`/`<ad>.yaz`, `aud` `<ad>-api`
    (`Istemciler.OtomasyonKapsamlari`; `cap-yandal.*`). `simge` özelliği (iki harf; Staj "ST", İntibak "İN", Mezuniyet
    "ME", ÇAP-Yandal "ÇY"): Uygulamalarım kartı bunu gösterir (`IndexModel.GecerliSimge`), yoksa veya geçersizse addan
    üretir (`BasHarfler`). `grup` özelliği (Demo OBİS/Yemekhane "Kampüs uygulamaları"; İntibak, Staj, Mezuniyet,
    ÇAP-Yandal, Danışmanlık, Lisans Projeleri, İŞKUR "Öğrenci işleri"; Etik Kurul, Bölüm Kurul "Kurullar ve
    komisyonlar"; MÜDEK, Sınav Analizi "Kalite ve analiz"; `Istemciler.Gruplar`, `KartSirasi`): Uygulamalarım kartları
    h2 başlıklı gruplara ayırır, kartı olmayan grup gösterilmez, grubu olmayan (Tek Kapı dahil) sonda "Diğer". Kart
    açıklamaları ek not taşımaz; "Bölüm otomasyonları temsili ekranlardan oluşur ve örnek veri gösterir." notu yalnızca
    otomasyon kartı (`Istemciler.OtomasyonMu`: kimlik `-otomasyonu` ile biter) gören kullanıcıda, ilk otomasyon grubunun
    başlığının üstünde bir kez görünür (`IndexModel.OtomasyonNotuGrupSirasi`). `etik-kurul-otomasyonu` (5303; akademisyen/etik_kurul_uyesi/bolum_baskani, "murdum", "EK"),
    `bolum-kurul-otomasyonu` (5305; bolum_baskani/bolum_kurulu_uyesi/bolum_sekreteri/fakulte_sekreteri, "arduvaz", "BK"),
    `lisans-projeleri-otomasyonu` (5309; ogrenci/akademisyen/bolum_baskani, "cam", "LP"): aynı biçimde, kapsamlar
    `etik-kurul.*`, `bolum-kurul.*`, `lisans-projeleri.*`. `danismanlik-otomasyonu` (5306; danisman/ogrenci/
    bolum_baskani, "indigo", "DA"), `iskur-otomasyonu` (5307; iskur_sorumlusu/ogrenci, "petrol", "İŞ"),
    `mudek-otomasyonu` (5308; mudek_komisyonu/akademisyen/bolum_baskani/bolum_sekreteri, "gulkurusu", "MÜ"),
    `sinav-analizi-otomasyonu` (5310; akademisyen/bolum_baskani/mudek_komisyonu, "grafit", "SA"): aynı biçimde,
    kapsamlar `danismanlik.*`, `iskur.*`, `mudek.*`, `sinav-analizi.*`. Adres kuralı: https veya yalnızca `http://127.0.0.1`
    (kayıtta `Istemciler.AdresleriDogrula`; authorize `redirect_uri` ve end-session `post_logout_redirect_uri` için
    OpenIddict doğrulama işleyicisi, `Program.cs`). Back-Channel Logout da yalnızca https veya `http://127.0.0.1`'e
    gönderilir.
  - **İstemci bazlı 2FA şartı**: istemci `Properties`'inde `mfaZorunlu` (bool; tek-kapi true, demolar false).
    Authorize'da oturum `amr`'si `mfa` içermiyorsa (şifre veya "Bu cihazı hatırla") 2FA'sı açık kullanıcı
    `Account/EkDogrulama`'ya (step-up: TOTP/kurtarma kodu, oturum aynı sid'le `["pwd","mfa"]`, `returnUrl` ile devam),
    kapalı kullanıcı 2FA kurulumuna (uygulama mesajıyla) gider; token uç noktası da `amr`'yi denetler (`invalid_grant`).
    Denetim: `IstemciMfaGerekli`, `EkDogrulama`. Uygulamalarım kartında "2FA gerekli".
  - **Önbellek**: `GuvenlikBasliklari` (kimlik sunucusu) ve `UseSelcukGuvenlikBasliklari` (ortak kütüphane)
    `[Authorize]` uç noktaların yanıtlarına `Cache-Control: no-store` ekler (yanıt başlarken uç nokta okunur);
    herkese açık sayfalar ve statik dosyalar etkilenmez.
  - **Uygulama bazlı erişim izni** (`Oidc/IstemciErisimi`): `izinliRoller` ve `izinliKullaniciAdlari` boşsa herkes,
    doluysa en az birine uyan kullanıcı (harf duyarsız; dizi olmayan ayar kimseye izin vermez). Authorize'da izinsiz
    kullanıcı istemciye `error=access_denied` ile döner, token uç noktası `invalid_grant` verir, Uygulamalarım kartı
    gizler; her ret `IstemciErisimiReddedildi` denetim kaydı (`client_id`, `uc=authorize|token`).
  - **EF Core + SQL Server** (geliştirmede LocalDB, veritabanı `SelcukSSO`). Identity, OpenIddict,
    `IstemciOturumlari` ve `DenetimKayitlari` tabloları aynı `ApplicationDbContext` içinde.
  - **Razor Pages** (Türkçe arayüz, `sen` hitabı; düzen `Selcuk.Arayuz`'un `_SelcukDuzen`'i, kimlik sunucusuna özel
    yerleşimler `wwwroot/css/site.css`'te yalnızca token'larla; üst çubukta hesap menüsü `_HesapMenusu`, form yok; düğmede
    kullanıcının görünen adı (ad soyad, gövde yazı tipi; boşsa kullanıcı adı), menüde görünen adın altında kullanıcı adı
    (Mono, ikincil satır) ve kullanıcı türü):
    Uygulamalarım (ana sayfa; ayırıcı çizgili satırlar, "Aç" `initiate_login_uri?iss=…`), Giriş, Girişin
    ikinci adımı (2FA), Şifremi unuttum, Şifre sıfırlama, Hesabım ("Rollerin" bölümü; hesap menüsünde kullanıcı
    türü), Şifre değiştir, İki aşamalı doğrulama, Ek doğrulama (step-up), Güvenlik geçmişi, Onay ("Hesabı değiştir" = aynı istek `prompt=login`), Çıkış, Erişim reddedildi. Giriş
    ve şifremi unuttum sonuç metinleri hesap var/yok ayırt etmemek için değiştirilmez. Tüm yanıtlarda güvenlik
    başlıkları (`GuvenlikBasliklari.cs`: nosniff, no-referrer, X-Frame-Options DENY, CSP).
    **R11 yerleşimi**: `site.css`'te koyu lacivert üst çubuk (otomasyonlarla aynı değerler), h1 ve Uygulamalarım grup
    başlıkları (h2) altında kısa kalın mürekkep çizgisi ve gezinti yolu (`Pages/Shared/_GeziniYolu.cshtml`; yalnızca
    Hesabım ve alt sayfaları Şifre değiştir, Güvenlik geçmişi, İki aşamalı doğrulama ayarları: "Uygulamalarım / Hesabım
    / <Sayfa>"; Uygulamalarım, giriş, girişin ikinci adımı (`Account/IkiAdim`), ek doğrulama, onay, çıkış ve hata
    sayfalarında yok). Giriş ekranında üst çubuk yoktur (kapı paneli zaten koyu lacivert), yalnızca başlık çizgisi uygulanır;
    gerçek kurum amblemi, logosu veya resmî site menü metni kullanılmaz.
  - **Şifre sıfırlama ve değiştirme** (`Hesap/`): Identity'nin yerleşik `DataProtectorTokenProvider`'ı ayrı adla
    (`SifreSifirlamaTokenSaglayici`, 30 dk, güvenlik damgasına bağlı, tek kullanımlık). Bağlantı `OpenIddict:Issuer`
    adresinden üretilir. Başarıda `SifreDegisikligi`: kilit/sayaç sıfırlama (yalnızca sıfırlamada), kullanıcının
    oturumlarına Back-Channel Logout (`BackChannelLogoutGonderici.KullaniciOturumlariniKapatAsync`; değiştirmede
    mevcut sid hariç), bilgilendirme e-postası. `OturumDamgasi` kimlik sunucusu çerezinin güvenlik damgasını her
    istekte doğrular (çerezi yenilemeden).
  - **Kaba kuvvet koruması**: `HizSiniri` (ASP.NET Core rate limiter, IP + sayfa başına dakikada 10 POST: giriş,
    girişin ikinci adımı, 2FA kurulum/yönetim, şifremi unuttum, sıfırlama, şifre değiştirme; 429 + Türkçe sayfa +
    denetim kaydı). Girişte kullanıcı yoksa veya hesap kilitliyse `SahteSifreDogrulayici` aynı maliyette sahte PBKDF2
    doğrulaması yapar; şifremi unuttum her durumda aynı işi yapar. 5 deneme / 15 dk kilitleme; yanlış TOTP/kurtarma
    kodu ve şifre değiştirmede yanlış mevcut şifre de sayılır. Kilit yalnızca yeni girişleri engeller: authorize ve
    token uç noktası kilidi kontrol etmez, kilitten önce açılmış oturum token almaya devam eder (hizmet engellemeye karşı). Identity'nin şifre hataları Türkçe
    (`TurkceIdentityHatalari`). Ölçüm istisnası (`Hesap/OlcumKullanicilari`, `HizSiniri.UseOlcumGevsetmesi`): yalnızca
    Development + `Olcum:HizSiniriGevset=true` (varsayılan yok) iken giriş sayfasına `olcum.kullanici.01`…`50` ile gelen
    POST'lar sayılmaz; diğer kullanıcılar, sayfalar ve ortamlar aynı. Ölçüm kullanıcıları Development'ta
    `OlcumKullanicilari:Sifre` (user-secrets) varsa seed edilir (ogrenci, 2FA kapalı).
  - **İki aşamalı doğrulama** (`Hesap/IkiAdimIslemleri`, sayfalar `Account/IkiAdim` ve `Account/IkiAdimDogrulama`):
    Identity'nin `AuthenticatorTokenProvider`'ı (TOTP). Anahtar metin + QR (QRCoder, sunucuda SVG, data URI; CSP
    değişmedi), kod doğrulanmadan açılmaz, 10 kurtarma kodu bir kez gösterilir. `KurtarmaKoduOzetDeposu`
    (`UserStore` alt sınıfı) kodları `IPasswordHasher` özetiyle saklar. Açma/kapatma/kod yenilemede damga yenilenir,
    diğer oturumlara Back-Channel Logout, e-posta; "Kurulumu başlat" (anahtar sıfırlama) da diğer oturumlara
    Back-Channel Logout gönderir, `IkiAdimKurulumuBaslatildi` denetim kaydı ve e-posta. Kapatma ve yenileme şifre +
    TOTP ister. 2FA isteğe bağlıdır: `IkiAdimZorunluRoller` boş (hiçbir rol zorlanmaz, `RolModeliTests` sabitler);
    tek istisna `mfaZorunlu` tek-kapi. Hesabım'da 2FA kapalıyken nötr öneri bandı. `TekKullanimlikTotpSaglayici` (`DefaultAuthenticatorProvider`): kabul edilen TOTP kodu 3 dk tekrar
    kabul edilmez (kurulumdaki doğrulama, giriş, kapatma, yenileme);
    kodun HMAC'i ve kabul zamanı `AspNetUserTokens`'ta (`[SelcukSSO]`/`KullanilanTotpKodlari`). "Bu cihazı hatırla":
    Identity `TwoFactorRememberMe` (`IkiAdimCihazHatirlamaGun`, 30). `IkiAdimZorunluRoller`: kurulum bitmeden
    authorize ve token uç noktası reddeder. id_token'da `amr` JSON dizisi: `["pwd"]` / `["pwd","mfa"]`
    (`OidcKimlik.AmrDegerleri`); oturum yenilemede `OturumKimligi` korur.
  - **Denetim kaydı** (`Denetim/`, tablo `DenetimKayitlari`): `DenetimKaydedici` kuyruğa bırakır,
    `DenetimYazmaHizmeti` arka planda yazar (hata yalnızca loglanır), `DenetimTemizlemeHizmeti` günde bir kez
    `DenetimKaydiSaklamaGun` (180) günden eskileri siler. Sır (şifre, kod, token, çerez) yazılmaz; olmayan kullanıcı adı
    yalnızca `AnahtarliOzet` ile (`h1:` + HMAC-SHA256; anahtar `Denetim:KullaniciAdiOzetAnahtari`, user-secrets;
    Development dışında yoksa uygulama açılmaz; eski kayıtlarda `kullanici_adi_sha256=`). Hesabım > Güvenlik geçmişi: kullanıcının son 20 olayı.
  - **İstemci IP'si ve şema**: `GuvenilenProxyler` (varsayılan boş) dışındaki adreslerden gelen `X-Forwarded-For` ve
    `X-Forwarded-Proto` yok sayılır; istek sınırı ve denetim kaydı `RemoteIpAddress`'i kullanır.
  - **E-posta** (`Eposta/`): `IEpostaGonderici`; Development'ta `DosyaEpostaGonderici` (`App_Data/eposta/*.eml`,
    .gitignore'da), diğer ortamlarda `SmtpEpostaGonderici` (`Eposta:Smtp`, şifre user-secrets/ortam değişkeni).
    Sayfalar `EpostaKuyrugu`'na bırakır, `EpostaGonderimHizmeti` arka planda gönderir. Şablonlar Türkçe; düz metin +
    aynı içeriğin HTML sürümü (`EpostaMesaji.HtmlGovde`, multipart/alternative, satır içi stil, harici kaynak yok).
  - **Oturum süresi**: kimlik sunucusu çerezi `Oturum:Sure` (varsayılan 8 saat, kayan).
- `src/Selcuk.Sartlar`: bölüme göre değişen otomasyon şartlarının kataloğu (class library, `SartKatalogu`: etiket, tür, birim,
  alt/üst sınır, adım; değiştirilemeyen şart "sabit" + gerekçe). Kimlik sunucusunun ekranı ve otomasyonların okuma tarafı
  aynı tanımı kullanır. Bölüm başkanı `/Yonetim/Bolum/Sartlar`'da kendi bölümü için değeri değiştirir (tablo
  `BolumSartDegerleri`, varsayılan her otomasyonun appsettings'inde, silinince varsayılana dönülür); otomasyonlar
  `GET /api/bolum-sartlari/{uygulama}`'dan (`client_credentials`, kapsam `bolum-ayarlari.oku`, client_id ↔ uygulama
  eşleşmesi) okur: `BolumSartlari<T>`, bölüm başına önbellek (`BolumSartlari:OnbellekSuresi`, varsayılan 5 dk, Development'ta 15 sn; kimlik sunucusu ayrı süreç:
  en geç o kadar gecikme), ulaşılamazsa varsayılan + not, okuma `VeriKaynagi:Mod`'dan bağımsız (Mock dahil), `Kimlik:ClientSecret` yoksa okuma yok; her kayıt kendi
  bölümünün değeriyle değerlendirilir. Ayrıntı `docs/DECISIONS.md`.
- `src/Selcuk.Roller`: rol kataloğu, tek kaynak (class library, kök ad alanı `Selcuk`: `Selcuk.Roller` sınıfı, ayrı
  ad alanı yok ki `Roller` adı gölgelenmesin). `Roller.Katalog`: her rol kimlik, Türkçe ad, katman (kullanıcı türü:
  tam olarak bir; idari görev; komisyon/kurul), açıklama, verilebileceği kullanıcı türü, kapsam (`Bolum`/`Fakulte`);
  yeni rol = bir satır. `RolDogrulayici`: tutarlılık kuralları. `Roller.Grupla`: katmana göre görünüm (kapsamlı rolde
  birim). Kimlik sunucusu, `Selcuk.Istemci.Ortak` ve `Selcuk.Arayuz` referans alır; demolar `Roller.…` sabitlerini
  buradan kullanır. Development test kullanıcıları (`BaslangicVerisi.TestKullanicilari`, 13 kullanıcı) açılışta
  doğrulayıcıdan geçer (ihlal açılışı durdurur); var olana yalnızca eksik roller eklenir. Tek ek istisna altı gösterim
  hesabıdır (`BaslangicVerisi.GosterimHesaplari`: 203011002, baskan.test, hoca.test, sekreter.test,
  fakultesekreter.test, komisyon.test): yalnızca Development'ta, veritabanındaki şifre user-secrets'taki değerden
  farklıysa `UserManager` sıfırlama akışıyla eşitlenir, `SifreDegisikligi.SifirlandiAsync` oturumları kapatır ve
  denetim kaydı yazar (şifresiz). Diğer hesapların şifresine dokunulmaz. Ayrıntı `docs/roller.md`.
- `src/Selcuk.Arayuz`: ortak tasarım sistemi ("Taç kapı"), Razor Class Library; statik dosyalar
  `_content/Selcuk.Arayuz/` altında. `css/selcuk.css`: token'lar (renk açık/koyu `prefers-color-scheme`, tipografi,
  4'ün katı aralık, köşe 6/12px, gölge yok), uygulama vurgu rengi (`--uygulama-vurgu`, `--uygulama-vurgu-acik`;
  varsayılan firuze, her alt uygulama kendi CSS'inde açık/koyu değerini verir) ve bileşenler (düğme, metin/kod alanı,
  satır listesi, bant, etiket, adım göstergesi, hesap menüsü, sekmeler, özet sayıları, tablo ve dar ekranda iki satırlık
  `tablo-yigin`); `js/selcuk.js` (çerçevesiz: şifre göster/gizle, menü, kopyala/indir, kod alanı, kurtarma kodu geçişi
  ve yer tutucusu, şifre kuralları, `data-duyur` canlı bölge bildirimi); `fonts/` Atkinson Hyperlegible Next ve Mono
  woff2 (fontsource 5.3.0, latin + latin-ext, OFL lisansları yanında); `img/` kapı SVG'leri (`KapiIsareti.Dosya`;
  eşitliğini `ArayuzTests` denetler). `_SelcukDuzen` (üst çubuk: kapı işareti veya `Duzen.Ayar.UygulamaSimgesi` ile
  uygulama simgesi ve başlık şeridi; `HesapMenusu` ve `Sekmeler` bölümleri; alt bilgi `Duzen.Ayar.AltBilgi`;
  `Duzen = "giris"` ile kapı panelli giriş düzeni), `_FormHatalari`, `_TekSifreGirisi` ("Tek Şifre ile giriş yap"),
  `_IstemciHesapMenusu` (alt uygulamaların hesap menüsü; çıkış /Cikis'e POST), `_IstemciProfili`, `_RolSatirlari`
  (gruplu roller; Hesabım ve Profilim), `KapiIsareti`
  (elle çizilmiş SVG: küçük, büyük "yıldız ve haç" örgülü kapı (animasyon yalnızca girişte, `prefers-reduced-motion`'da
  yok), hata sayfalarında 48px kapalı kapı), `Simge`, `FormYardimcisi`. Firuze ve kapı işareti yalnızca kimlikle ilgili
  öğelerde ("Tek Şifre ile giriş yap", hesap menüsü, kimlik sunucusu ekranları, Tek Kapı'nın SSO öğeleri); alt
  uygulamanın kendi içeriği kendi vurgu rengiyle (`uygulama-icerigi`). CSP gevşetilmedi (satır içi stil/betik yok).
  Kimlik sunucusu, iki demo ve (kopya olarak) Tek Kapı kullanır. Kontrast tabloları `docs/tasarim/d1` ve `d2`'de.
- `src/Selcuk.Istemci.Ortak`: alt uygulamaların ortak kütüphanesi. `AddSelcukSSO(configuration)` (Cookie + OIDC,
  code + PKCE, `response_mode=query`, SaveTokens, userinfo, claim eşlemeleri, `DefaultForbidScheme` = cookie),
  `UseSelcukGuvenlikBasliklari()`, `MapSelcukBackChannelLogout()` (POST `/signout-backchannel`: logout_token
  doğrulama, jti tekrar koruması, sid iptali; discovery/JWKS alınamazsa 503) ve `OturumIptalDeposu` (iptal sonrası kayıtlı
  `IOturumIptalDinleyicisi`'leri çağırır; iptal edilen
  oturumu çerez doğrulamasında reddeder; kayıtlar `IDistributedCache`'te, varsayılan bellek içi, en az çerez süresi
  kadar). Çerez süresi `Kimlik:OturumSuresi` (varsayılan 8 saat, kayan). `GirisDonusHatasi` `/signin-oidc`
  hatalarını `/GirisHatasi`'na yönlendirir; `UcuncuTarafGiris` initiate_login isteğindeki `iss`'i doğrular (yanlışsa
  400). `OturumBiletDeposu` (isteğe bağlı `SunucuTarafliOturum`, varsayılan kapalı) ve
  `KimlikSunucusuBilgisi` ("Uygulamalarım" adresi). `TokenYenileyici`: çerezdeki access token'ın süresine 1 dk'dan az kaldıysa çerez doğrulamasında refresh token
  ile yeniler (aynı refresh token için tek uçuş, sonuç 1 dk paylaşılır; invalid_grant'te yerel oturum kapanır);
  çıkışta (`OnRedirectToIdentityProviderForSignOut`) önce refresh token'ı iptal eder. Ek kapsamlar
  `Kimlik:EkKapsamlar`. Yeni bir alt uygulama bu kütüphaneyle bağlanır.
- `src/Selcuk.Otomasyon.Ortak`: bölüm otomasyonlarının şablonu (Razor Class Library; Istemci.Ortak, Arayuz, Roller).
  `AddSelcukOtomasyon(configuration, ayarla)`: AddSelcukSSO, menü (`MenuOgesi`: başlık, sayfa, açıklama, roller) ve
  menüden türetilen yetki (`AuthorizeFolder("/")` + sayfa başına rol ilkesi; ortak açık sayfalar `AcikSayfalar`),
  Razor Pages, `VeriKaynagi` ayarı (`Mod` Mock|Api, `ApiAdresi` yalnızca https, `ZamanAsimi` 5 sn; `ValidateOnStart`,
  geçersizse açılış durur) ve `VeriKaynagi<TArayuz, TMock, TApi>()` seçimi; `OtomasyonApiIstemcisi` (Bearer access
  token, 401/403 → `VeriKaynagiHatasi.Yetki`, bağlantı/zaman aşımı/5xx/bozuk JSON → `Ulasilamiyor`; token/adres
  loglanmaz). `UseSelcukOtomasyon()`: güvenlik başlıkları, her ortamda `UseExceptionHandler("/Hata")` (stack trace
  yok; 503/403 Türkçe), durum kodu sayfaları (`/signout-backchannel` hariç), HTTPS, statik, kimlik, yetki, Razor
  Pages, Back-Channel Logout. Ortak sayfalar: `/` (rol başlıklı kısayollar), Giris, Cikis, GirisHatasi,
  ErisimReddedildi (403, "Bu ekrana erişim yetkin yok"), Hata, Profilim. **Fakülte sitesinden esinlenen yerleşim (R11)**:
  koyu lacivert üst çubuk (`--ust-zemin`: açık temada kapı paneli zemini #12263A, koyu temada #1F3F5F; metin, soluk metin,
  açık firuze kapı paneli token'ları; uygulamanın vurgu rengi simge rozetinde ve çubuğun altında 3 px çizgi), h1'in
  altında kısa kalın dekoratif çizgi (`main h1::after`, CSS), **gezinti yolu** (`GeziniYolu`: "Uygulamalarım / <Otomasyon
  adı> / <Ekran adı>"; ilk öğenin adresi `OtomasyonBilgisi.KimlikSunucusuAdresi`, ekran adı menü tanımından, ana sayfada
  iki öğe, son öğe `aria-current="page"` ve bağlantı değil; `_OtomasyonDuzen` sayfa gövdesindeki ilk h1'in altına ekler,
  ekran sayfaları değişmez; giriş, çıkış, hata, erişim reddedildi ve girişsiz sayfalarda yok), **ikonlu sol menü**
  (`MenuOgesi.Simge` isteğe bağlı; `MenuSimgeleri` 16 genel çizgi simgesi + varsayılan nokta, sayfaya `_MenuSimgeleri`
  ile tek gizli SVG sprite olarak yazılır, öğeler `<use href="#ms-ad">`; simge `aria-hidden` ve bağlantının dışındadır,
  bağlantı metni ve işaretlemesi değişmez, tıklanabilir alan CSS ile satıra genişler; ana sayfadaki kısayol listesinin
  satırları da aynı simgeyle başlar, `MenuSimgeleri.Isaret`) ve beyaz, yuvarlatılmış, ince kenarlıklı (gölgesiz) menü ve
  içerik kartları. **Dar ekranda (600 px altı) üst çubuk tek satır** (R12): uygulama adı ellipsis, "Uygulamalarım"
  yalnızca ızgara simgesi (metin `font-size: 0` ile görsel olarak gizli, DOM'da durur), hesap düğmesi sağda, 44x44 px hedefler. `_OtomasyonDuzen` (`_SelcukDuzen` üstünde;
  üst çubukta giriş yapmış kullanıcıya "Uygulamalarım" bağlantısı (`OtomasyonBilgisi.KimlikSunucusuAdresi`,
  `Kimlik:Authority` kökü; yalnızca https veya `http://127.0.0.1`; uygulamanın ortamı Development ise loopback http de, `YerelHttpAdresi`, R25); sabit "Temsili ekran" bandı, solda rol başlıklı menü, dar ekranda selcuk.js `data-menu`, betiksizse
  `otomasyon-betiksiz.css`; TempData mesajı; alt bilgide `AltBilgiEk` bölümüyle veri rozeti). `KullaniciKapsami`
  (preferred_username, bolum, fakulte; `Kapsar(Kendi|Bolum|Fakulte, …)`; Api modunda süzmeyi API yapar).
  `TemsiliIslem.TemsiliIslemSonucu()` (veriyi değiştirmeden aynı sayfaya, TempData mesajı). `OturumBiletDeposu`
  (artık `Selcuk.Istemci.Ortak`'ta, şablon açar; çerez `SessionStore`: bilet ve token'lar Data Protection ile şifreli `IDistributedCache`'te, çerezde yalnızca
  anahtar; localhost'ta bütün uygulamaların çerezleri birikip Kestrel'in 32 KB başlık sınırını aşıyordu, HTTP 431;
  kaydın süresi biletin bitişi, yoksa çerez ömrü; bitişi geçmiş kayıt okununca silinir; çıkışta `RemoveAsync`,
  Back-Channel Logout'ta `IOturumIptalDinleyicisi` ile sid/sub dizinindeki kayıtlar hemen silinir). Ortak parçalar
  (`OrtakParcalar.cs`, `Pages/Shared`): `_DurumRozeti` (`DurumRozeti`, `DurumTuru`; anlam metinde, `data-durum`),
  `_BasvuruAdimlari` (`ol`, `aria-current="step"`, durum metni), `_SayiKartlari`, `_KayitTablosu` (başlık, "Kayıt yok.",
  dar ekranda yatay kaydırma, `position: relative` ile görünmez metin taşmaz, `data-<veriAdi>`). `secenekler.Ayarlar<T>`
  (`IDogrulanabilirAyar`; şartlar appsettings'te, açılışta doğrulanır). `SayfaYetkiDenetimi` (`UseSelcukOtomasyon`
  başında): menüde olmayan ve rol istemeyen sayfa varsa açılış durur; istisnalar `Istisnalar` (`AcikSayfalar` +
  `/Profilim`). Stiller `otomasyon.css`;
  selcuk.css değişmez. Kontrol listesi `docs/otomasyon-sablonu.md`, portlar 5301-5311 `docs/mimari.md`.
- `src/Selcuk.Otomasyon.Staj` (https://localhost:5302): Staj Otomasyonu, temsili ekranlar ve örnek veri. Vurgu
  zeytin #4F6B34 / koyu #A9C98B. `StajOtomasyonu.Menu` (ogrenci: Stajlarım, Staj başvurusu, Staj defterim, Sonuç;
  staj_komisyonu: Başvuru inceleme, Defter değerlendirme, Yıllara göre takip; bolum_sekreteri: Evrak takibi;
  bolum_baskani: Özet). `Sozlesme/StajSozlesmesi.cs` (DTO'lar, `IStajVeriKaynagi`), `Veri/` (`OrnekStajVerisi` 26
  kayıt 2024-2026, iki EEM; `MockStajVeriKaynagi`, `ApiStajVeriKaynagi`). API sözleşmesi
  `docs/api-sozlesmeleri/staj.md`.
- `src/Selcuk.Otomasyon.Intibak` (https://localhost:5301), `src/Selcuk.Otomasyon.Mezuniyet` (5304),
  `src/Selcuk.Otomasyon.CapYandal` (5311): Staj'la aynı yapı (`<Ad>Otomasyonu.Menu`, `Sozlesme/`, `Veri/` Mock + Api) ve
  ortak parçalar. Vurgu eflatun #6B4C8A / #C9B3E3, bakır #8A4B1F / #E8B48E, koyu hardal #735A00 / #D9C068. Şartlar
  appsettings'te: `IntibakSartlari` (muafiyet notu, en fazla muaf AKTS), `MezuniyetSartlari` (gereken AKTS, GNO alt
  sınırı; `MezuniyetKontrolu` eksikleri hesaplar), `CapYandalSartlari` (Cap/Yandal: başvuru GNO'su, başarı yüzdesi,
  devam GNO'su, kontenjan; `SartDurumu`). Örnek veri 19-22 kayıt, test öğrencileri + ORN-…, en az biri
  Elektrik-Elektronik'ten; İntibak ve Mezuniyet'te biri Mühendislik Fakültesi'nden. ÇAP-Yandal'da bölüm rolleri
  programı açan bölümü görür. Mezuniyet'teki staj durumu örnek veridir (Staj çağrılmaz). Sözleşmeler
  `docs/api-sozlesmeleri/intibak.md`, `mezuniyet.md`, `cap-yandal.md`; API projesi yok.
- `src/Selcuk.Otomasyon.EtikKurul` (5303), `src/Selcuk.Otomasyon.BolumKurul` (5305),
  `src/Selcuk.Otomasyon.LisansProjeleri` (5309): aynı yapı ve ortak parçalar. Vurgu mürdüm #7A2E5C / #E3A3C9, arduvaz
  #4A5F78 / #A9BED6, çam yeşili #2E6B58 / #8FCDB8. Şartlar appsettings'te: `EtikKurulSartlari` (inceleme süresi hedefi,
  karar için gereken görüş), `ToplantiSartlari` (yeter sayı ve karar çoğunluğu oranı), `ProjeSartlari` (hoca başına en
  fazla proje, tercih sayısı). Kişiye bağlı ilişkiler rol değil kayıt verisidir: kurul üyesi yalnızca kendisine atanan
  dosyaları (`UyeGorusu.UyeKullaniciAdi`, bölümden bağımsız), akademisyen yalnızca hocası olduğu projeleri
  (`HocaKullaniciAdi`) görür. Örnek veri 15-18 kayıt, en az biri Elektrik-Elektronik'ten; Bölüm Kurul'da ikisi
  Mühendislik Fakültesi'nden. Sözleşmeler `docs/api-sozlesmeleri/etik-kurul.md`, `bolum-kurul.md`, `lisans-projeleri.md`.
- `src/Selcuk.Otomasyon.Danismanlik` (5306), `src/Selcuk.Otomasyon.Iskur` (5307), `src/Selcuk.Otomasyon.Mudek` (5308),
  `src/Selcuk.Otomasyon.SinavAnalizi` (5310): aynı yapı ve ortak parçalar. Vurgu çivit #4B4A9C / #B4B3E8, petrol
  #1F5F73 / #86C3D6, gül kurusu #8A5163 / #DDA9B9, grafit #3E4A52 / #B3C0C8. Şartlar appsettings'te:
  `DanismanlikSartlari` (danışman başına en fazla öğrenci, görüşme aralığı hedefi; gecikme `TimeProvider` ile),
  `IskurSartlari` (aylık en fazla devam saati, devamsızlık uyarı eşiği), `MudekSartlari` (ders çıktısı başarı eşiği,
  program çıktısı hedef oranı), `SinavSartlari` (geçme notu harfi, başarı hedefi oranı). Kişiye bağlı ilişkiler kayıt
  verisidir: danışman yalnızca danışmanı olduğu öğrencileri ve kendi notlarını (`DanismanKullaniciAdi`), akademisyen
  yalnızca hocası olduğu derslerin çıktılarını/sonuçlarını (`HocaKullaniciAdi`) görür. İŞKUR sorumlusu bölüm
  kapsamlıdır (iskur.test'in bölümü dolu). Görüşme notları genel ve akademiktir (kişisel konu yok). Sınav Analizi
  yalnızca toplu veri gösterir (harf notu başına öğrenci sayısı; öğrenci adı/numarası yok); çubuklar `<meter>` +
  değer metni, `otomasyon.css`'te `.olcum` (İŞKUR Takip de kullanır; kütüphane ve satır içi stil yok). Program çıktısı
  adları örnektir. Örnek veri 16-17 kayıt, ikisi Elektrik-Elektronik'ten. Sözleşmeler
  `docs/api-sozlesmeleri/danismanlik.md`, `iskur.md`, `mudek.md`, `sinav-analizi.md`.
- **Melez veri kaynağı** (`VeriKaynagi:Mod=Melez`, `FakulteApi:Adres`/`ZamanAsimi`; Development'ta yalnızca
  Danışmanlık, Mezuniyet, ÇAP-Yandal, Lisans Projeleri, Bölüm Kurul Karar ve Demo OBİS; bölüm/fakülte öğrencileri
  istemci yardımcılarıyla danışmanlık listelerinden birleştirilir; "Temsili ekran" bandı bu modda kaynağı söyler): kişi bilgisi fakülte test API'sinden, iş kayıtları örnek veriden; personel_eposta/
  ogrenci_no claim'i olmayan (yerel) kullanıcıda Mock gibi. İstemci `Selcuk.Otomasyon.Ortak/FakulteApi.cs`
  (`FakulteApiIstemcisi`; yalnızca GET, hata fırlatmaz, 5 dk önbellek; Demo OBİS aynı dosyayı bağlantıyla derler).
  Ayrıntı `docs/api-sozlesmeleri/fakulte-test-api.md`.
- `src/Selcuk.Demo.Obis` (https://localhost:5101): gerçek bir öğrenci bilgi sisteminin sayfa düzenine benzeyen, ama
  temsili olduğu açıkça belli bir arayüz (R10; kendi `Pages/Shared/_Layout.cshtml`'i, `Selcuk.Arayuz`'un token'larını ve
  selcuk.css'ini kullanır; simge "DO", vurgu lacivert #2F4F8F / koyu #9DB5E8, mavi tonlar `--obis-*`, kontrast
  `wwwroot/css/site.css` başlığında). Üstte tam genişlikte mavi şerit ("Demo OBİS · Öğrenci Bilgi Sistemi", "Test"
  rozeti, "Uygulamalarım" bağlantısı (`KimlikSunucusuBilgisi`), baş harfli profil görseli ve hesap menüsü: Profilim,
  Development'ta Token İnceleme, Çıkış), altında gri sekme çubuğu (`Data/ObisMenusu.cs`; solda projenin kapı işareti,
  sekmeler üstte yerel SVG simge `Data/ObisSimgeleri.cs`, altta metin; etkin sekme `aria-current="page"`), sabit "Demo
  ekran" bandı ve açık mavi sayfa başlığı şeridi. Gerçek kurum amblemi, duyuru metni, adres veya giriş formu yoktur;
  duyurular uydurmadır; alt bilgide "resmî sistem değildir". Sayfalar: Anasayfa, Onay Takip, Son Yıl Notları, Not
  Durumu (`/Notlarim`), Transkript, Harç Durumu, Sınav Tarihleri, Uzaktan Eğitim, Uzaktan Sınav, YKK Kararı (hepsi
  yalnızca ogrenci), Ders Yönetimi (akademisyen), Profilim, yalnızca Development'ta Token İnceleme (her claim bir
  satır: Mono ad/değer, Türkçe açıklama `TokenIncelemeModel.Aciklamalar`; ham JSON açılır bölümde; refresh token
  yalnızca var/son kullanma). Temsili düğmeler `/TemsiliIslem`'e POST eder (antiforgery zorunlu, veri değişmez).
  Sunucu tarafı oturum (`SunucuTarafliOturum`; çerezde yalnızca anahtar), RP-initiated logout. Not Durumu notları Demo
  API'den (`NotlarApiIstemcisi`, `DemoApi:Adres`, oturumdaki access token) çeker; toplam kredi ve ağırlıklı ortalama
  `NotOzeti` ile (krediler OBİS'in kataloğunda, `SahteVeri.Krediler`; API yalnızca not verir); API'ye ulaşılamazsa
  Türkçe hata bandı. Veriler uydurmadır (`Data/OrnekOgrenciVerisi.cs`; kayıt `preferred_username`'e göre). R11'in
  yerleşim öğeleri (gezinti yolu, ikonlu menü) OBİS'e uygulanmaz; kendi düzeni vardır.
- `src/Selcuk.Demo.Api` (https://localhost:5201): yalnızca kaynak sunucusu, minimal API. JWT Bearer (Authority
  kimlik sunucusu, JWKS; `aud` = `demo-api`, `typ` = `at+jwt`, `IncludeErrorDetails = false`). `GET /api/notlar`:
  `scope` ⊇ `notlar.oku` ve rol `ogrenci` (yoksa 401/403); yalnızca token'daki `sub`'ın notları (`INotDeposu`).
  Güvenlik başlıkları ve `no-store`.
- `src/Selcuk.Demo.Yemekhane` (https://localhost:5102): ortak düzen (simge "DY", vurgu nar #9C3D54 / koyu #E99AAE). Aynı
  "Uygulamalarım" bağlantısı ve sunucu tarafı oturum.
  Haftalık menü (herkese açık; günler sütun, bugün vurgulu), Rezervasyonlarım (bellek içi; gün listesi, durum etiketi,
  sonuç `TempData` ile bantta ve `data-duyur` ile ekran okuyucuya), Yemekhane Yönetimi (personel), Profilim,
  RP-initiated logout. Veriler uydurmadır.
- `tests/Selcuk.Identity.Tests`: xUnit + `WebApplicationFactory` entegrasyon, uçtan uca protokol, tek giriş ve tek
  çıkış, şifre sıfırlama/değiştirme, istek sınırı ve tahmin koruması, 2FA (TOTP tekrar koruması dahil), kilit
  tutarlılığı, denetim kaydı (HMAC özeti, eksik anahtarla açılmama), güvenilen proxy, Tek Kapı (public istemci,
  loopback, back-channel), uygulama bazlı erişim izni, istemci bazlı 2FA şartı (step-up), önbellek, token budama,
  refresh mutlak sınırı, ölçüm hız sınırı gevşetmesi ve rol modeli (`RolModeliTests`: doğrulayıcı, seed, role dizisi,
  Hesabım, 2FA'nın hiçbir rolde zorunlu olmaması), yerleşim (`YerlesimTests`: gezinti yolu yalnızca Hesabım
  sayfalarında, üst çubuk kontrastı, giriş sayfasında harici görsel/logo yok), `UygulamalarimGorunumuTests` (R12: hesap
  düğmesinde görünen ad ve kullanıcı adına düşme, kart açıklamalarında ek yok, otomasyon notu, Demo OBİS/Yemekhane simgesi ve
  kontrastı) ve `StartPyTutarlilikTests` (start.py'deki
  test kullanıcıları, roller ve kullanıcı-uygulama eşlemesi koddaki `BaslangicVerisi`/`Istemciler` ile aynı mı; uyuşmazlıkta
  hangi kullanıcıda ne farklı olduğunu yazar; gösterim hesapları aynı mı, `TEST_KULLANICILARI.md` git dışı mı) ve
  `TestSifresiEsitlemeTests` (gösterim hesabında Development şifre eşitlemesi, diğer ortam ve hesaplarda çalışmaması)
  ve `KurumsalGirisTests` (kurumsal hesapla giriş; `SahteKurumsalApi` + `KurumsalOrnekler/*.json`, ağ yok) testleri.
  `IstemciMfaTests` "yalnızca şifreyle açılmış oturum + 2FA açık" durumunu, 2FA'yı depoya güvenlik damgasını
  değiştirmeden yazarak kurar. `OidcYardimcisi` istemci parametreli (varsayılan
  demo-obis; public istemci için `PublicTokenIsteAsync`).
  Her test kendi adlandırılmış, paylaşımlı önbellekli SQLite in-memory veritabanını kullanır (DbContext başına
  bağlantı); ortam adı `Testing` (fabrika `UseStaticWebAssets` ile `_content/` dosyalarını da sunar; `ArayuzTests`); fabrikaya `ayarlar` ile appsettings değeri verilir; her fabrika rastgele bir HMAC
  anahtarı verir (`OzetAnahtari`). Back-Channel Logout POST'ları
  sahte HTTP handler ile, e-postalar `SahteEpostaGonderici` ile yakalanır. TOTP kodlarını `Totp` yardımcısı Identity'nin
  iç `Rfc6238AuthenticationService`'ini yansımayla çağırarak üretir; `Totp.Kodlar` farklı zaman adımlarının kodlarını
  tek bir zaman ölçümünden üretir. Denetim kayıtları arka planda yazıldığı için
  `DenetimKayitlariAsync` ile beklenir.
- `tests/Selcuk.Istemci.Ortak.Tests`: Back-Channel Logout alıcısı, çerez süresi, ortak dağıtık önbellek, JWKS hatası
  (503), `iss` doğrulaması, token yenileme/iptal ve çok rollü `IsInRole` (tam OIDC girişi, `OidcGirisiAsync`) testleri; yerel RSA anahtarı, sahte JWKS ve sahte token/revocation
  uç noktaları (`TestUygulamasi.TokenUcu`).
- `tests/Selcuk.Demo.Api.Tests`: Demo API token doğrulama ve yetkilendirme; yerel RSA anahtarı, sabit discovery.
- `tests/Selcuk.Otomasyon.Ortak.Tests`: menü grupları, kapsam, veri kaynağı ayarları/seçimi, şablon tanım hataları,
  Api istemcisi (sahte handler ve `IAuthenticationService`). `tests/Selcuk.Otomasyon.Staj.Tests`: `StajFactory`
  (sabit discovery + imza anahtarı, başlıklardan sahte kimlik `X-Test-Kullanici/Rol/Bolum/Fakulte`, `ayarlar`, `api`
  handler, `ortam`); menü, adresle yetki reddi, kapsam (`data-staj`), temsili işlem, Mock/Api seçimi, Api modu
  hataları, güvenlik başlıkları, gerçek çerezle Back-Channel Logout, vurgu kontrastı. Kimlik sunucusu tarafı
  `StajOtomasyonuIstemciTests`. `tests/Selcuk.Otomasyon.Ortak.Tests` Razor SDK'lıdır: `Pages/Gizli` sahte sayfaları
  açılış denetimi testi içindir (`AcilisVeParcaTests`; oturum bileti süreleri ve ortak parçalar da). Yeni otomasyonların
  test projeleri (`tests/Selcuk.Otomasyon.Intibak.Tests`, `.Mezuniyet.Tests`, `.CapYandal.Tests`)
  `tests/Selcuk.Otomasyon.TestOrtak/*.cs`'i bağlantıyla derler (ayrı proje değil): `OtomasyonFactory<TProgram>`
  (StajFactory'nin genel hâli) ve `OtomasyonTemelTestleri<TProgram>` (menü, yetki, düzen, başlıklar, kontrast,
  temsili işlem, Mock/Api, Api hataları, Back-Channel Logout ve çıkışta bilet silme; öğrencisi olmayan otomasyon
  `AnaRol`'ü verir, hiç giremeyen kullanıcının rolleri `IzinsizRoller`, varsayılan personel + iskur_sorumlusu; İŞKUR
  yalnızca personel verir); Etik Kurul, Bölüm Kurul, Lisans Projeleri, Danışmanlık, İŞKUR, MÜDEK ve Sınav Analizi test
  projeleri de aynı; kapsam ve şart testleri `<Ad>EkranTests`'te. Kimlik sunucusu tarafı `OtomasyonIstemcileriTests`,
  `KurulVeProjeIstemcileriTests` ve `KalanOtomasyonIstemcileriTests` (kayıt, access_denied, aud, kart, simge).
  R11 yerleşim testleri (gezinti yolu, menü simgeleri, üst çubuk kontrastı, başlık çizgisi) `OtomasyonTemelTestleri.Yerlesim.cs`'te,
  R12 testleri (dar ekranda tek satırlık üst çubuk, kısayol simgeleri) `OtomasyonTemelTestleri.UstCubuk.cs`'te
  (10 otomasyon); denetimler `tests/Selcuk.Otomasyon.TestOrtak/YerlesimDenetimi*.cs` (ad alanı `Selcuk.TestYardimcilari`; saf
  işlevler) ve bunu Staj (`StajYerlesimTests`, kendi fabrikasıyla) ve Identity test projeleri de bağlantıyla derler.
- `tests/Selcuk.Demo.Obis.Tests`, `tests/Selcuk.Demo.Yemekhane.Tests`: yönlendirme, rol, önbellek (`no-store`), ortak
  düzen ve `_content` dosyaları, Notlarım özeti ve Token İnceleme (Development, sahte JWT'ler) testleri; gerçek kimlik
  sunucusu yerine sabit discovery bilgisi ve sahte kimlik doğrulama şeması kullanır (`ObisFactory`: `ortam`,
  `tokenlar`; fabrikalar `UseStaticWebAssets`).
- `araclar/tek-kapi` (http://127.0.0.1:4545): Tek Kapı, kullanıcının kendi bilgisayarında çalışan Node.js portalı
  (Express + Playwright; kişisel ESSO, gerçek Selçuk sistemlerine form tabanlı otomatik giriş). Kendi kuralları
  `araclar/tek-kapi/AGENTS.md`'de. Üniversite şifreleri yalnızca yereldeki şifreli kasada (`data/`, git'e girmez).
  İsteğe bağlı SSO modu (`SSO_ISSUER`): kimlik sunucusuna `tek-kapi` public istemcisi olarak bağlanır (openid-client,
  PKCE S256), erişim iki katmanlı (SSO oturumu + kasa ana şifresi), Back-Channel Logout gelince kasayı kilitler ve
  gerçek site oturumlarını kapatır (jose ile logout_token doğrulama). TLS: `node --use-system-ca` (doğrulama
  kapatılmaz). `SSO_MFA_ZORUNLU` (varsayılan açık): id_token `amr`'si `mfa` içermezse oturum açılmaz. Testleri
  (`npm test`: bağımsız mod 35 + SSO 14 kontrol) sahte siteler (5600-5606) ve sahte OIDC sağlayıcıyla (5190) çalışır.
  Node 22.15+ (`engines`), express 4.22.3 (tam sürüm). Arayüz ortak tasarım sistemini kullanır: `public/arayuz/`
  `src/Selcuk.Arayuz/wwwroot`'un kopyasıdır (`scripts/arayuz-esitle.ps1`; elle değiştirilmez, test SHA-256 ile
  denetler), yazı tipleri yerelden, CSP'de Google Fonts yok.
- `tools/Selcuk.Olcum`: otomatik ölçüm aracı (konsol, `FrameworkReference Microsoft.AspNetCore.App`, yeni NuGet yok).
  Yalnızca localhost/127.0.0.1/::1 + https hedefler (`YerelAg.Dogrula`; her istek `YalnizcaYerelHandler`'dan geçer,
  proxy yok). HttpClient + `CookieContainer` ile OIDC akışı (`TarayiciOturumu`: yönlendirme, giriş/onay/çıkış
  formları, ilk formun gizli alanları). Senaryolar (a) soğuk giriş, (b) tek giriş, (c) token yenileme ve (e) Demo API
  (aracın kendi demo-obis token'ıyla), (d) tek çıkış, (f) 1/10/25/50 eşzamanlı soğuk giriş; önce hazırlık (her ölçüm
  kullanıcısı bir kez girip çıkar), ısınma turları özete girmez. Şifre ve demo-obis secret'ı kimlik sunucusunun
  user-secrets'ından (aynı `UserSecretsId`). Çıktı `docs/olcumler/sso-olcumler-<tarih>.csv/.json/.md` (kullanıcı adı,
  şifre, token yok).
- `tests/Selcuk.Olcum.Tests`: localhost dışı reddi, form ayrıştırma, istatistik; uçtan uca test dört web uygulamasını
  `WebApplicationFactory` ile aynı süreçte çalıştırır (`extern alias` kimlik/obis/yemekhane/api; porta göre TestServer
  yönlendirici, ağ yok).
- `docs/`: `tasarim/d1/` (token'lar, kontrast tablosu, yazı tipi kaynağı, ekran görüntüleri), `tasarim/d2/` (uygulama
  vurgu renkleri ve kontrastı, demolar ve Tek Kapı, ekran görüntüleri), `tez-gorselleri/` (tez için seçilmiş ekranlar),
  `mimari.md` (Mermaid; port ve istemci düzeni 5301-5311), `otomasyon-sablonu.md` (yeni otomasyon kontrol listesi),
  `api-sozlesmeleri/` (otomasyon API sözleşmeleri; staj.md), `roller.md` (katalog, plan matrisi), `guvenlik-karsilastirma.md`, `tehdit-modeli.md` (STRIDE, gerçek test adları, açık
  riskler), `test-kapsami.md` (`--list-tests`, `npm test`, coverlet), `olcumler/` (ölçüm çıktıları, elle ölçüm şablonu
  ve protokolü, Tek Kapı CSV yönergesi, `karsilastirma.md` + PNG), `kullanilabilirlik/sus-anketi.md`. `ornek-` önekli
  dosyalar gerçek veri değildir, analiz okumaz. Belgelere ölçülmemiş sayı yazılmaz ("henüz ölçülmedi").
- `scripts/olcum-calistir.ps1`: portlar doluysa durur → build → `run-all.ps1 -TarayiciAcma` (`Olcum__HizSiniriGevset`
  yalnızca başlattığı süreçlere) → ölçüm → yalnızca kendi açtığı pencereleri kapatır. `scripts/olcum_analiz.py`:
  Python 3 standart kütüphane (matplotlib varsa PNG, yoksa uyarı; pip yok), `--self-test`.
- `scripts/arayuz-esitle.ps1`: `src/Selcuk.Arayuz/wwwroot`'tan `selcuk.css`, `fonts/` ve `img/`'yi
  `araclar/tek-kapi/public/arayuz/`'a kopyalar (hedefi baştan kurar). `scripts/ekran-goruntuleri.mjs`: Tek Kapı'nın
  Playwright'ıyla ekran görüntüleri (`docs/tasarim/d2/`, `docs/tez-gorselleri/`); portlar doluysa durur, geçici LocalDB
  veritabanı ve rastgele test şifreleri (yalnızca ortam değişkeni), `run-all.ps1 -TarayiciAcma`, Tek Kapı geçici
  `PORTAL_DATA_DIR` ile (gerçek kasa okunmaz, sistem açılmaz), QR/anahtar/kurtarma kodları örnek değerle, sonunda
  yalnızca kendi süreçlerini durdurur ve veritabanını siler. `--sadece <gruplar>` (kimlik, obis, yemekhane, staj,
  tekkapi, intibak, mezuniyet, cap, etik-kurul, bolum-kurul, lisans-projeleri, danismanlik, iskur, mudek,
  sinav-analizi, yonetim) yalnızca o grupları çeker ve yalnızca onların eski PNG'lerini siler; verilmezse hepsi. `kurumsal` grubu
  varsayılana dahil değildir (`--sadece kurumsal`; ekaraca ile tek oturum, şifre git dışı `TEST_KULLANICILARI.md`'den,
  yalnızca tez 45-48). Tez görselleri
  01-50 (42-44: R11 yerleşimi, Staj defterim masaüstü ve 390 px, Hesabım; 49-50: Bölüm yönetimi, `yonetim` grubu).
- `start.py` (depo kökü, Python standart kütüphanesi): tek komutla başlatma, `--durdur`, `--kurulum [--deneme]`
  (eksik user-secrets'ı rastgele üretir, bekleyen migration'ları uygular; `--deneme` yalnızca "uygulanacak" der; depoda şifre yoktur) ve `--hesaplar`. Kimlik sunucusu bekleyen migration varsa açılmaz (çıkış kodu 3; 4 bağlanılamadı) ve `--migration-durumu` / `--migration-uygula` seçeneklerini taşır (`Data/MigrasyonKomutlari.cs`; yalnızca SQL Server'da denetler, test fabrikaları etkilenmez); start.py ön kontrolü `--migration-durumu`nu çalıştırır. Development'ta kurumsal giriş açıksa ön
  kontrolde fakülte test API'si satırı (ulaşılamazsa yalnızca uyarı) ve `TEST_KULLANICILARI.md`'de kurumsal örnek hesap. Her başlatmada ve `--hesaplar` ile
  `TEST_KULLANICILARI.md`'yi üretir (yalnızca `GOSTERIM_HESAPLARI`; şifreler user-secrets'tan; `git check-ignore`
  doğrulanmadan yazılmaz; konsola şifre yazılmaz).
- `scripts/run-all.ps1`: önce `dotnet build SelcukSSO.sln` (başarısızsa durur), sonra kimlik sunucusu, iki demo,
  Demo API ve on bir bölüm otomasyonunu (5301-5311) ayrı pencerelerde `dotnet run --no-build` ile başlatır; `-TekKapi` ile Tek Kapı'yı da SSO modunda
  başlatır; `-TarayiciAcma` ile sonda tarayıcı açılmaz. `-Sadece <adlar>` yalnızca seçili uygulamaları başlatır
  (kimlik sunucusu her zaman; adlar `ekran-goruntuleri.mjs --sadece` ile aynı, geçersiz ad hiçbir şey başlatmaz);
  `-ArkaPlan` gizli pencerede başlatır, çıktıyı `logs/<uygulama>.log`'a, PID'leri başlangıç zamanıyla
  `logs/run-all.pids`'e yazar. `scripts/durdur-hepsi.ps1` yalnızca o dosyadaki PID'leri ve alt işlemlerini durdurur
  (port veya ad eşleştirmesiyle işlem kapatmaz; Tek Kapı kapsam dışı).

Ayrıntılar için `README.md` dosyasına bakın.

## Değişmez kurallar

a) **Kapsam dışına çıkma.** Yalnızca istenen değişikliği yap. İstenmeyen refactor yapma, istenmeyen bağımlılık
   (NuGet paketi, araç, servis) ekleme. Gerekli gördüğün ek işleri yapmak yerine öneri olarak bildir.

b) **Şifreler ve sırlar koda, loglara ve repoya girmez.** Geliştirmede `dotnet user-secrets`, diğer ortamlarda ortam
   değişkenleri veya güvenli bir sır deposu kullanılır. Şifreleri, token'ları veya bağlantı sırlarını loglama, çıktıya
   yazdırma ve commit'leme.
   Bilinçli tek istisna: "user-secrets değerleri hiçbir dosyaya yazılmaz" kuralına karşın `start.py`,
   `TEST_KULLANICILARI.md`'ye şifre yazar. Yalnızca bu dosya, yalnızca bu bilgisayarda, git dışı (`.gitignore`) ve
   yalnızca kurgusal altı gösterim hesabı için; başka dosyaya, loga veya konsola yazılmaz.
   Aynı dosyaya (yalnızca ona) fakülte test API'sinin herkese açık belgesindeki örnek hesabın şifresi de yazılabilir;
   `start.py` onu çalışma anında API belgesinden okur, depoda durmaz.

c) **Kimlik sunucusu ve demo uygulamalar gerçek Selçuk sistemlerine bağlanmaz** (OBİS, UZEM ve diğerleri dahil).
   İki dar istisna vardır. (1) `araclar/tek-kapi`: kullanıcının kendi hesabıyla, kendi bilgisayarında çalışan kişisel
   ESSO aracı; kuralları `araclar/tek-kapi/AGENTS.md`'dedir. (2) Fakültenin kurgusal veri döndüren test API'si: yalnızca
   `KurumsalHesap:ApiAdresi` / `FakulteApi:Adres`'e, yalnızca kimlik sunucusunun kurumsal hesapla girişi ile "Melez"
   moddaki Danışmanlık, Mezuniyet, ÇAP-Yandal, Lisans Projeleri, Bölüm Kurul Karar ve Demo OBİS anasayfası üzerinden
   (uygulamalar yalnızca GET) ve yalnızca Development'ta (`start.py`'nin ön kontrolü GET `/health` ve örnek hesap satırı için GET `/openapi.json` dahil; veri
   göndermez). Belgelenmiş örnek hesap dışında e-posta/şifre denenmez, toplu veya yük amaçlı istek atılmaz.
   Otomatik testler ağa çıkmaz (sahte `HttpMessageHandler`); ölçüm aracının yalnızca localhost kuralı değişmez.
   Hiçbir test gerçek Selçuk sistemlerine istek atmaz. Kimlik sunucusu ve demo
   uygulamaların test verileri kurgusaldır, e-posta adresleri `@test.local` uzantılıdır; gerçek öğrenci numaraları
   veya hesaplar kullanılmaz.

d) **OIDC/OAuth2 standardından sapılmaz.** PKCE zorunludur. Implicit flow yoktur. Password (ROPC) grant yoktur.
   Yeni akış veya uç nokta eklenecekse ilgili RFC ve OpenID Connect belirtimine uyulur.

e) **Kriptografi elle yazılmaz.** Şifre özetleme, token imzalama/şifreleme ve anahtar yönetimi için ASP.NET Core
   Identity ve OpenIddict'in sağladığı mekanizmalar kullanılır.

f) **Her değişiklikten sonra `dotnet build` ve `dotnet test` geçmelidir.**

g) **Her adım sonunda sır kontrolünden geçmiş tek bir commit atılır ve origin/main'e push edilir; force push ve
   geçmişi yeniden yazma yasak.**

h) **Başlarken 5001/5101/5102 portlarında çalışan uygulama varsa dur ve raporla; kullanıcının süreçlerini kapatma.**

## Sık kullanılan komutlar

```powershell
dotnet build
dotnet test
dotnet run --project src/Selcuk.Identity                                   # https://localhost:5001
dotnet run --project src/Selcuk.Demo.Obis                                  # https://localhost:5101
dotnet run --project src/Selcuk.Demo.Yemekhane                             # https://localhost:5102
dotnet run --project src/Selcuk.Demo.Api                                   # https://localhost:5201
dotnet run --project src/Selcuk.Otomasyon.Staj                             # https://localhost:5302
powershell -ExecutionPolicy Bypass -File scripts\run-all.ps1               # hepsi birlikte
powershell -ExecutionPolicy Bypass -File scripts\run-all.ps1 -TekKapi      # + Tek Kapı (SSO modu, :4545)
cd araclar\tek-kapi; npm ci; npm test                                       # Tek Kapı testleri
powershell -ExecutionPolicy Bypass -File scripts\arayuz-esitle.ps1          # tasarım dosyalarını Tek Kapı'ya kopyala
node --use-system-ca scripts/ekran-goruntuleri.mjs                          # ekran görüntüleri (docs/tasarim/d2/)
powershell -ExecutionPolicy Bypass -File scripts\olcum-calistir.ps1         # otomatik ölçüm (docs/olcumler/)
python scripts/olcum_analiz.py                                              # karsilastirma.md (--self-test)
dotnet tool restore
dotnet ef migrations add <Ad> --project src/Selcuk.Identity --output-dir Data/Migrations
dotnet ef database update --project src/Selcuk.Identity
```
