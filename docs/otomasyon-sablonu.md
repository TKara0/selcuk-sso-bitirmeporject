# Otomasyon şablonu

Bilgisayar Mühendisliği Bölümü'nün 11 otomasyonu ayrı web uygulamalarıdır ve aynı şablonla kurulur:
`src/Selcuk.Otomasyon.Ortak` (Razor Class Library). İlk örnek Staj Otomasyonu'dur (`src/Selcuk.Otomasyon.Staj`,
https://localhost:5302); İntibak (5301), Etik Kurul (5303), Mezuniyet (5304), Bölüm Kurul Karar (5305), Öğrenci
Danışmanlık (5306), İŞKUR (5307), MÜDEK (5308), Lisans Projeleri (5309), Sınav Başarısı Analizi (5310) ve ÇAP-Yandal
(5311) aşağıdaki ortak parçaları da kullanır; 11 otomasyonun hepsi bu şablonla eklendi. Portlar ve `client_id`'ler: [mimari.md > Port ve istemci düzeni](mimari.md#port-ve-istemci-düzeni).
Roller ve plan matrisi: [roller.md](roller.md).

## Şablon ne verir

`Program.cs` iki satırdır:

```csharp
builder.Services.AddSelcukOtomasyon(builder.Configuration, StajOtomasyonu.Ayarla);
var app = builder.Build();
app.UseSelcukOtomasyon();
```

