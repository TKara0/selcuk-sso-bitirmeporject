# DECISIONS

Kaynak: `AGENTS.md`, README, tehdit modeli. Her karar değiştirilmemesi gereken varsayımı içerir; değiştirmek için
önce kullanıcıya sor. "Alternatif / neden değil" yalnızca depoda yazılı olduğu kadarıyla; olmayan BİLİNMİYOR.

| Karar | Neden | Alternatif → neden değil | Değişmemesi gereken varsayım |
|---|---|---|---|
| Yalnızca Authorization Code + PKCE (S256) ve refresh; implicit/ROPC yok | OIDC/OAuth2 güvenli pratikleri; AGENTS kural (d) | `plain` PKCE, implicit, password → güvensiz | PKCE her istemcide zorunlu; yeni akış RFC'ye uyar |
| Kriptografi ASP.NET Core Identity/OpenIddict'e bırakılır | Elle kripto riski (kural e) | Özel hash/imza → yasak | Elle kripto yazılmaz |
| Access token küçültülmüş JWT (15 dk); profil id_token/userinfo'da | Kişisel veri sızıntısını azaltır | Uzun ömür, profilli token | `OidcKimlik.Hedefler` ile hedefleme |
| Introspection yok (yalnızca belgelendi) | Kapsam/karmaşıklık | RFC 7662 → R1 kabul edildi | Demo API JWT'yi kendi doğrular |
| Kayan refresh (8 sa) + mutlak 12 sa sınır, tekrar kullanım payı yok | Çalınan refresh'in kalıcı erişimi (E4) | OpenIddict'te kayan+mutlak ayarı yok → `YenilemeUstSiniri` | `TokenBudama:EnAzYas` ≥ mutlak süre |
| Tek çıkış: yalnızca Back-Channel Logout 1.0; front-channel yok | Güvenilir sunucudan sunucuya iptal | Front-channel → eklenmedi | Her istemci `backchannel_logout_uri` verir; yalnızca https veya `http://127.0.0.1` |
| Kilit yalnızca yeni girişi engeller; authorize/token kilidi kontrol etmez | Kilitle hizmet engellemeyi (D1) sınırlar | Tam kilit → saldırgan kullanıcıyı dışarıda bırakır | Davranış `GirisTests`'te sabit |
| 2FA isteğe bağlı (`IkiAdimZorunluRoller` boş); istemci bazlı `mfaZorunlu` yalnızca tek-kapi | Kullanılabilirlik; `RolModeliTests` sabitler | Rol bazlı zorunluluk → ürün kararı bekliyor | Test, hiçbir rolün zorunlu olmadığını doğrular |
| Hesap var/yok ayırt edilmez (aynı mesaj, sahte PBKDF2, şifremi unuttum aynı iş) | Kullanıcı adı taraması (I1) | Farklı hata mesajı → sızdırır | Metinler değiştirilmez |
| Denetim kaydında sır yok; olmayan kullanıcı adı HMAC özetiyle | KVKK/gizlilik, geri çevirme (I6) | Düz ad / SHA-256 → kırılabilir | Anahtar yoksa Development dışında açılmaz |
| Dev dışı ortamda uygulama açılmaz (production sertifikası yok) | Yanlışlıkla Development anahtarlarıyla yayın | – | R8 çözülmeden production yok |
| Tek DbContext, SQL Server LocalDB; testte SQLite in-memory | Basitlik; hızlı izole test | – | Test başına adlandırılmış paylaşımlı önbellekli DB |
| Selcuk.Roller tek kaynak, ad alanı kökte (`Selcuk.Roller`) | `Roller` adı gölgelenmesin | Ayrı ad alanı → gölgeleme | Yeni rol = katalogda bir satır; doğrulayıcı geçmeli |
| Otomasyonlar temsili ekran + Mock veri; Api modu `https` zorunlu | API'ler henüz yok | – | Ekranlar gerçek veri iddia etmez ("Temsili ekran" bandı) |
| Otomasyon ayarları (`VeriKaynagi`, `Ayarlar<T>`) `UseSelcukOtomasyon` içinde, host başlamadan doğrulanır (`ValidateOnStart` de kalır) | `WebApplicationFactory` başlatması, giriş noktasında `Run` ile başlarken fırlayan hatanın dispose edilen host'una erişip rastgele `ObjectDisposedException` veriyordu (R21) | Testte yeniden deneme, paralelliği kapatmak, beklenen istisnayı genişletmek (reddedildi) | Geçersiz ayar Main'den aynı Türkçe `OptionsValidationException` ile durur; üretimde de aynı davranış |
| Bölüm şart değerleri (R20): varsayılan appsettings'te, bölüm değeri `BolumSartDegerleri` tablosunda **geçersiz kılma**; silmek varsayılana döndürür; tür/sınır/adım tek katalogda (`Selcuk.Sartlar`, hem ekran hem otomasyon kullanır) | Başkan yalnızca kendi bölümünün şartını, tanımlı sınırlar içinde değiştirsin; otomasyonun kendi varsayılanı kaybolmasın | Değerleri başkanın tabloya yazdığı tek kaynak yapmak (varsayılan kaybolur); sınırsız değer | Sınırlar kodda sabit; ekran sunucuda doğrular; bölüm yalnızca başkanın kullanıcı kaydından |
| Rol kümesi değişiminde oturum kapatma tek serviste (`RolDegisikligiIslemi`): güvenlik damgası + Back-Channel Logout + token iptali + `RolDegisti` denetimi | Rolü alınan kullanıcı eski yetkiyle devam edemesin (R19) | Rol değişikliği yollarına ayrı ayrı kod; her açılışta herkesin oturumunu kapatmak | Küme değişmiyorsa hiçbir şey yapılmaz; yeni bir rol atama yolu (panel) bu servisi çağırmalı |
| Çerez yerine sunucu tarafı oturum bileti (`OturumBiletDeposu`): otomasyonlara ve Demo OBİS/Yemekhane'ye de uygulandı | localhost'ta çerez birikimi 431 hatası verdi; iki demo da aynı riski taşıyordu | Çerezde token → başlık sınırı aşılıyor; sınırı yükseltmek (reddedildi) | Depo `Selcuk.Istemci.Ortak`'ta, `AddSelcukSSO` seçeneği `SunucuTarafliOturum` (varsayılan kapalı; otomasyon şablonu ve iki demo açar); çerezde yalnızca anahtar |
| Uygulamalarım'da kartlar istemci `grup` özelliğiyle gruplanır; grup başlıkları ve sırası kodda (`Istemciler.Gruplar`, `KartSirasi`) | Kart sayısı arttı (13); yönetim paneli yok | Alfabetik tek liste (önceki durum); grubu rolden türetmek | Grubu olmayan/bilinmeyen gruplu istemci "Diğer"; kartı olmayan grup gösterilmez |
| Fakülte web sitesinin sayfa yerleşiminden esinlenen öğeler (koyu lacivert üst çubuk, başlık altı çizgi, gezinti yolu, ikonlu sol menü, kartlar) kimlik sunucusuna ve otomasyonların ortak düzenine eklendi; kopyalanmadı | Kullanıcılar (öğrenci, personel) fakülte sitesinin yerleşimine alışkın; konum bilgisi (gezinti yolu) ve menü simgeleri taranabilirliği artırır. Yalnızca **yerleşim karakteri** alındı: renkler, yazı tipi ve görseller projenin kendi token'larıdır (`--kapi-*`, Atkinson Hyperlegible; koyu temada çubuk için tek türetilmiş ton `#1F3F5F`) | Sitenin renklerini, logosunu, amblemini, menü metinlerini veya görsellerini kopyalamak → gerçek kurum sayfasıyla karıştırılır (proje temsili ve "resmî sistem değildir"), telif ve kimlik taklidi riski; tam yeniden tasarım → kapsam dışı | Giriş ve kimlik ekranlarında gerçek kurum amblemi/logosu/resmî menü metni yoktur ("Test" rozeti ve alt bilgi kalır, testle denetlenir); renk yalnızca mevcut token'lardan; gölge yok, CSP gevşemez; gezinti yolu ekran sayfalarına dokunmadan düzenden eklenir; Demo OBİS, Yemekhane, Demo API, Tek Kapı, `selcuk.css` ve `Selcuk.Arayuz/wwwroot` bu yerleşimden etkilenmez (iki dosyada aynı değerler: `otomasyon.css` ve kimlik `site.css`) |
| Tasarım: shadow yok, CSP gevşetilmez, satır içi stil/betik yok | Erişilebilirlik + CSP | – | Yeni bileşenler yalnızca token'larla |
| Gerçek Selçuk sistemlerine yalnızca `araclar/tek-kapi`; test ve demo uygulamalar bağlanmaz. Tek ek istisna: kimlik sunucusunun Development'ta fakülte test API'sine bağlanan kurumsal girişi (aşağıda) | Kural (c) | – | Test verisi kurgusal; otomatik testler ağa çıkmaz |
| Ölçüm aracı yalnızca localhost + https | Yanlışlıkla dış istek (I8) | – | `YerelAg.Dogrula` + `YalnizcaYerelHandler` |
| Her otomasyon ayrı uygulama: kendi portu (5301-5311) ve kendi OIDC istemcisi (`<ad>-otomasyonu`, `aud` `<ad>-api`) | Bağımsız dağıtım, istemci bazlı erişim izni (`izinliRoller`), Uygulamalarım'da ayrı kart | Tek uygulamada modüller → BİLİNMİYOR (depoda yazılı gerekçe yok) | Yeni otomasyon [otomasyon-sablonu.md](otomasyon-sablonu.md) ile ayrı proje olarak eklenir; uygulamalar birbirini çağırmaz |
| Tek Kapı, toplantı kararıyla yeni işlere dahil edilmez; sonra iptal edilecek | Toplantı kararı (kullanıcı bildirdi) | – | Yeni işler Tek Kapı'ya dokunmaz; kaldırılana kadar mevcut testleri (49 kontrol) geçmeli |
| Kişiye bağlı ilişkiler (kurul üyesine atanan dosya, projenin hocası, danışmanın öğrencisi) rol değil, uygulama verisidir | Rol yalnızca ekranın kime açık olduğunu belirler | Her ilişki için rol → rol sayısı patlar, atama yönetim paneli ister | Yeni rol eklenmez; süzme kaydın alanıyla (`UyeKullaniciAdi`, `HocaKullaniciAdi`) yapılır |
| Kapsam kullanıcının kendi `bolum` ve `fakulte` claim'inden gelir (`KullaniciKapsami`); rol başına kapsam sonraya bırakıldı | Basit, tek kaynak (kullanıcı kaydı) | Rol başına birim (ör. iki bölümde başkan) → model ve yönetim gerektirir | Bir kullanıcının bütün bölüm rolleri aynı bölüm için geçerlidir ([KNOWN_ISSUES](KNOWN_ISSUES.md)) |
| Her adım: sır kontrollü tek commit + push, force push yok | Kural (g) | – | Geçmiş yeniden yazılmaz |
| Gösterim için altı test hesabına (her kullanıcı kategorisinden bir tane) akılda kalır şifre; değerler yalnızca bu bilgisayarın user-secrets'ında, Development açılışı yalnızca bu altısının veritabanı şifresini oraya eşitler | Gösterimde kolay giriş; kural (b) ve public olabilecek depo (kullanıcı kararı) | `start.py --kurulum`'un sabit şifre yazması → şifre depoya girer (reddedildi); 13 hesabın hepsini eşitlemek → gösterim dışı hesapların şifresini değiştirir (reddedildi) | Yeni bilgisayarda `--kurulum` her şeyi rastgele üretir; şifre politikası, kilit ve istek sınırı aynı; Development dışında eşitleme çalışmaz |
| `TEST_KULLANICILARI.md`: R10'da `start.py` için konan "değerler hiçbir dosyaya yazılmaz" kuralının bilinçli istisnası | Gösterim sırasında hesapları ve şifreleri tek yerden okumak | Şifreleri konsola yazmak veya belgeye koymak (reddedildi) | Yalnızca bu dosya, yalnızca yerel, git dışı, yalnızca kurgusal altı gösterim hesabı (ölçüm kullanıcıları ve istemci sırları yok); `git check-ignore` doğrulanmadan yazılmaz |
| Kurumsal hesapla giriş: şifreyi fakülte test API'si doğrular ve **bizde saklanmaz** (`PasswordHash` boş, her girişte yeniden sorulur); profil (ad, fakülte, bölüm) API'den, **yetki bizde** (unvandan kullanıcı türü, danışman, `EkRoller` eşlemesi). Hesap `AspNetUserLogins` ile işaretlenir (şema değişmedi) | Danışman hoca projelerde bu API'nin kullanılabileceğini duyurdu | Şifre özetini yerelde tutmak (reddedildi); API'den rol beklemek → API'de görev/komisyon yok | Yalnızca Development ve `ApiAdresi`; yerel hesap devralınmaz; servis hatasında giriş reddedilir (fail closed); yerel girişler etkilenmez |
| Personel e-postası–sicil eşleşmesi **varsayımdır**: adın ilk harfi + soyadı (son sözcük), küçük harf, Türkçe harfler ASCII. Öğrencide e-postanın yerel kısmı öğrenci numarasıdır. Birden çok kişi uyarsa giriş reddedilir. Bölüm adından sondaki " Bölümü" atılır (kapsam süzmesi için); bölüm olmayan birimde (dekanlık) bölüm boştur | API e-posta alanı vermiyor; kural belgelenmiş tek örnekten (Ecrin Karaca → ekaraca) çıkarıldı | Çakışmada ilk kişiyi seçmek → yanlış kimlik ve yetki | API e-posta verirse bu kural kaldırılır |
| Yerel şifresi olmayan (kurumsal) hesaba şifremi unuttum bağlantısı gönderilmez, sıfırlama bağlantısı kabul edilmez, şifre değiştirme sayfası kapalıdır (kullanıcı onayı, 2026-12-03) | Bu sayfalar açık kalsaydı kurumsal hesaba yerel şifre atanabilir, hesap API'ye sorulmadan (API'de kapatılsa bile) kullanılabilirdi | Sayfaları açık bırakmak (reddedildi) | `PasswordHash` boş hesaba hiçbir yoldan yerel şifre yazılmaz; şifremi unuttum yanıtı yine aynıdır |
| Kurumsal hesapta 2FA'yı kapatma ve kurtarma kodlarını yenileme, mevcut şifreyi fakülte API'sine sorar (kullanıcı onayı, 2026-12-03) | Bu işlemler şifre + TOTP ister; yerel özet olmadığı için her deneme "yanlış" sayılıyor, kullanıcı 2FA'yı hiç kapatamıyor ve hesabı kilitleniyordu | Yalnızca TOTP istemek (güvenlik gevşer); formları gizlemek (2FA geri alınamaz) | Şifre saklanmaz; servis yokken işlem yapılmaz ve deneme sayılmaz; yanlış şifre yerel hesaptaki gibi sayılır |
| "Melez" veri kaynağı (`VeriKaynagi:Mod`): kişi bilgisi fakülte test API'sinden, uygulamanın iş kayıtları örnek veriden; yalnızca Danışmanlık, Mezuniyet durumum ve Demo OBİS anasayfası. Sicil/ogrenci_no yoksa Mock davranışı | Kurumsal kullanıcının ekranları boş kalmasın; `Api` modu bizim sözleşmemizi bekler, fakülte API'si ona uymaz | Fakülte API'sini `Api` modu saymak (sözleşme uymuyor); bütün otomasyonları bağlamak (kapsam dışı) | API'ye yalnızca GET; hata ekranı çökertmez; `Mock` ve `Api` modları değişmez; API'den okunacak kimlik yalnızca token'daki claim'den |
| `sicil` ve `ogrenci_no` kullanıcı claim'i (AspNetUserClaims, şema değişmedi) yalnızca `profile` kapsamıyla id_token ve userinfo'da; **access token'da yok** | Küçültülmüş access token kararı (I3) korunur; claim'i yalnızca arayüz uygulaması kullanır | Access token'a eklemek → kaynak sunucuları ve loglar kişisel numara görür | Her kurumsal girişte API'den yenilenir; yerel hesapta yoktur |
| Öğrenim durumu `KurumsalHesap:EngelliOgrenimDurumlari`'ndaysa (varsayılan Pasif, Mezun, İlişiği Kesilmiş) kurumsal giriş reddedilir; Kayıt Dondurmuş, Aktif, Mezuniyet Aşamasında serbest | İlişiği olmayan öğrenci sisteme girmesin | Serbest durum listesi (bilinmeyen yeni durum herkesi dışarıda bırakır) | Genel hata mesajı (var/yok sızmaz), ayrı denetim olayı, hatalı deneme sayılmaz; "Mezun" ve "İlişiği Kesilmiş" API'de bugün görülmeyen önlem değerleridir |
| Melez Danışmanlık'ta fakülte verisi gösterilirken uyarı rozeti görüşme gecikmesine değil GNO'ya bakar (`DanismanlikSartlari:GnoUyariSiniri`, 2,00) | API öğrencilerinin görüşme kaydı yoktur; gecikme rozeti hepsinde "gecikti" derdi | Mevcut rozeti bırakmak (anlamsız) | Yerel hesaplarda rozet değişmez |
| "Bölümün/fakültenin öğrencileri" birimdeki akademik personelin danışmanlık listelerinden birleştirilir; Melez mod Mezuniyet listeleri, ÇAP-Yandal, Lisans eşleştirme ve Bölüm Kurul üyelerine yayıldı | API'de bölüm bazlı öğrenci ucu yok | Her numarayı tek tek denemek (olanaksız, yük); API'ye uç eklenmesini beklemek | Danışmanı olmayan öğrenci görünmez; istekler sıralı ve önbellekli; kapsam adı yalnızca claim'den |
| Bölüm Kurul'da Melez modda üye tam sayısı bölümün akademik personel sayısıdır; katılan sayısı örnek kayıttan kalır | Yeter sayı gerçek üye sayısına göre görünsün | Örnek üye sayısını korumak | Katılım örnek olduğundan yeter sayı sonucu temsilidir; ekran kaynağı yazar |
| ÇAP-Yandal'da GNO/sınıf eşlemesi öğrenci numarasıyla; API'de olmayanda örnek değer ve "örnek veri" etiketi. Başvuru onayı ekranı da aynı davranışı alır | Başvuru kaydı uygulamanın kendi verisidir | API'de olmayan başvuruyu gizlemek | Örnek numaralar (`ORN-…`) API'ye sorulmaz |

