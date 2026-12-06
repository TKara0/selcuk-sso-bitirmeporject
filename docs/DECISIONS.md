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