- **`AddSelcukOtomasyon`** (servisler, tek çağrı): `AddSelcukSSO` (çerez + OIDC, code + PKCE, userinfo, token yenileme,
  Back-Channel Logout alıcısının servisleri), oturum biletinin sunucu tarafında saklanması (`SunucuTarafliOturum`
  seçeneğiyle açılan `OturumBiletDeposu`, artık `Selcuk.Istemci.Ortak`'ta; Demo OBİS ve Demo Yemekhane de açar:
  bilet ve token'lar Data Protection ile şifreli olarak `IDistributedCache`'te, çerezde yalnızca anahtar. Geliştirmede
  bütün uygulamalar localhost'ta olduğundan tarayıcı her isteğe hepsinin çerezlerini gönderir; token'lı çerezler
  birkaç uygulamadan sonra Kestrel'in 32 KB başlık sınırını aşıyordu, HTTP 431. Sınır yükseltilmedi. Kaydın süresi
  çerezin bitişiyle aynıdır (kayan sürede yenilenir), bitişi geçmiş kayıt okununca silinir; çıkışta ve Back-Channel
  Logout'ta (`Selcuk.Istemci.Ortak`'ın `IOturumIptalDinleyicisi`'yle, sid veya sub dizininden) hemen silinir.), rol
  tabanlı menü ve menüden türetilen sunucu tarafı yetki, Razor Pages,
  veri kaynağı seçimi (`VeriKaynagi:Mod`, açılışta doğrulanır), Api modunun HTTP istemcisi ve otomasyona özgü ayarlar
  (`secenekler.Ayarlar<T>("Bolum")`: yönetmelik şartları gibi değerler `appsettings.json`'dan `IOptions<T>`'ye bağlanır,
  `T : IDogrulanabilirAyar`, geçersizse açılış durur; koda gömülmez, ekranda "Şart değerleri örnektir."). Tanım
  hatalıysa (ad/simge yok, menüde katalog dışı rol, aynı sayfa iki kez, veri kaynağı verilmemiş) açılış Türkçe bir
  hatayla durur.
- **`UseSelcukOtomasyon`** (istek hattı ve uç noktalar): güvenlik başlıkları (giriş isteyen sayfalarda `no-store`), her
  ortamda `/Hata` (stack trace yok; veri kaynağı hatasında 503 "Veri kaynağına şu an ulaşılamıyor", 401/403'te 403 "Bu
  verilere erişim yetkin yok"), durum kodu sayfaları (404, 400), HTTPS, statik dosyalar, kimlik doğrulama,
  yetkilendirme, Razor Pages ve `/signout-backchannel`. ASP.NET Core'da ara katman ve uç noktalar servis kaydında
  eklenemediği için ikinci bir çağrıdır. Önce **açılış denetimi** (`SayfaYetkiDenetimi`) çalışır: `Pages/` altında
  menüde olmayan ve kendi `[Authorize(Roles = …)]`'ını taşımayan (yalnızca "giriş yapmış olmak"la korunan veya
  `[AllowAnonymous]`) bir sayfa varsa uygulama "Menüde olmayan ve rol istemeyen sayfa var: …" hatasıyla açılmaz.
  İstisnalar açıkça `SayfaYetkiDenetimi.Istisnalar`'dadır: `/Index`, `/Giris`, `/GirisHatasi`, `/Hata`,
  `/ErisimReddedildi`, `/Cikis`, `/Profilim`.
- **Ortak sayfalar** (uygulama aynı yolda kendi sayfasını yazarsa onunki kullanılır): `/` (girişsiz tanıtım ve "Tek
  Şifre ile giriş yap"; girişte rollere göre karşılama ve kısayol kartları), `/Giris`, `/Cikis`, `/GirisHatasi`,
  `/ErisimReddedildi` ("Bu ekrana erişim yetkin yok", 403), `/Hata`, `/Profilim` (gruplu roller).
- **Düzen** `_OtomasyonDuzen` (`_SelcukDuzen`'in üstünde): üst çubukta uygulama adı ve simgesi (uygulamanın vurgu
  rengi) ve giriş yapmış kullanıcı için hesap menüsünün yanında **"Uygulamalarım"** bağlantısı (kimlik sunucusunun kök
  adresi, `Kimlik:Authority`'den `OtomasyonBilgisi.KimlikSunucusuKoku` ile türetilir; yalnızca https veya
  `http://127.0.0.1`, aksi hâlde bağlantı gösterilmez; aynı sekmede açılır, dar ekranda da görünür, betik gerekmez;
  `/ErisimReddedildi` ve `/Hata` ortak düzeni kullandığı için kendiliğinden gösterir), içeriğin üstünde sabit "Temsili ekran: gösterilen veriler örnektir, yapılan işlemler kaydedilmez." bandı,
  solda rol başlıklı menü (dar ekranda "Menü" düğmesi; betik kapalıysa açık), temsili işlem mesajı ve alt bilgide veri
  kaynağı rozeti ("Veri: örnek veri" / "Veri: API"). Stiller `otomasyon.css`'te (bu kütüphane); `selcuk.css`
  değiştirilmez. Firuze ve kapı işareti yalnızca kimlik öğelerinde (hesap menüsü, "Tek Şifre ile giriş yap").
  **Dar ekranda (600 px altı, R12) üst çubuk tek satırdır:** uygulama adı solda tek satırda kısaltılır (ellipsis; metin
  DOM'da tam kalır, ekran okuyucu tam adı okur), "Uygulamalarım" bağlantısı yalnızca ızgara simgesi olur (CSS ile çizilir;
  metin `font-size: 0` ile görsel olarak gizli ama erişilebilirlik ağacında durur, işaretleme ve CSP değişmez), hesap
  düğmesi sağa yaslanır; dokunma hedefleri en az 44x44 px. Geniş ekran görünümü değişmez. Testler `DarEkranUstCubuguDogrula`.
- **Menü ve yetki tek tanımdan:** her `MenuOgesi` başlık, sayfa yolu, kısa açıklama ve rolleri taşır. Kullanıcı
  rollerinden en az birine açık öğeleri, rol başlıkları altında (katalog sırasıyla) görür; birden çok rolü olan
  birleşimi görür. Aynı roller sayfanın yetki ilkesidir: menüde görünmeyen ekrana adresle gidilince
  `/ErisimReddedildi`. Menüde olmayan diğer sayfalar en az giriş ister; role bağlı bir sayfa menüde değilse kendi
  `[Authorize(Roles = …)]`'ını taşımalıdır; taşımazsa açılış denetimi uygulamayı durdurur (ortak sayfalar hariç).
- **Fakülte sitesinden esinlenen yerleşim (R11; yeniden tasarım değil, renk token'ları ve yazı tipi aynı):**
  - **Üst çubuk** koyu lacivert (`--ust-zemin`): açık temada kapı paneli zemini `#12263A`, koyu temada `#1F3F5F` (kapı
    zemini `#0A1520` sayfa zemini `#0E1B27`'ye 1,06:1 yakın olduğu için bir ton açık lacivert). Çubukta metin
    `--kapi-metin` (açık 13,09:1, koyu 9,23:1), soluk metin ve "Test" rozeti `--kapi-soluk` (9,03 / 6,37:1), kimlik vurgusu
    (kapı işareti) açık firuze `--kapi-cizgi` (7,35 / 5,18:1); koyu temada çubuk sayfa zeminine 1,61:1, yüzeye 1,40:1.
    Uygulamanın vurgu rengi simge rozetinde ve çubuğun altında 3 px çizgi olarak kalır. Aynı değerler kimlik sunucusunun
    `site.css`'inde de vardır (testler iki dosyayı da denetler).
  - **Başlık çizgisi:** h1'in altında 3,5 rem x 4 px, uygulamanın vurgu renginde dekoratif çizgi (`main h1::after`, CSS;
    ekran okuyucuya bir şey okunmaz).
  - **Gezinti yolu** (`GeziniYolu`, `Pages/Shared/_GeziniYolu.cshtml`): `<nav aria-label="Gezinti yolu"><ol>`; "Uygulamalarım /
    Otomasyon adı / Ekran adı". İlk öğenin adresi `OtomasyonBilgisi.KimlikSunucusuAdresi` (Kimlik:Authority kökü; üst
    çubuktaki "Uygulamalarım" bağlantısıyla aynı, geçerli değilse ilk öğe yazılmaz), ikinci öğe otomasyonun ana sayfası (`/`),
    ekran adı `MenuOgesi.Baslik`. Ana sayfada yalnızca ilk iki öğe, `/Profilim`'de "Profilim". Son öğe `aria-current="page"` ve
    bağlantı değildir. Menüde olmayan sayfalarda (giriş, çıkış, hata, erişim reddedildi) ve girişsiz kullanıcıda yoktur.
    Ekran sayfalarına dokunulmaz: `_OtomasyonDuzen` sayfa gövdesini üretir ve ilk `</h1>`'in hemen altına ekler. Dar ekranda
    satır sarılır, uzun adlar kırılır (yatay kayma yok).
  - **İkonlu menü:** `MenuOgesi`'ne isteğe bağlı `Simge` (`new("Başlık", "/Yol", "Açıklama", Roller.X) { Simge = "liste" }`).
    Simgeler `MenuSimgeleri` kataloğundadır: ana-sayfa, form, liste, onay, takvim, belge, arsiv, kullanicilar, grafik, rapor,
    bilgi, kurul, defter, arama, eslestirme, kontrol (16 genel çizgi simgesi) ve ikonsuz veya bilinmeyen adda varsayılan
    `nokta`. Sayfaya `_MenuSimgeleri` ile tek gizli SVG sprite olarak yazılır (`<symbol id="ms-ad">`; harici dosya, kütüphane,
    satır içi stil yok), her öğe `<use href="#ms-ad">` kullanır. Simge `aria-hidden="true"`'dur ve `<a>`'nın dışında, `<li>`
    içindedir: bağlantının metni ve işaretlemesi değişmez, tıklanabilir alan CSS ile satıra genişler. Ana sayfadaki kısayol
    listesinin her satırı da aynı simgeyle başlar (R12; `MenuSimgeleri.Isaret`, aynı sprite, `aria-hidden`, bağlantı metni ve
    adresi değişmez). Menü ve içerik beyaz,
    köşeleri yuvarlatılmış kartlardır; ayrım ince kenarlıkla (gölge yok), öğeler arasında ince ayraç. Menüde alt menü
    olmadığı için açılır ok yoktur.
  - Yeni otomasyon eklerken her `MenuOgesi`'ne anlamlı bir `Simge` ver (testler varsayılan noktayı kabul etmez).
- **Ortak parçalar** (`Pages/Shared`, modeller `OrtakParcalar.cs`): `_DurumRozeti` (`DurumRozeti(ad, DurumTuru.Bekliyor |
  Olumlu | Olumsuz | Bilgi)`; anlam metindedir, renk yalnızca destekler, tür `data-durum`'da), `_BasvuruAdimlari`
  (`BasvuruAdimlari.Olustur(aşamalar, şuAnkiSıra)`; `<ol>`, her aşamada "Tamamlandı / Şu an / Bekliyor" metni, şu anki
  aşama `aria-current="step"`), `_SayiKartlari` (`SayiKarti(başlık, sayı, anahtar)`; `data-ozet`), `_KayitTablosu`
  (`KayitTablosu.Olustur(başlık, kayıtlar, kimlik, veriAdı, sütunlar…)`: başlık h2/h3, kayıt yoksa "Kayıt yok.", dar
  ekranda yatay kaydırılan ve klavyeyle odaklanan bölge, satırlarda `data-<veriAdı>`; hücre metin, `DurumRozeti` veya
  Razor şablonu `@<text>…</text>` olabilir). Stilleri `otomasyon.css`'te.
- **Temsili işlemler:** formlar antiforgery korumalı gerçek POST yapar; işleyici `return this.TemsiliIslemSonucu();`
  ile veriyi değiştirmeden aynı sayfaya döner, "Bu ekran temsilidir; işlem kaydedilmedi." mesajı TempData ile gösterilir.
  JavaScript gerekmez.
- **Kapsam:** `KullaniciKapsami.Oku(User)` (`preferred_username`, `bolum`, `fakulte`) ve
  `Kapsar(KayitKapsami.Kendi | Bolum | Fakulte, ogrenciNo, bolum, fakulte)`. Mock kaynaklar bununla süzer: öğrenci
  yalnızca kendi kaydını, bölüm başkanı/sekreteri ve bölüm komisyonları kendi bölümünü, fakülte sekreteri kendi
  fakültesini görür. **Api modunda süzmeyi API yapar** (access token'daki `sub` ve `role`'e göre); istemci kullanıcı
  bilgisi göndermez.
- **Melez mod (fakülte test API'si):** `"VeriKaynagi": { "Mod": "Melez" }` + `"FakulteApi": { "Adres": "https://…",
  "ZamanAsimi": "00:00:05" }` (adres yalnızca appsettings.Development.json'da). Açmak için: (1) `Veri/Melez<Ad>VeriKaynagi`
  yaz: `Mock<Ad>VeriKaynagi`'ni içine alır, `FakulteApiIstemcisi`'nden okur; kullanıcıda `KullaniciKapsami.Sicil` /
  `OgrenciNo` yoksa veya `FakulteApiAyarlari.Etkin` değilse Mock'a devreder; kimliği yalnızca claim'den alır;
  `FakulteDurumu.Ulasilamiyor`'da `FakulteVeriBildirimi.Ulasilamiyor()` çağırıp Mock'a döner (düzen bilgi notunu
  gösterir), veri gelince `Fakulteden()`. (2) `secenekler.VeriKaynagi<I…, Mock…, Api…, Melez…>()`. Melez uygulaması
  olmayan otomasyonda `Mod=Melez` açılışı durdurur. Alt bilgi rozeti "Veri: fakülte API + örnek veri" olur, "Temsili
  ekran" bandı "kişi bilgileri fakülte test API'sinden, diğer veriler örnektir" der. Bölümün veya fakültenin öğrencileri
  ve akademik personeli için `GetBolumOgrencileriAsync`, `GetFakulteOgrencileriAsync`,
  `GetBolumAkademikPersoneliAsync` kullanılır (bölüm/fakülte adı yalnızca kullanıcının claim'inden verilir). Bugün
  Danışmanlık, Mezuniyet, ÇAP-Yandal, Lisans Projeleri ve Bölüm Kurul Karar; sözleşme [api-sozlesmeleri/fakulte-test-api.md](api-sozlesmeleri/fakulte-test-api.md).
- **Veri kaynağı:** `"VeriKaynagi": { "Mod": "Mock" | "Api", "ApiAdresi": "https://…", "ZamanAsimi": "00:00:05" }`.
  Varsayılan `Mock`. Geçersiz mod, Api modunda https olmayan adres veya sıfır zaman aşımı açılışı durdurur. Api
  uygulaması `OtomasyonApiIstemcisi.GetAsync<T>(yol)` kullanır: oturumdaki access token'ı (TokenYenileyici süresi
  dolmak üzereyken yeniler) `Authorization: Bearer` ile gönderir; token tarayıcıya, loga veya adrese yazılmaz.

## Yeni otomasyon nasıl eklenir (kontrol listesi)

Örnek: 5303 Etik Kurul. Her adımda Staj'daki (ortak parçalar için İntibak, Mezuniyet veya ÇAP-Yandal'daki)
karşılığına bakın.

1. **Proje.** `src/Selcuk.Otomasyon.<Ad>` (Web SDK, `net10.0`), yalnızca `Selcuk.Otomasyon.Ortak` referansı, yeni bir
   `UserSecretsId`. Çözüme ekle (`dotnet sln add --solution-folder src …`). `Pages/_ViewImports.cshtml` (Staj'daki
   gibi; `_ViewStart` gerekmez, ortak düzen gelir).
2. **Port.** mimari.md tablosundaki port: `Properties/launchSettings.json` (`https://localhost:530x`) ve
   `scripts/run-all.ps1` listesi; `scripts/olcum-calistir.ps1` ve `scripts/ekran-goruntuleri.mjs` port listeleri.
3. **Vurgu rengi.** `wwwroot/css/site.css`'te `--uygulama-vurgu` ve `--uygulama-vurgu-acik` (açık ve koyu). Beyaz, taş
   (#EDF0EF) ve açık vurgu zemininde metin kontrastı en az 4,5:1; koyu temada yüzey (#15273A) zemininde de. Değerleri
   site.css başlığına ve testine yaz. Uygulamalarım simgesi için kimlik sunucusunun site.css'ine
   `.uygulama-simge-<ad>` ve `IndexModel.VurguRenkleri`'ne adı ekle. 4,5:1'in altındaki bir ton en yakın uygun tonla
   değiştirilir.
4. **`appsettings.json`.** `Kimlik` (`Authority`, `ClientId`, `CerezAdi`, `EkKapsamlar`: `offline_access`, `<ad>.oku`,
   `<ad>.yaz`) ve `VeriKaynagi` (`Mod: "Mock"`).
5. **İstemci kaydı.** `src/Selcuk.Identity/Data/Istemciler.cs`'te `Tanim(…)` ile gizli web istemcisi (adresler
   portdan türer), `<ad>.oku`/`<ad>.yaz` izinleri, `izinliRoller`, `vurgu`, `simge` (iki harf, üst çubuktakiyle aynı;
   Uygulamalarım kartı bunu gösterir, yoksa addan üretir) ve `grup` özellikleri (`Istemciler.OtomasyonTanimi`; `grup`
   Uygulamalarım'da kartın altında göründüğü başlıktır: `Istemciler.GrupOgrenciIsleri`, `GrupKurullar` veya `GrupKalite`;
   yeni bir grup gerekirse `Istemciler.Gruplar`'a eklenir. Grup içi sıra için `Istemciler.KartSirasi`'na istemci kimliği
   eklenir, eklenmezse kart grubunun sonuna ada göre girer. `grup` verilmezse veya tanımsızsa kart "Diğer" altında
   görünür). İstemci kimliği `-otomasyonu` ile biter (`Istemciler.OtomasyonMu`); `aciklama` tek cümledir ve "temsili, örnek
   veri" eki içermez: bu bilgi Uygulamalarım sayfasında ilk otomasyon grubunun başlığının üstündeki tek not satırındadır
   ("Bölüm otomasyonları temsili ekranlardan oluşur ve örnek veri gösterir."; yalnızca otomasyon kartı gören kullanıcıda,
   bir kez); kapsam tanımları
   (`Resources = { "<ad>-api" }`) ve Program.cs `RegisterScopes`. `BaslangicVerisi`'nde kapsamlar (her ortam) ve
   `IstemciKaydetAsync(…, "Istemciler:<Ad>:ClientSecret", …)` (Development). Sır user-secrets'ta: kimlik sunucusunda
   `Istemciler:<Ad>:ClientSecret`, otomasyonda `Kimlik:ClientSecret` (aynı rastgele değer, ekrana yazdırmadan).
6. **izinliRoller.** roller.md plan matrisindeki satırlar: otomasyona ekranı olan her rol. Listede olmayan rol
   authorize'da `access_denied` alır ve Uygulamalarım'da kartı görmez.
7. **Menü.** `<Ad>Otomasyonu.Menu`: her temsili ekran bir `MenuOgesi` (başlık, `/Rol/Ekran` yolu, kısa açıklama,
   rol, `{ Simge = "…" }` ile `MenuSimgeleri` kataloğundan anlamlı bir simge; gezinti yolundaki ekran adı bu başlıktır). Sayfalar `Pages/<Rol>/<Ekran>.cshtml`; tek `<h1>`, tablolarda `tablo tablo-yigin`, kayıt satırlarında
   `data-<ad>="<kimlik>"` (testler kapsamı bununla denetler).
8. **Veri kaynağı arayüzü.** `Sozlesme/` klasöründe DTO'lar (record) ve `I<Ad>VeriKaynagi` (yalnızca okuma; her yöntemin
   XML yorumunda API yolu). `Mock<Ad>VeriKaynagi` (kapsamı `KullaniciKapsami` ile süzer) ve `Api<Ad>VeriKaynagi`
   (`OtomasyonApiIstemcisi`); `Ayarla`'da `secenekler.VeriKaynagi<I…, Mock…, Api…>()`. Yönetmelik şartları (GNO alt
   sınırı, AKTS, kontenjan…) `appsettings.json`'da bir bölümdür, `secenekler.Ayarlar<<Ad>Sartlari>("<Ad>Sartlari")`.
   **Bölüme göre değişen şartlar (R20):** bölüm başkanı değerleri kendi bölümü için değiştirebilir. Değiştirilecek
   her şartın tanımı (etiket, tür, birim, alt/üst sınır, adım) `src/Selcuk.Sartlar/SartKatalogu.cs`'e bir satırdır;
   değiştirilmeyecek şart "sabit" gerekçesiyle yazılır. Kimlik sunucusu `appsettings.json > SartVarsayilanlari:<ad>`
   aynasını da tutar (`BolumSartTests.Kimlik_sunucusunun_varsayilan_aynasi_otomasyonlarin_appsettingsiyle_ayni` iki
   tarafın aynı olduğunu denetler). Sayfalar `IOptions<T>` yerine `BolumSartlari<T>` alır: `OnGet`'te
   `YukleAsync([…(fakulte, bolum)…])` ile ekrandaki kayıtların bölümlerini yükler, her kaydı `Icin(kayıt.Fakulte,
   kayıt.Bolum)` değeriyle değerlendirir; sayfa başındaki not `Sayfa` (kullanıcının bölümü) kullanır ve değer
   varsayılandan farklıysa `<partial name="_BolumDegeri" model="@…Ozel(fakulte, bolum, "Anahtar")" />` "bölüm değeri"
   etiketini yazar. "Şart değerleri örnektir." notu kalır. Okuma `VeriKaynagi:Mod`'dan bağımsızdır (Mock, Api, Melez; R20b); yalnızca `Kimlik:ClientSecret`
   yokken yapılmaz. Önbellek süresi `BolumSartlari:OnbellekSuresi` (varsayılan 5 dk; Development appsettings'te 15 sn, sıfır
   veya negatif değer açılışta reddedilir); kimlik sunucusuna ulaşılamazsa varsayılan değerler ve ortak düzendeki not görünür. Kayıt kimlik
   sunucusunda `Istemciler.OtomasyonTanimi` ile yapılır (kataloğunda değiştirilebilir şartı varsa `client_credentials` +
   `bolum-ayarlari.oku` izni otomatik eklenir).
   Başka bir otomasyonun verisi (ör. Mezuniyet'te staj durumu) şimdilik örnek veridir; diğer uygulama çağrılmaz,
   sözleşmeye "ileride <ad>-api'den alınacak" notu düşülür.
9. **Mock veri.** `Veri/Ornek<Ad>Verisi.cs`: son 3 yıla yayılan 20-30 kayıt, her durum en az bir kez; öğrenciler test
   öğrencileri (203011001-003) ve yalnızca mock'ta bulunan `ORN-…` numaralı uydurma öğrenciler; en az bir kayıt başka
   bir bölümden (fakülte sekreteri ekranı varsa en az bir kayıt da başka bir fakülteden). Gerçek firma, kişi veya
   öğrenci numarası yok; adlar açıkça uydurma ("Örnek …", "Deneme …").
10. **API sözleşmesi.** `docs/api-sozlesmeleri/<ad>.md`: uç noktalar (yöntem, yol, kapsam, rol, dönen tür, ekran),
    JSON biçimi ve örnekleri, `aud` `<ad>-api`, süzmeyi API'nin token'daki claim'lere göre yapacağı.
11. **Testler.** `tests/Selcuk.Otomasyon.<Ad>.Tests`. Ortak testler hazırdır: projeye
    `tests/Selcuk.Otomasyon.TestOrtak/*.cs` bağlantıyla eklenir (csproj'da `<Compile Include=… Link=…>`; İntibak'taki
    gibi), `OtomasyonTemelTestleri<Program>`'dan türeyen bir sınıf otomasyonun değerlerini verir (ad, simge, client_id,
    çerez, aud, menü, veri kaynağı türleri, rol başına test kullanıcısı, Api örneği, temsili işlemler; öğrenci rolü
    yoksa `AnaRol`, ör. Etik Kurul'da akademisyen) ve aşağıdakilerin
    çoğu kendiliğinden gelir; kapsam ve şart testleri otomasyonun kendi sınıfında:
    menü (her rol yalnızca kendi öğeleri, çok rollü birleşim), adresle yetki reddi, kapsam (öğrenci kendi kaydı, başka
    bölüm görünmez), temsili işlem (antiforgery'siz 400; mesaj ve değişmeyen veri), Mock/Api seçimi, Api modu (Bearer,
    hata sayfaları), güvenlik başlıkları ve `no-store`, Back-Channel Logout, vurgu kontrastı, dar ekranda tek satırlık üst
    çubuk ve kısayol simgeleri. Kimlik sunucusunda:
    kayıt, izinsiz rollerin `access_denied`'ı, izinli rollerin token'ı (`aud` `<ad>-api`), Uygulamalarım kartı.
12. **Belgeler.** README (adres ve hangi test kullanıcısının hangi ekranları gördüğü), mimari.md tablosunda durum
    "var", AGENTS.md mimari bölümü, test-kapsami.md sayıları, `scripts/ekran-goruntuleri.mjs`'e temsili ekranlar.

Adımların çoğu Staj'daki dosyanın kopyalanıp adlarının değiştirilmesidir; otomasyona özgü iş 7-10. adımlardadır
(ekranlar, sözleşme, örnek veri).
