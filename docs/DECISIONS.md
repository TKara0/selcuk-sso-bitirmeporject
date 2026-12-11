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
| ~~Personel e-postası–sicil eşleşmesi varsayımı (adın ilk harfi + soyadı)~~ **R26'da kaldırıldı**: API 2.1.0 personel e-postasını veriyor; personelin kimliği küçük harfli e-postadır (aşağıda "Fakülte test API 2.1.0"). Bölüm adından sondaki " Bölümü" atılması (eski veride) korunur | API e-posta alanı vermiyordu; kural belgelenmiş tek örnekten çıkarılmıştı | Çakışmada ilk kişiyi seçmek → yanlış kimlik ve yetki | – |
| Yerel şifresi olmayan (kurumsal) hesaba şifremi unuttum bağlantısı gönderilmez, sıfırlama bağlantısı kabul edilmez, şifre değiştirme sayfası kapalıdır (kullanıcı onayı, 2026-12-03) | Bu sayfalar açık kalsaydı kurumsal hesaba yerel şifre atanabilir, hesap API'ye sorulmadan (API'de kapatılsa bile) kullanılabilirdi | Sayfaları açık bırakmak (reddedildi) | `PasswordHash` boş hesaba hiçbir yoldan yerel şifre yazılmaz; şifremi unuttum yanıtı yine aynıdır |
| Kurumsal hesapta 2FA'yı kapatma ve kurtarma kodlarını yenileme, mevcut şifreyi fakülte API'sine sorar (kullanıcı onayı, 2026-12-03) | Bu işlemler şifre + TOTP ister; yerel özet olmadığı için her deneme "yanlış" sayılıyor, kullanıcı 2FA'yı hiç kapatamıyor ve hesabı kilitleniyordu | Yalnızca TOTP istemek (güvenlik gevşer); formları gizlemek (2FA geri alınamaz) | Şifre saklanmaz; servis yokken işlem yapılmaz ve deneme sayılmaz; yanlış şifre yerel hesaptaki gibi sayılır |
| "Melez" veri kaynağı (`VeriKaynagi:Mod`): kişi bilgisi fakülte test API'sinden, uygulamanın iş kayıtları örnek veriden; yalnızca Danışmanlık, Mezuniyet durumum ve Demo OBİS anasayfası. Sicil/ogrenci_no yoksa Mock davranışı | Kurumsal kullanıcının ekranları boş kalmasın; `Api` modu bizim sözleşmemizi bekler, fakülte API'si ona uymaz | Fakülte API'sini `Api` modu saymak (sözleşme uymuyor); bütün otomasyonları bağlamak (kapsam dışı) | API'ye yalnızca GET; hata ekranı çökertmez; `Mock` ve `Api` modları değişmez; API'den okunacak kimlik yalnızca token'daki claim'den |
| `personel_eposta` (R26'ya kadar `sicil`) ve `ogrenci_no` kullanıcı claim'i (AspNetUserClaims, şema değişmedi) yalnızca `profile` kapsamıyla id_token ve userinfo'da; **access token'da yok** | Küçültülmüş access token kararı (I3) korunur; claim'i yalnızca arayüz uygulaması kullanır | Access token'a eklemek → kaynak sunucuları ve loglar kişisel bilgi görür | Her kurumsal girişte yenilenir; yerel hesapta yoktur; eski `sicil` claim'leri silinmez, yazılmaz |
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
`Rol`, `AtayanKullaniciId`, `AtamaZamaniUtc`; (`Fakulte`, `Bolum`, `Sicil`, `Rol`) benzersiz. **R26:** anahtar
e-postadır (`Eposta` sütunu, (`Fakulte`, `Bolum`, `Eposta`, `Rol`) benzersiz); `Sicil` yalnızca eski kayıtlarda kalır. `Fakulte`, aynı adlı
bölümlerin karışmaması için vardır. Yabancı anahtar yok: atayan silinse de atama ve denetim izi kalır.

**Rollerin girişte birleşmesi.** Kurumsal personelde: API'den hesaplanan roller → `EkRoller` (eski kural: tümü
geçerli değilse hiçbiri) → tablodaki atamalar. Tablodan yalnızca atanabilir listedeki roller, kişinin o anki fakülte
ve bölümüyle eşleşenler ve `RolDogrulayici`'dan tek tek geçenler eklenir (elle yazılmış bir `bolum_baskani` satırı
yok sayılır; kişi bölüm veya tür değiştirdiyse eski atama uygulanmaz). Atama anında kişinin kaydı varsa rol
`RolDegisikligiIslemi` ile hemen uygulanır (oturumlar kapanır, Back-Channel Logout).