## Bölüm yönetimi: görev ve komisyon atama (R19, tasarım notu)

Kullanıcı onaylı temel kararlar (değiştirmek için önce sor): bölüm başkanı yalnızca yapılandırma
(`KurumsalHesap:EkRoller`) veya seed ile belirlenir; ekrandan kimse `bolum_baskani` / `fakulte_sekreteri` yapılamaz
veya bu rolden çıkarılamaz; yetki başkanın kendi kullanıcı kaydındaki bölümle sınırlıdır (istekteki değere
güvenilmez); başkan kendi rollerini değiştiremez; genel bir "yönetici" rolü yoktur.

**Tablo.** Yerel hesaplarda atama `AspNetUserRoles`'tadır (ayrı kayıt yok). Kurumsal kişi henüz giriş yapmamış
olabileceği için atama yeni `BolumGorevAtamalari` tablosunda sicille tutulur: `Id`, `Fakulte`, `Bolum`, `Sicil`,
`Rol`, `AtayanKullaniciId`, `AtamaZamaniUtc`; (`Fakulte`, `Bolum`, `Sicil`, `Rol`) benzersiz. `Fakulte`, aynı adlı
bölümlerin karışmaması için vardır. Yabancı anahtar yok: atayan silinse de atama ve denetim izi kalır.