**Yetki kontrolü.** `BolumBaskani` politikası üç ayrı şart ister: (1) güncel kaynakta başkanlık (yerelde
`AspNetUserRoles`; kurumsalda `AspNetUserRoles` ve canlı yapılandırmadaki `EkRoller:<e-posta>` veya (R26) fakülte
API'sinin `/ayarlar`'ındaki başkan e-postası), (2) kullanıcı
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
- **Adres ve çerez gevşemez.** (R24'te uyum modu için değişti: aşağıdaki "TekSifre yerine geçme" bölümü; mod kapalıyken
  bu madde aynen geçerlidir.) Kimlik sunucusu adresi, https ve `Secure` çerez aynı kalır. Tek gevşetme: uyum modunda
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

## TekSifre yerine geçme (R24, tasarım notu)

Amaç: kitle yazılmış her uygulama (.NET paketi, Node paketi, kitin test aracı) **hiçbir ayarı değiştirilmeden** yerel
TekSifre yerine bu sunucuyla çalışsın. R21'de Authority'nin `https://localhost:5001` yapılması gerekiyordu; Node paketi
issuer'ı sonda `/` olmadan birebir karşılaştırdığı için R21 sunucusuyla hiç çalışamıyordu.

### HTTP kararı ve sınırları

Kullanıcı kararı: uyum modunda sunucu yerel TekSifre gibi `http://localhost:5000`'de çalışır. **HTTP yalnızca üç koşul
birlikte sağlanınca** kabul edilir: uyum modu açık, ortam Development (testlerde Testing), adres loopback
(`TekSifreAyarlari.AdresiDogrula`; başka her durumda açılış durur). Bu koşullarda değişenler ve yalnızca onlar:
- Kestrel yalnızca `TekSifreUyum:Adres`'i dinler; `UseHttpsRedirection` çalışmaz.
- OpenIddict sunucusunda `DisableTransportSecurityRequirement` (adres http ise).
- Oturum, antiforgery ve `CookiePolicy` çerezlerinde `Secure` ilkesi `Always` yerine `SameAsRequest`.
- Bizim uygulamalarımızda `RequireHttpsMetadata` yalnızca Authority loopback http ise kapalıdır. Authority, start.py ve
  run-all'ın verdiği `Kimlik__Authority` ortam değişkeninden gelir; appsettings değişmez.

Değişmeyenler: CSP, istek sınırları, kilit, token doğrulaması, PKCE, `form_post` kapalılığı ve mod kapalıyken bütün
davranış. Gerekçe: yalnızca yerel makinedeki geliştirme trafiği; ağdan erişilemez (Kestrel `ListenLocalhost`), üretimde
açılamaz.

### Issuer

Yerel TekSifre'nin issuer'ı `http://localhost:5000`'dir (sonda `/` yok; ölçüldü). OpenIddict ise kök issuer'ı her zaman
`/` ile yazar. Uyum modunda OpenIddict'in genel işleyici modeliyle yalnızca **yayınlanan** değer değiştirilir
(`TekSifre/TekSifreIssuer.cs`): üç `Custom` işleyici, OpenIddict'in kendi adımlarından hemen sonra çalışır.
- Keşif: `AttachIssuer`'dan sonra.
- Token: `AttachTokenMetadata` ile imzalama arasında.
- Yetkilendirme yanıtının `iss`'i: `Authentication.AttachIssuer`'dan sonra.

Back-Channel Logout ve initiate_login aynı değeri `YayinlananIssuer`'dan alır.