**Rollerin girişte birleşmesi.** Kurumsal personelde: API'den hesaplanan roller → `EkRoller` (eski kural: tümü
geçerli değilse hiçbiri) → tablodaki atamalar. Tablodan yalnızca atanabilir listedeki roller, kişinin o anki fakülte
ve bölümüyle eşleşenler ve `RolDogrulayici`'dan tek tek geçenler eklenir (elle yazılmış bir `bolum_baskani` satırı
yok sayılır; kişi bölüm veya tür değiştirdiyse eski atama uygulanmaz). Atama anında kişinin kaydı varsa rol
`RolDegisikligiIslemi` ile hemen uygulanır (oturumlar kapanır, Back-Channel Logout).

**Yetki kontrolü.** `BolumBaskani` politikası üç ayrı şart ister: (1) güncel kaynakta başkanlık (yerelde
`AspNetUserRoles`; kurumsalda hem canlı yapılandırmadaki `EkRoller:<sicil>` hem `AspNetUserRoles`), (2) kullanıcı
kaydında dolu `Bolum`, (3) en çok 15 dakikalık kimlik doğrulama. Çerezdeki rol claim'i kullanılmaz. Sayfa politikayı
her istekte (GET ve POST) çalıştırır: (1) yoksa 403 + "Erişim reddedildi", (3) yoksa giriş sayfasına dönüp geri
gelme, yalnızca (2) yoksa "bölüm bilgin bulunamadı" (işlem yok).

**auth_time.** Oturum çerezine `auth_time` claim'i yazılır. Yalnızca gerçek doğrulamada (şifre, girişin ikinci
adımı, kurumsal giriş) yenilenir; oturum yenilemede (damga doğrulaması, `RefreshSignInAsync`, ek doğrulama) korunur.
`sid` aynı kalır; claim token'lara girmez. Claim'i olmayan eski oturum "süresi dolmuş" sayılır.

**Menü bağlantısı** yalnızca (1) şartını geçen kişiye gösterilir. Tazelik şartı bağlantıya uygulanmaz: uygulansaydı
başkan 15 dakika sonra bağlantıyı yitirir ve yeniden girişe yönlenemezdi.

**Sonraki turlar (R20 şart değerleri, R21 uygulama erişimi).** Aynı politika, aynı `/Yonetim` klasörü, aynı
"bölüm = başkanın kaydı" kuralı ve aynı denetim biçimi kullanılır; her biri kendi tablosunu ekler.

## Bölüm şart değerleri (R20, tasarım notu)

Kullanıcı onaylı temel kararlar (değiştirmek için önce sor): varsayılanlar appsettings'te kalır, bölüm değeri bir
**geçersiz kılmadır** ve silinince varsayılana dönülür; her değerin alt/üst sınırı kodda tanımlıdır ve aşılamaz;
"Şart değerleri örnektir" notu bütün ekranlarda kalır; yetki R19'daki "BolumBaskani" politikasıdır ve bölüm her zaman
başkanın kendi kullanıcı kaydından gelir (istekten asla). Uygulama erişimi (`izinliRoller`) R21'dir, bu turda yapılmadı.

**Tablo ve katalog.** `BolumSartDegerleri` (`Id`, `Fakulte`, `Bolum`, `Uygulama`, `Anahtar`, `Deger`,
`DegistirenKullaniciId`, `DegisiklikZamaniUtc`; (`Fakulte`, `Bolum`, `Uygulama`, `Anahtar`) benzersiz; migration
`BolumSartDegerleri`, yalnızca bu tabloyu ekler). Değer tanımı (etiket, tür, birim, alt/üst sınır, adım, "sabit"
gerekçesi) tek yerde, yeni `src/Selcuk.Sartlar` sınıf kütüphanesindedir (`SartKatalogu`); kimlik sunucusunun ekranı da
otomasyonların okuma tarafı da aynı tanımı kullanır, böylece iki taraf ayrışamaz. Yeni bir proje olması bilinçli: iki
tarafın ortak ve bağımsız referansı yok, Selcuk.Roller'a şart koymak onu başka bir işe karıştırırdı.