Gelen token doğrulamasına dokunulmadı: OpenIddict (sunucu ve doğrulama) kök issuer'da `/`'lı ve `/`'suz biçimi zaten eş
sayar (RFC 3986 §6.2.3). Refresh, `id_token_hint`, userinfo ve şart okuma ucunun makine token'ı testlerle doğrulandı.
Mod kapalıyken işleyiciler hiçbir şey yapmaz; issuer `https://localhost:5001/` kalır (mevcut test değişmedi).

### Devralma ve rol atamaları

- **Devralma:** kitin 11 `client_id`'sinden beşi bizimkilerle aynıdır (`iskur-otomasyonu`, `intibak-otomasyonu`,
  `staj-otomasyonu`, `mezuniyet-otomasyonu`, `mudek-otomasyonu`). Uyum modunda dosya kazanır: bizim tanımımız o
  açılışta kaydedilmez ve tek satır uyarı yazılır. Devralınan istemci `client_credentials` ve şart kapsamı almaz, R22
  ekranında görünmez. Mod kapalı veya dosyasız ilk açılışta tanım koddaki hâline birebir eşitlenir (`BaslangicVerisi`
  her açılışta zaten tam günceller).
  - **Bilinçli daraltma:** yalnızca 11 bölüm otomasyonu devralınabilir. Demo OBİS, Demo Yemekhane, Tek Kapı ve Demo API
    için R21'deki "açılış durur" kuralı (ve onu sabitleyen test) aynen kalır.
- **`TekSifreUyum:RolAtamalari`:** kitin yönetici rollerini (kodda tutulan liste), dosyaların `yeniRoller`'ini ve
  `SistemYoneticisi`'ni gerçek kullanıcılara kullanıcı adı veya sicille verir. Katalog ve kullanıcı türü rolleri
  verilemez, bilinmeyen rol açılışı durdurur. Her girişte `teksifre_rol` olarak eşitlenir. Rol kataloğu (15 rol)
  değişmedi ve bu roller bizim istemcilerimize gitmez.

### Yerel TekSifre ile bizim aramızdaki farklar

2026-12-11'de yerel TekSifre (v0.3.2) ve uyum modundaki bu sunucu aynı istemcilerle ve aynı demo kullanıcılarla ölçüldü.
- **Kullanıcılar:** akademik1, baskan1, 231101001, idari1.
- **Karşılaştırılan:** keşif belgesi, id_token ve access token başlıkları ile claim'leri, userinfo, logout_token.
- **Kaydedilen:** yalnızca yapı, claim adları ve değer türleri; token ve sır kaydedilmedi.