**Okuma yolu.** Otomasyon kimlik sunucusundan `GET /api/bolum-sartlari/{uygulama}?fakulte=&bolum=` ile okur.
Erişim: otomasyonun kendi `client_credentials` token'ı (kapsam `bolum-ayarlari.oku`, `aud` `bolum-ayarlari-api`;
kullanıcı yok, `sub` = `client_id`). Seçenekler: (a) otomasyonları kimlik sunucusunun veritabanına bağlamak (ortak
veritabanı, güvenlik sınırını siler), (b) değerleri token claim'ine koymak (kullanıcı bazlı, kayıt bazlı bölüm
değerlendirmesine yetmez), (c) korumalı okuma ucu — seçilen. Grant ve kapsam yalnızca kataloğunda değiştirilebilir şartı
olan otomasyonlara tanımlanır; Staj'ın değiştirilebilir şartı olmadığı için almaz. `client_id` ↔ `{uygulama}` eşleşmez
ise 403 ve denetim kaydı. OpenIddict'te `client_credentials` açılması, makine token'ını kullanıcı akışlarından ayırmak
için `sub` = `client_id` ve tek kapsam kuralı ile sınırlandı; yeni bir `AddValidation().UseLocalServer()` ucu
yalnızca bu yol için kullanılır, protokol uçları değişmedi.

**Önbellek ve gecikme.** Otomasyonda bölüm başına `BolumSartlari:OnbellekSuresi` (ayar yoksa 5 dakika; Development
appsettings'inde 15 saniye; sıfır veya negatif değer açılışta Türkçe hatayla reddedilir). Ulaşılamayan okuma en çok 30 sn,
önbellek süresinden uzunsa o kadar saklanır. Kimlik sunucusu ayrı süreç olduğu için otomasyon önbelleğini hemen geçersiz
kılamaz: değişiklik **en geç önbellek süresi** sonra görünür (bilinen risk R37). R20b'de Development'ta 15 sn seçildi:
elle doğrulamada İntibak ekranında (Mock) değişiklik 14,7 sn sonra göründü.
Aynı süreçte `BolumSartDeposu.Gecersiz(fakulte, bolum)` anında temizler (testler bunu doğrular).

**Ulaşılamayınca.** Okuma hata verirse otomasyon çökmez: varsayılan (appsettings) değerler kullanılır ve ekranın
altında "Bölüm şart değerleri alınamadı; varsayılan değerler kullanılıyor." notu çıkar. Yanıttaki her değer katalogla
yeniden doğrulanır (sınır dışı değer yok sayılır).

**Mock modu ve testler (R20b ile değişti).** R20'de `VeriKaynagi:Mod=Mock` otomasyonu "ağsız" sayıp okumayı kapatmıştı;
bu, demoda başkanın İntibak gibi Mock otomasyonlardaki değişikliğini göstermiyordu. "Ağsız" yasağı dış ağ ve fakülte
API'si içindi; localhost'taki kendi kimlik sunucumuzdan okumak yasağa girmez. Artık okuma veri kaynağı modundan bağımsızdır
(Mock, Api, Melez): yalnızca `Kimlik:ClientSecret` yoksa (ve kataloğunda değiştirilebilir şartı olmayan Staj ile Bölüm
Kurul'da) okuma yapılmaz. Mock kayıtlarının hepsinde `Fakulte` ve `Bolum` doludur; `Icin(fakulte, bolum)` onlar için de
çalışır. Testlerde gerçek HTTP yoktur: sahte kimlik sunucusu işleyicisi (`SahteBolumSartlari`), fabrikada verilmezse kapalı.

**Kayıt bazında değerlendirme.** Her otomasyon sayfası kullanıcının bölümünü ve ekrandaki kayıtların bölümlerini
yükler (`BolumSartlari<T>.YukleAsync`); her kayıt kendi `Fakulte`+`Bolum` değeriyle değerlendirilir
(`Icin(fakulte, bolum)`). Sayfa başındaki not kullanıcının kendi bölümünün değerini gösterir. Varsayılandan farklı bir
değer küçük "bölüm değeri" etiketiyle işaretlenir. Bölüm Kurul'un yeter sayı ve karar çoğunluğu oranı, MÜDEK/İŞKUR/
İntibak/Sınav Analizi'nin bazı değerleri ve not eşikleri değiştirilemez ("sabit": ör. İntibak muafiyet notu CC, Sınav
geçme notu DD, İŞKUR aylık en fazla devam saati); gerekçe `SartKatalogu`'dadır ve ekranda yazar.

**Denetim.** `BolumSartDegistirildi`, `BolumSartVarsayilanaDondu` (uygulama, anahtar, eski, yeni, bölüm, fakülte);
reddedilen her işlem `BolumYonetimReddedildi` (`neden=`: bilinmeyen-uygulama, bilinmeyen-sart, sabit-sart,
gecersiz-deger, cakisma).

## TekSifre uyum modu (R21, tasarım notu)

Amaç: fakülte grubundaki otomasyonlar TekSifre kitiyle (v0.3.2) yazıldıysa, yalnızca Authority'yi
`https://localhost:5001` yaparak bu kimlik sunucusuna bağlanabilsin. Kitin test aracı (9 denetim) buna karşı geçmeli.
Bizim sistemimiz bir kimlik sağlayıcıdır, otomasyon değildir; kit yalnızca sözleşmeyi öğrenmek için okundu, hiçbir
dosyası depoya alınmadı (kit "tüm hakları saklıdır" lisanslı). Aşağıdaki tablo sözleşmenin **kendi sözlerimizle**
özetidir; her satırın karşılığı yalnızca uyum modunda (`TekSifreUyum:Etkin=true`, yalnızca Development/Testing) açılır.

### TekSifre sözleşmesi ve bizdeki karşılığı

| Uç / claim / rol / form | TekSifre'nin beklediği | Bizde var mı | Ne değişiyor |
|---|---|---|---|
| Discovery | `/.well-known/openid-configuration`, `issuer` = `--teksifre` adresi (sondaki `/` yok sayılır) | Var | Değişmez (`https://localhost:5001/`) |
| Authorize | `/connect/authorize`, code + PKCE S256, oturum yoksa tam olarak `/giris`'e 302 | Var; oturumsuz isteği `/Account/Login`'e yollar | Uyum modunda çerezin `LoginPath`'i `/giris` olur |
| Tanı metinleri | Bilinmeyen client_id → 400 + "client_id gecersiz"; kayıtsız redirect_uri → 400 + "redirect_uri kayitli degil" | Yok (OpenIddict `invalid_client`/`invalid_request` JSON/sayfası) | Uyum modunda iki ayrı 400 yanıtı, yalnızca bu iki durumda |
| Giriş sayfası | `GET /giris`, form `id="girisFormu"` → `POST /giris`, alanlar `UserName`, `Password`, antiforgery gizli alanı, başarıda 3xx, 2FA gerekirse `/giris/dogrulama`'ya 3xx | `/Account/Login` (alanlar `Input.KullaniciAdi`/`Input.Sifre`) | Yeni `/giris` (mevcut `LoginModel`'i türetir: kurumsal giriş, kilit, istek sınırı, denetim aynı); `/giris/dogrulama` mevcut 2FA ekranına yönlendirir |
| Oturum sayfası | `GET /hesabim` oturum açıkken 200, `/cikis`'e POST eden form içerir; oturum yoksa 200 değil | `/Account/Hesabim` ve `/` (çıkış formu yok, `/connect/logout`) | Yeni `/hesabim` (oturum açıkken Uygulamalarım içeriği + `/cikis` formu; oturumsuzken `/giris`'e 302) |
| Çıkış | `POST /cikis` TekSifre oturumunu kapatır, tüm istemcilere Back-Channel Logout, 3xx, antiforgery | `POST /connect/logout` (onay sayfası + aynı iş) | Yeni `/cikis` (aynı çıkış işlemi paylaşılır) |
| End-session | `id_token_hint` ile onaysız çıkış, kayıtlı `post_logout_redirect_uri`'ye dönüş; onay sayfası kalırsa form `id="cikisOnayFormu"` | `/connect/logout` her zaman onay sayfası gösterir | Uyum modunda, TekSifre istemcisinin `id_token_hint`'li isteği onaysız çıkar; onay sayfası formu `cikisOnayFormu` kimliği alır |
| Onay (consent) | Onay yok; varsa form `id="onayFormu"`, düğme `karar=izin` | Gizli istemciler `Explicit` onay ister | TekSifre istemcileri `ConsentTypes.Implicit` ile kaydedilir (onay sayfası hiç açılmaz) |
| form_post | Desteklenirse otomatik form `id="oidcFormPost"` | `response_mode` yalnızca query destekleniyor | Eklenmeyecek (CSP gevşetilmez); durum raporda |
| Back-Channel Logout | `logout_token`: RS256 + `kid` (JWKS'te), `typ` `logout+jwt`/`JWT`, `iss`, `aud`=client_id, `exp`, `iat` (gelecekte değil), `jti`, `events`, `nonce` yok, `sid` veya `sub` | Var, hepsini sağlıyor | Değişmez; yalnızca `http://localhost` adreslerine gönderim izni (aşağıda) |
| Kapsamlar | `openid profile email roles kurum` | `kurum` yok, diğerleri var | `kurum` yalnızca uyum modunda kaydedilir; `roles` zaten var |
| id_token / userinfo claim'leri | `sub`, `sid`(id_token), `name`, `given_name`, `family_name`, `preferred_username`, `email`, `email_verified`, `role` (dizi), `user_type`, `title`, `student_no`, `personnel_no`, `department` (bölüm ADI) | Kısmen (`name`, `preferred_username`, `email`, `role`, `fakulte`, `bolum`, `ogrenci_no`, `sicil`) | Yalnızca TekSifre istemcileri için tam küme; mevcut 14 istemcinin token'ı değişmez |
| Roller | Yalnızca kullanıcı türü (`Ogrenci`/`AkademikPersonel`/`IdariPersonel`), `BolumBaskani`, `<X>Yoneticisi`; `SistemYoneticisi` uygulama erişimi vermez | Rol kataloğu 15 rol (komisyon, kurul, danışman… dahil) | Katalog değişmez. TekSifre rolleri istemciye türetilerek verilir; katalogdaki komisyon/kurul/danışman/sekreter rolleri sızmaz; yalnızca TekSifre'de olan roller kullanıcı claim'i (`teksifre_rol`) olarak saklanır |
| Erişim reddi | Yetkisiz kullanıcıda authorize, kendi kaynağımızda 403 + "erişim yok" ekranıyla biter, istemciye dönülmez | `access_denied` ile istemciye döner | TekSifre istemcilerinde 403 sayfası (mevcut `_ErisimReddedildi` görünümü) |
| İstemci kaydı | `teksifre-istemci.json` (yerel kayıt) | Yok | Yeni okuyucu/doğrulayıcı + OpenIddict'e idempotent upsert (`kaynak=teksifre-istemci`) |
| Demo kullanıcılar | `yonetici`, `231101001`, `231101002`, `akademik1`, `idari1`, `baskan1` (aynı parola) | Yok | Yalnızca Development'ta, parola `TekSifreUyum:DemoParola` (user-secrets) varsa oluşturulur |

### Kararlar

- **Kapalıyken hiçbir şey değişmez.** `TekSifreUyum:Etkin` varsayılan `false`; kapalıyken `/giris`, `/giris/dogrulama`,
  `/hesabim`, `/cikis` 404 döner (Razor sayfa yolları seçicilerden çıkarılır), `kurum` kapsamı kayıtlı değildir, mevcut
  istemcilerin token içeriği aynıdır. `Etkin=true` yalnızca Development ve Testing ortamlarında kabul edilir; başka
  ortamda uygulama açılışta Türkçe hatayla durur (KurumsalHesap `TestApi` kuralıyla aynı).
- **Adres ve çerez gevşemez.** Kimlik sunucusu adresi, https ve `Secure` çerez aynı kalır. Tek gevşetme: uyum modunda
  istemci dönüş ve Back-Channel adresleri için `http://localhost` (ve 127.0.0.1) kabul edilir; kitin örnek dosyaları
  `http://localhost:<port>` kullanır ve "yalnızca Authority değişsin" hedefi buna bağlıdır. Adres yalnızca yerel makineye
  gider ve dosyada tek tek kayıtlıdır (redirect_uri birebir eşleşir); localhost dışı adresler okuyucuda reddedilir.
- **Sır yok.** `DemoParola` ve istemci sırları dosyaya yazılmaz; demo parola user-secrets'ta, istemci sırrı yerel
  git dışı `teksifre-istemci.json`'dadır (OpenIddict kendi özetiyle saklar).
- **Dosyadan çıkarılan istemci silinmez.** Açılışta yalnızca verilen dosyalardaki istemciler eklenir veya güncellenir.
  Daha önce bir dosyadan gelmiş (`kaynak=teksifre-istemci`) ama bu açılışta verilmeyen istemci olduğu gibi kalır:
  farklı gruplar farklı dosyalarla sırayla açılabilir ve bir açılış diğerinin kaydını (yetkilendirmeleri, token'ları)
  sessizce silmemelidir. Kaldırmak isteyen yerel veritabanını sıfırlar. Uyum modu kapalıyken kayıtlar hiç
  okunmaz ve değişmez.
- **Kapsamda kalan kararlar (uygulama sonucu).** (1) `form_post` yanıt kipi uyum modunda ilan edilmez ve kaldırılır:
  OpenIddict'in otomatik formu satır içi betik ister, CSP gevşetilmez; kit `query` kullanır. (2) `corsKaynaklari`
  dosyada kabul edilir ama uygulanmaz (CORS genişletilmedi; açılışta uyarı). (3) TekSifre rolleri katalogdan **türetilir**
  (`TekSifreRolleri.Hesapla`): `ogrenci`→`Ogrenci`, `akademisyen`→`AkademikPersonel`, `personel`→`IdariPersonel`,
  `bolum_baskani`→`BolumBaskani`; danışman, komisyon, kurul, sekreter ve İŞKUR rolleri TekSifre istemcisine gitmez
  (TekSifre onları uygulamanın içinde tutar, biz kimlik sunucusunda; fark belgelendi). `yeniRoller` kullanıcı claim'i
  `teksifre_rol` olarak saklanır; `SistemYoneticisi` yalnızca `yonetici` hesabındadır ve hiçbir `izinliRoller`'e girmez.
  (4) Yetkisiz kullanıcı TekSifre istemcisinde 403 sayfası görür; mevcut 14 istemci `access_denied` ile dönmeye devam
  eder. (5) Uyum ayarı `Program.cs`'te tembel okunur: `AddServer` gecikmesiz çalıştığı için mod `Configure` içinde, yapılandırma
  kaynakları tamamlandıktan sonra okunur (testlerde fabrika ayarlarının ulaşması için de gerekir). (6) `/giris` mevcut
  `LoginModel`'i türetir (kurumsal giriş, kilit, istek sınırı, denetim aynı; yalnızca `OnPostAsync` `virtual`
  yapıldı); çıkış işlemi `OturumKapatici`'ya çıkarıldı ve `/connect/logout` ile `/cikis` paylaşır (davranış aynı).
  (7) `email_verified` JSON boolean'dır; yetkilendirme kodundaki kimlik bu claim'i zaten taşıdığı için token anında
  önce silinip yeniden yazılır (aksi hâlde iki değer dizi olurdu). Belge: [teksifre-uyumu.md](teksifre-uyumu.md).

## Bölüm yönetimi: uygulama erişimi (R22, tasarım notu)

Amaç: bölüm başkanı, **kendi bölümündeki** kullanıcılar için hangi rolün hangi bölüm otomasyonuna girebileceğini
kapatıp yeniden açabilir. Başkan erişimi yalnızca **daraltır**; genel `izinliRoller` listeleri, rol kataloğu ve
otomasyonların menü yetkilendirmesi değişmez.

- **Tablo `BolumErisimKisitlari`** (migration `BolumErisimKisitlari`, tek yeni migration): `Id`, `Fakulte`, `Bolum`,
  `ClientId`, `Rol`, `KapatanKullaniciId`, `KapatmaZamaniUtc`; `Fakulte + Bolum + ClientId + Rol` benzersiz. Yalnızca
  **kapatılmış** erişimler tutulur; "açmak" satırı silmektir (açık erişim için satır yoktur, yani tablo boşken bugünkü
  davranış aynıdır). Yabancı anahtar yok (hesap silinse de kayıt kalır; `BolumSartDegerleri` ile aynı). Bölüm ve
  fakülte karşılaştırması veritabanında harf duyarsız olabileceği için bellekte birebir yeniden süzülür.
- **Kapsam.** Yalnızca bizim 11 bölüm otomasyonu (`Istemciler.BolumOtomasyonKimlikleri`; `-otomasyonu` ile biten ve
  TekSifre işaretli olmayan istemci). Demo OBİS/Yemekhane, Demo API, Tek Kapı ve TekSifre istemcileri ekranda görünmez,
  POST ile istense bile reddedilir ve kural onlara uygulanmaz (tabloya elle satır yazılsa bile).
- **Tek karar noktası: `BolumErisimi` servisi.** Kural: kişinin, istemcinin genel `izinliRoller` listesinde olan ve kendi
  bölümü için kapatılmamış en az bir rolü varsa girer; yoksa girmez. Kullanıcının bölümü kendi kaydındaki `Fakulte` ve
  `Bolum` alanlarıdır (boşsa kural uygulanmaz). `izinliKullaniciAdlari` listesinde adı geçen kişi kısıttan etkilenmez
  (otomasyonların bu listesi boştur; mevcut kuralın aynısı korunur). Servis üç yerde kullanılır: (a) `IstemciErisimi`:
  authorize (`GET` ve onay `POST`), token ve refresh token isteği; (b) Uygulamalarım kartları (erişimi olmayan kart
  gizlenir); (c) yönetim ekranındaki "etkilenen kişi" sayımı (aynı `Gecerli` işlevi).
- **Yetki.** Ekran `BolumYonetimSayfasi` tabanındadır: "BolumBaskani" politikası her GET ve POST'ta (güncel başkanlık,
  kullanıcı kaydında bölüm, 15 dk `auth_time`). İstekten yalnızca `client_id` ve `rol` gelir; fakülte ve bölüm başkanın
  kendi kaydından alınır; her ikisi de sunucuda doğrulanır.