"Kapandı": R24 ile aynı hâle geldi. "Bilerek farklı": kitin paketleri ve test aracı etkilenmez (uçları keşiften okurlar;
access token'ı yalnızca userinfo için kullanırlar).

| Konu | Yerel TekSifre | Bu sunucu (uyum modu) | Durum |
|---|---|---|---|
| Adres | `http://localhost:5000` | `http://localhost:5000` | Kapandı (R24) |
| `issuer` (keşif, id_token, access token, kod yanıtı `iss`, logout_token) | `http://localhost:5000` (sonda `/` yok) | Aynı | Kapandı (R24; önceden `https://localhost:5001/`) |
| İmza | RS256, `kid`; id_token `typ` JWT, access token `at+jwt`, logout_token `logout+jwt` | Aynı; başlıkta ek olarak `x5t` | Kapandı (fazlası zararsız) |
| Giriş akışı | authorize → `/giris` (form) → authorize → dönüş (`code`, `state`, `iss`) | Aynı adımlar | Aynı (R21) |
| Giriş formu alanları | `ReturnUrl`, `Reauthenticate`, `UserName`, `Password`, antiforgery | `Reauthenticate` yok | Bilerek farklı (yeniden kimlik doğrulama `prompt=login` ile) |
| Token yanıtı | `access_token`, `expires_in`, `id_token`, `scope`, `token_type` | Aynı | Aynı |
| id_token claim'leri | `sub`, `aud`, `exp`, `iat`, `auth_time`, `nonce`, `sid`, `amr` (dizi), `at_hash`, profil, `email_verified` (boolean), `role` (dizi), `user_type`, `title`, `student_no`/`personnel_no`, `department` | Aynı küme; `auth_time` yok; ek olarak `azp` ve OpenIddict'in `oi_*` claim'leri | Bilerek farklı (`auth_time`'ı kit kullanmıyor; eklenince bizim istemcilerimizin token'ı da değişirdi) |
| userinfo | Profil + `role` dizisi + `kurum` claim'leri | Aynı | Aynı |
| Access token | `iss`, `sub`, `aud` (= client_id), `client_id`, `scope`, `sid`, `jti`, `iat`, `exp` | `aud` yok (kaynak sunucusu yok), ek `role` ve `oi_*` | Bilerek farklı (kit access token'ı doğrulamaz; bizde access token kaynak sunucusu için) |
| logout_token | `iss`, `aud`, `iat`, `exp`, `jti`, `sub`, `sid`, `events`; form gövdesi | Aynı + `nbf` | Kapandı (fazlası zararsız) |
| Uç adları | `/connect/endsession`, `/connect/revocation`, `/.well-known/jwks.json`, `/connect/introspect` | `/connect/logout`, `/connect/revoke`, `/.well-known/jwks`, introspection yok | Bilerek farklı (keşifte ilan edilir; kit keşiften okur) |
| `response_modes_supported` | `query`, `form_post` | `query`, `fragment` | Bilerek farklı (form_post CSP'yi gevşetmeyi gerektirir) |
| `token_endpoint_auth_methods_supported` | `client_secret_basic`, `client_secret_post`, `none` | `client_secret_post`, `client_secret_basic`, `private_key_jwt` | Bilerek farklı (açık istemci sırsız çalışır; liste OpenIddict'in) |
| `grant_types_supported`, `scopes_supported` | code, refresh; 6 kapsam | + `client_credentials`; + bizim API kapsamlarımız | Bilerek farklı (bizim otomasyonlarımız için) |
| `prompt_values_supported`, `ui_locales_supported` | `none login consent`; `tr` | + `select_account`; `ui_locales` ilan edilmez | Bilerek farklı (arayüz zaten Türkçe) |
| Demo verisi | akademik1'de `title` yok; idari1'de `department` (birim adı) var | akademik1'de `title` var; idari1'de `department` yok (bölümü yok) | Bilerek farklı (örnek veri; claim türleri aynı) |
| Birden çok istemci dosyası | `--istemci "a;b"`, `istemciler` klasörü | Tekrarlanabilir `--istemci`/`--teksifre`, klasör (kendisi + bir alt düzey) | Kapandı (R24; biçim farklı, işlev aynı) |
| Yönetim paneli | `/yonetim` (`yonetici`) | Yok (`yonetici` yalnızca `SistemYoneticisi` rolü) | Bilerek farklı |
| Kitin test aracı, varsayılan argümanlar | 9/9 (iki örnek) | 9/9 (iki örnek) | Kapandı (R24) |

### R25: uyum modunda bizim özelliklerimiz, demo parola eşitlemesi, paket yamaları

- **Tek "yerel http" kuralı** (`Selcuk.Istemci.Ortak/YerelHttpAdresi`): `LoopbackMi` (http, loopback host, kullanıcı
  bilgisi yok) ve `GelistirmedeKabulMu` (+ uygulamanın kendi ortamı Development). "Uygulamalarım" bağlantısı
  (`KimlikSunucusuBilgisi.Koku(authority, ortam)`; `AddSelcukSSO` ortamı `IHostEnvironment`'tan alır) ve bölüm şartı
  okuması (`BolumSartAyarlari.Oku(configuration, ortam)`) loopback http'yi yalnızca `GelistirmedeKabulMu` ile kabul eder.
  Ortamsız `Koku(authority)` eskisi gibidir (https veya http://127.0.0.1); mevcut testler bunu sabitler. Kök neden:
  `KimlikSunucusuBilgisi.Koku` http'yi yalnızca `127.0.0.1` host'unda kabul ediyordu; `localhost:5000` reddediliyordu ve
  şart okuması aynı işlevden adres aldığı için kapanıyordu. `RequireHttpsMetadata` R24'teki gibi ortama bağlanmadı (yalnızca
  loopback http'de kalkar; ASP.NET loopback olmayan http Authority'yi zaten reddeder); Demo.Api aynı yardımcıyı
  `Compile Include` ile derler (proje referansı eklenmedi).
- **Demo parola eşitlemesi** (`TekSifreBaslangici.DemoParolalariniEsitleAsync`): R13'teki gösterim hesabı eşitlemesinin
  karşılığı; uyum modu + Development + DemoParola. TekSifre demo hesabı = kullanıcı adı ve ad soyadı demo tanımıyla aynı
  (migration olmadan işaret yok; aynı adla elle açılmış hesap etkilenmesin diye ad soyad da karşılaştırılır). Bizim test
  ve gösterim hesaplarımız, ölçüm kullanıcıları, şifresiz veya dış girişli (kurumsal) hesaplar atlanır.
  `SifreDegisikligi.SifirlandiAsync(..., kilidiAc: false)`: oturum/token kapatma, denetim kaydı ve e-posta aynı; kilit ve
  sayaç değişmez. Günlükte yalnızca sayı.
- **Paket yamaları:** `Microsoft.AspNetCore.Identity.EntityFrameworkCore` 10.0.13 → 10.0.16 (GHSA-47j5-f64q-w7xc; dolaylı
  `Microsoft.Extensions.Identity.Core`/`.Stores` da 10.0.16). `Microsoft.Bcl.Cryptography` 10.0.2 (Microsoft.IdentityModel.Tokens
  8.19.2 üzerinden dolaylı; GHSA-jhxf-6qff-p2jg) için Identity, Istemci.Ortak ve Demo.Api'ye doğrudan 10.0.16 referansı;
  bu projeleri referans alan her proje aynı sürümü çözer. Uyarı bastırılmadı (`NoWarn`/`NuGetAudit` yok).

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

## Fakülte test API 2.1.0 (R26, tasarım notu)

Fakülte test API'si 2.1.0'a geçti; uçlar ve alanlar değişti, eski uçlar 404 verdiği için kurumsal giriş "servise
ulaşılamıyor" diyordu. Sözleşme ve eski → yeni uç tablosu: [api-sozlesmeleri/fakulte-test-api.md](api-sozlesmeleri/fakulte-test-api.md).

**Etkilenen ekranlar ve roller.** Kimlik sunucusu: kurumsal giriş (personel ve öğrenci), Bölüm yönetimi kişi listesi
ve görev atamaları (bölüm başkanı), her istekteki başkanlık denetimi (R19 politikası). Melez otomasyonlar: Danışmanlık
(danışman: Öğrencilerim, Görüşme notları; öğrenci: Danışmanım; bölüm başkanı: Danışman atama), Mezuniyet (komisyon:
adaylar; bölüm sekreteri: dekanlık listesi; fakülte sekreteri: gelen listeler; öğrenci: Mezuniyet durumum), ÇAP-Yandal
(öğrenci başvurusu; koordinatör ve başkan listeleri), Lisans Projeleri (başkan: eşleştirme), Bölüm Kurul (kurul üyesi
ve başkan: gündem, oylama, toplantılar), Demo OBİS Anasayfa (öğrenci). Yerel hesaplar ve Mock/Api modları etkilenmez.

| Karar | Neden | Reddedilen | Sınır |
|---|---|---|---|
| Personelin kimliği **küçük harfli e-postadır** (`AspNetUserLogins` anahtarı, `personel_eposta` claim'i, `EkRoller` ve görev atamalarının anahtarı); sicil kuralı kaldırıldı | API sicili vermiyor, e-postayı veriyor | E-postadan sicil türetmek (artık kaynağı yok) | Eski `sicil` claim'leri silinmez, yenilenmez; `EkRoller`'de sicil anahtarı açılışı durdurur (Türkçe hata) |
| Personel `/ayarlar`'da başkan olarak veya (danışmansa, `GET /danisman/{eposta}` 200) bölüm danışman listesinde **tam olarak bir bölümde** bulunmalıdır | API'de personel listesi yok; kişinin bölümü yalnızca bu iki yerden anlaşılır | Bulunamayanı bölümsüz kabul etmek → kapsam ve rol hesaplanamaz | Danışman ve başkan olmayan personel kurumsal hesapla giremez ([KNOWN_ISSUES](KNOWN_ISSUES.md) R42); iki bölümde görünen reddedilir |
| Başkanlık **iki kaynaktan birleşir**: `/ayarlar`'daki `bolum_baskani_eposta` (o bölüm için, bölüm adı `FakulteKurallari.BolumAdi` ile) ve `KurumsalHesap:EkRoller` | API artık başkanı söylüyor; yapılandırma gösterim ve geçiş için geçerli kalmalı | Yalnızca API (yapılandırma eşlemesi bozulur); yalnızca yapılandırma (API bilgisi boşa gider) | `/ayarlar` 5 dk önbellekte (`KurumsalAyarKaynagi`); API kullanılamazsa API kaynaklı başkanlık **verilmez** (fail-closed, hata 30 sn hatırlanır), yapılandırmadaki geçerli kalır; R19 politikası her istekte bu birleşik kaynağa bakar |
| Hata ayrımı: sorgu ucunda 404 = "kayıt yok" (hata değil); ağ hatası, zaman aşımı, 5xx = "ulaşılamıyor"; 422 ve diğer beklenmeyen kodlar, sözleşmeye uymayan gövde = **"sözleşme uyuşmuyor"** (ayrı log, kullanıcıya genel mesaj) | Eski istemci 404'ü de "ulaşılamıyor" sayıyordu; sözleşme kırılması kesintiyle karışmasın | Her hatayı tek mesajda toplamak | Ayrıntı (kod) yalnızca günlükte ve denetimde (`tur=`); şifre ve gövde hiçbir yere yazılmaz |
| TekSifre uyum modunda `personnel_no` yalnızca eski `sicil` claim'inden gelir; sicili olmayan (2.1.0 sonrası) kurumsal personelde **verilmez** | Değer yok; e-postadan numara uydurmak yanlış bilgi olur | E-postayı `personnel_no` diye vermek | `personel_eposta` TekSifre istemcilerine gitmez; TekSifre claim kümesi değişmedi |
| Öğrenci kurumsal girişi **kapalı** (`KurumsalHesap:OgrenciGirisi=false`); öğrenci e-postası API'ye gönderilmez, ayrı mesaj | E-posta → öğrenci numarası kuralı API belgesinde açıkça yazılı değil, `TEST_VERILERI.md` yok | Örnekten (`233301905@ogr…` ↔ `/ogrenci/233301905`) kural çıkarmak (tahmin) | Kural belgelenince ayar açılır; kod yolu testlerde açık ayarla sınanır. R27: kural ayrı bir ayar oldu (aşağıda) |
| Mezuniyet: `mezun_olabilir` kalktı; aday **4. sınıf ve üstü**, uygunluk API'deki AKTS ve GANO'nun öğrencinin bölüm şartlarıyla (gereken AKTS, GNO alt sınırı) karşılaştırılması | API yalnızca ham alanları veriyor | Uygunluğu "bilgi yok" bırakmak | 4. sınıf kuralı varsayımdır (dört yıllık lisans); AKTS artık API'den |
| Danışmanlık: danışman kimliği e-posta; AKTS API'den; Bölüm Kurul üyeleri ve Lisans hocaları "bölüm danışmanları" | API yalnızca danışmanları listeliyor | Eski akademik personel listesini taklit etmek | Öğrencisi olmayan öğretim elemanı görünmez; ekranlarda not |
| Görev atamaları e-postayla: tek migration `BolumGorevAtamaEpostasi` (`Eposta` sütunu, iki süzgeçli benzersiz indeks). Eski sicil kaydı, sicil claim'i tek bir kurumsal e-postaya bağlanabiliyorsa taşınır | Kurumsal kişi artık e-postayla tanınıyor | Eski kayıtları silmek | Eşlenemeyen kayıt silinmez; Eposta boş kalır, ekranda görünmez ve hiçbir kişiye uygulanmaz |


## Teslim öncesi temizlik (R27, tasarım notu)

| Karar | Neden | Reddedilen | Sınır |
|---|---|---|---|
| Öğrenci e-posta → numara kuralı **yapılandırmayla**: `KurumsalHesap:OgrenciNoKurali` = `Yok` (varsayılan) veya `EpostaYerelKismi`. Öğrenci girişi yalnızca `OgrenciGirisi=true` **ve** `OgrenciNoKurali=EpostaYerelKismi` iken çalışır; biri eksikse eskisi gibi "şu an kapalı" mesajı ve API'ye istek yok | Hocadan `TEST_VERILERI.md` gelmeyecek; kural belgelenince tek ayarla açılabilsin, varsayılan davranış değişmesin | Kuralı `OgrenciGirisi`'ne gömmek (R26'daki gibi; açmak tahmini de açardı) | Selçuk'ta öğrenci e-postası `numara@ogr.selcuk.edu.tr` biçimindedir; kural bu varsayıma dayanır ve gerçek test hesabıyla doğrulanmamıştır |
| `EpostaYerelKismi`: yerel kısım tamamen ASCII rakam ve 5-15 hane (API'nin `/ogrenci/{ogrenci_no}` kalıbı) ise öğrenci numarasıdır; değilse giriş **API'ye hiç sorulmadan** reddedilir (genel mesaj, denetim `neden=kisi-bulunamadi`) | Numaraya çevrilemeyen adresin şifresi dış servise gönderilmesin | Önce şifreyi doğrulayıp sonra reddetmek | Sıra: `POST /hesap/dogrula` true → `GET /ogrenci/{no}` 200 (404 → ret) → `EngelliOgrenimDurumlari` (engelliyse ret, `KurumsalGirisEngellendi`). Engelli liste hâlâ 2.0 değerleri (KNOWN_ISSUES R43) |
| Yardımcı betikler (`scripts/ekran-goruntuleri.mjs`, `scripts/olcum-calistir.ps1`) uygulamaları `run-all.ps1 -ArkaPlan` ile başlatır ve **yalnızca PID kaydından** (`logs/run-all.pids`, `durdur-hepsi.ps1`) kapatır; bitişte portları denetler | Komut satırı eşleştirmesi kapatma komutunu çalıştıran powershell'in kendisini de yakalıyor ve onu öldürüyordu (R26'da "0 pencere") | Eşleştirmeye `$PID` istisnası eklemek (kullanıcının aynı anda açtığı pencereleri ayırt etmez) | Kayıtta hâlâ çalışan süreç varsa (kullanıcının kendi `-ArkaPlan` çalıştırması) betikler başlamaz; uygulama çıktıları `logs/<ad>.log`'a yazılır (pencere açılmaz) |
| Aynı betikler migration'ı kimlik sunucusunun `--migration-uygula` seçeneğiyle uygular (0 tamam, 4 bağlanılamadı, 5 uygulanamadı; ayrı Türkçe mesaj) | `dotnet ef` aracına bağımlılık ve açılış denetimiyle aynı yol | `dotnet ef database update` | Ekran görüntüsü betiği geçici veritabanını sonda hâlâ `dotnet ef database drop` ile siler (`dotnet tool restore` bunun için kalır); ölçüm betiği yapılandırılmış veritabanına uygular (`python start.py --kurulum` ile aynı adım) |
| TekSifre kitinin dosyaları (nupkg, tgz, test aracı), örneklerin derleme çıktısı ve `node_modules` **deponun dışında**: `%LOCALAPPDATA%\selcuk-sso\teksifre` (`-KitKlasoru` veya `SELCUK_TEKSIFRE_KIT` ile değişir). .NET örneği paketi `Directory.Build.props`'taki `RestoreAdditionalProjectSources` ile bulur ve `ArtifactsPath`'e derlenir; Node örneğinin kaynağı (`sunucu.mjs`, `package.json`: `file:teksifre-client-0.1.0.tgz`) kur.ps1 ile oraya kopyalanıp orada kurulur | Kitin lisansı gereği dosyaları depoya girmemeli; `.gitignore` tek güvenlik önlemi olmamalı | nuget.config'te sabit yerel yol; `NODE_PATH` (ESM'de çalışmaz) | Varsayılan dışında klasör seçilirse sonraki `dotnet run`'larda da `SELCUK_TEKSIFRE_KIT` verilmeli; depodaki `sunucu.mjs` değişirse `kur.ps1` yeniden çalıştırılır. `.gitignore` satırları güvenlik ağı olarak kaldı |