- **Kilitli roller (kapatılamaz): `bolum_baskani` ve `fakulte_sekreteri`.** `bolum_baskani`: başkanın kendi bölümünün
  yönetimini ve ilgili otomasyonları kaybetmesini önler (ve başkan her zaman en az bir açık rolle kalır).
  `fakulte_sekreteri`: fakülte kapsamlı bir görevdir; bölüm başkanının yetkisi bölümle sınırlıdır. Başka bir rol kilitlenmedi:
  hiçbir otomasyonun işleyişi belirli bir tek role bağlı değildir (menü yetkisi otomasyonda kalır) ve her otomasyonda
  başkan veya fakülte sekreteri açık kalır (İŞKUR hariç; orada başkan zaten yoktur, bölüm kullanmıyorsa tümünü kapatabilir).
  Kilit sunucuda da uygulanır (kapatma isteği reddedilir; kural işlevi kilitli rolleri hiçbir zaman kapalı saymaz).
- **Açık oturumlar.** Kapatma anında, rolün kapanmasıyla o otomasyona erişimini **tamamen** kaybeden kişilerin (başka açık
  rolü kalmayanların) o istemcideki açık oturumları `IstemciOturumlari` üzerinden kapatılır: o istemcinin
  `backchannel_logout_uri` adresine kişinin her açık oturumu (sid) için `logout_token` gider, kayıt kapatılır; o
  istemciye bağlı ad-hoc yetkilendirmeler ve token'lar (refresh dahil) iptal edilir. Kişinin başka uygulamalardaki
  oturumları, onay kaydı ve kimlik sunucusu oturumu **açık kalır**. Erişim yeniden açıldığında hiçbir oturum kapatılmaz.
  Karar her authorize/token/refresh isteğinde yeniden verildiği için BCL ulaşmasa bile bir sonraki token yenilemesi
  (`invalid_grant`) ve yeni giriş reddedilir.
- **Reddin gösterimi.** Bölüm kısıtı yüzünden reddedilen kişi mevcut "Erişim reddedildi" ekranını **403** ile görür ve yalnızca
  şu cümleyi okur (R23'te düzeltildi: sitenin "sen" hitabıyla; genel "Bu sayfayı açma yetkin yok" cümlesi çıkmaz, ikisi çelişirdi): "Bölümün bu uygulamaya erişimi kapattı. Bilgi için bölüm başkanlığına başvur." Kısıtsız retlerde
  (rol yok vb.) davranış ve metin aynıdır (`error=access_denied`, kısıt cümlesi yok). Denetim: mevcut `IstemciErisimiReddedildi`, ayrıntıda
  `neden=bolum_kisiti`.
- **Menü yetkisi değişmez.** Kişi birden çok role sahipse ve en az biri açıksa uygulamaya girer; otomasyonun içindeki menü
  kendi (tüm) rollerine göre görünür: kısıt giriş kapısıdır, menüyü daraltmaz.
- **Denetim.** Yeni olaylar `BolumErisimKapatildi`, `BolumErisimAcildi` (ayrıntı: `client_id`, `rol`, `bolum`, `fakulte`,
  kapatılan oturum sayısı, etkilenen kişi); retler `BolumYonetimReddedildi` + `neden`.

## Açılışta migration denetimi (R23, tasarım notu)

- **Sorun.** Veritabanında uygulanmamış migration varken kimlik sunucusu açılıyor, tablo yok hatası ilk ilgili istekte veya arka plan
  hizmetinde (ör. denetim yazımı) çıkıyordu; sistem "çalışıyor" görünüp bozuktu.
- **Karar.** Kimlik sunucusu `builder.Build()`'den hemen sonra, hiçbir hosted service başlamadan, bekleyen migration'lara bakar
  (`GetPendingMigrationsAsync`); varsa adlarıyla ve çözümle (`python start.py --kurulum` veya `dotnet run --project src/Selcuk.Identity
  -- --migration-uygula`) Türkçe mesaj yazar, `LogCritical` kaydı düşer ve 3 koduyla çıkar. Bağlanılamazsa 4. `dotnet-ef` gerekmez
  (dotnet-ef araçları `Build()` sonrası kodu çalıştırmaz, bu yüzden denetim araç komutlarını etkilemez).
- **Testlerden ayrım.** Denetim `Database.IsSqlServer()` iken çalışır. Test fabrikaları SQLite + `EnsureCreated` kullanır; migration geçmişi
  tablosu olmadığından hepsi "bekleyen" görünürdü. Ayrı bir ayar değil sağlayıcı ayrımı seçildi: yanlış açılma/unutulma riski yok, üretimde
  kapatılamaz. Test (`MigrasyonKomutlariTests`) fabrikanın `Gerekli` = false olduğunu ve denetim çalışsaydı bekleyen göreceğini sabitler.
- **Komut satırı.** `--migration-durumu` (0 güncel, 3 bekleyen var, 4 bağlanılamadı), `--migration-uygula` (`Database.Migrate()`; 0, 4, 5),
  ikisi birlikte 2. İşini yapıp çıkar, web sunucusu başlamaz. Mantık `IMigrasyonKaynagi` arkasındadır: testler sahte kaynakla kodları
  denetler, gerçek LocalDB doğrulaması elle yapılır (CURRENT_STATE).
- **start.py.** Ön kontrol `--migration-durumu`nu çalıştırır; bekleyen varsa sistem başlatılmaz. `--kurulum` bekleyenleri uygular,
  `--kurulum --deneme` yalnızca durumu sorar ve "uygulanacak" der (veritabanını değiştirmez). 4 kodu ayrı mesajdır (LocalDB). Diğer
  seçeneklerin davranışı değişmedi. `veritabani_kontrol` kimlik sunucusunun okuduğu `ConnectionStrings__SelcukSSO` ortam değişkenini de
  dikkate alır (geçici veritabanı doğrulaması için).
- **Erişim reddi metni.** Site "sen" hitaplıdır ("yetkin yok", "başvur"). Bölüm kısıtı reddinde genel cümle çıkmaz (kısıtla çelişirdi);
  yalnızca "Bölümün bu uygulamaya erişimi kapattı. Bilgi için bölüm başkanlığına başvur." çıkar. Diğer retlerde metin aynıdır.
