# TekSifre uyum modu (R21, R24)

Fakülte grubundaki otomasyonlar TekSifre kitiyle (v0.3.2) yazıldıysa bu kimlik sunucusu **yerel TekSifre'nin yerine
geçer**: uyum modunda `http://localhost:5000`'de çalışır, issuer'ı yerel TekSifre'nin biçiminde yayınlar ve kitin .NET
paketi, Node paketi ve test aracı **hiçbir ayarı değiştirilmeden** bağlanır. Kitin test aracı varsayılan argümanlarla
(`node teksifre-dogrula.mjs teksifre-istemci.json`, `--teksifre` ve `--parola` olmadan) iki örnek istemcide 9/9 geçer
(2026-12-11, aşağıda).

Kitin ve yerel TekSifre'nin hiçbir dosyası bu depoda yoktur (kit "tüm hakları saklıdır" lisanslıdır); sözleşme yalnızca
kendi kodumuzda ve kendi sözlerimizle uygulandı. Yerel TekSifre ile ölçülmüş farklar: [DECISIONS.md](DECISIONS.md) >
"Yerel TekSifre ile bizim aramızdaki farklar".

## Hızlı başlangıç

1. Demo parolasını user-secrets'a koy: değer, **kitin `arac/README.md` dosyasındaki demo parolasıdır** (burada
   yazılmaz; hiçbir dosyaya yazılmaz). Test aracı varsayılan olarak o parolayı kullanır.
   `dotnet user-secrets set "TekSifreUyum:DemoParola" "<kitin arac/README.md dosyasındaki demo parolası>" --project src/Selcuk.Identity`
   (Yalnızca bir koşu için ortam değişkeni de olur: `TekSifreUyum__DemoParola`.) Sonra sistemi uyum moduyla **bir kez**
   başlat: demo hesaplar daha önce başka bir parolayla oluşturulduysa açılışta parolaları DemoParola'ya eşitlenir
   (R25; aşağıda "Demo kullanıcılar"). Veritabanını sıfırlamak gerekmez.
2. Grubun `teksifre-istemci.json` dosyasıyla (veya klasörüyle) başlat:
   - `python start.py --teksifre C:\yol\proje\teksifre-istemci.json`
   - `python start.py --teksifre C:\yol\uygulamalar --teksifre C:\yol\baska.json --sadece staj`
   - `powershell -ExecutionPolicy Bypass -File scripts\run-all.ps1 -TekSifreIstemci 'C:\yol\a.json,C:\yol\uygulamalar'`
   - `dotnet run --project src/Selcuk.Identity -- --istemci C:\yol\teksifre-istemci.json` (yalnızca kimlik sunucusu)
3. Grubun uygulamasını kendi ayarıyla çalıştır (Authority/issuer zaten `http://localhost:5000`), sonra kitin aracını
   varsayılan argümanlarla çalıştır.

## Mod kapalıyken (varsayılan)

`TekSifreUyum:Etkin` varsayılan `false`. Kapalıyken sunucu bugünkü gibi `https://localhost:5001`'dedir; issuer
`https://localhost:5001/`, çerezler her zaman `Secure`, HTTPS yönlendirmesi açık, OpenIddict'in taşıma güvenliği şartı
yerinde; `/giris`, `/giris/dogrulama`, `/hesabim`, `/cikis` yoktur (404); `kurum` kapsamı yoktur; hiçbir istemci dosyası
okunmaz, hiçbir demo kullanıcı oluşturulmaz, hiçbir istemci devralınmaz. Mevcut istemcilerin token'ları, onay ve çıkış
ekranları değişmez.

## Mod açıkken: adres, HTTP ve issuer

**HTTP yalnızca üç koşul birlikte sağlanınca kabul edilir:** uyum modu açık, ortam Development (testlerde `Testing`) ve
adres loopback. Başka ortamda `Etkin=true` açılışı durdurur; `TekSifreUyum:Adres` (varsayılan `http://localhost:5000`)
yalnızca `localhost`, `127.0.0.1` veya `[::1]` kök adresi olabilir (yol, sorgu, kullanıcı bilgisi olamaz), değilse
açılış durur. Bu modda yalnızca şunlar değişir:

| Ayar | Kapalı | Uyum modu |
|---|---|---|
| Dinlenen adres | `https://localhost:5001` (launchSettings) | Yalnızca `TekSifreUyum:Adres` (Kestrel'e koddan verilir) |
| Issuer (keşif, id_token, access token, refresh token, kod yanıtındaki `iss`, logout_token, initiate_login `iss`) | `https://localhost:5001/` | `http://localhost:5000` (sonda `/` yok) |
| OpenIddict taşıma güvenliği şartı (`DisableTransportSecurityRequirement`) | Açık | Yalnızca adres http ise kapalı |
| Çerez `Secure` ilkesi (oturum, antiforgery, `CookiePolicy`) | `Always` | `SameAsRequest` (http'de Secure çerez tarayıcıdan geri gelmez) |
| `UseHttpsRedirection` | Açık | Kapalı |
| Bizim uygulamalarımızın Authority'si | appsettings (`https://localhost:5001`) | start.py ve run-all `Kimlik__Authority` ortam değişkeniyle `http://localhost:5000` (appsettings değişmez) |
| İstemcide `RequireHttpsMetadata` (`Selcuk.Istemci.Ortak`, Demo API) | `true` | Yalnızca Authority loopback http ise `false`; loopback olmayan http Authority yapılandırmada reddedilir |

**Issuer nasıl üretilir:** OpenIddict kök issuer'ı daima sonda `/` ile yazar; yerel TekSifre ve kitin Node paketi sonda
`/` olmayan biçimi bekler (Node paketi issuer'ı `/` atarak normalleştirir ve imzalı token'larda birebir karşılaştırır). Uyum
modunda OpenIddict'in genel işleyici modeliyle (`TekSifre/TekSifreIssuer.cs`) yalnızca **yayınlanan** değer değişir: keşif
belgesine yazılan değer, imzalanmadan hemen önce token tanımlayıcısındaki `Issuer` ve yetkilendirme yanıtındaki `iss`
(RFC 9207). Gelen token'ların doğrulamasına dokunulmaz: OpenIddict kök issuer'da iki biçimi de kendiliğinden kabul eder
(RFC 3986 §6.2.3); refresh token, `id_token_hint`, userinfo ve `client_credentials` makine token'ı (şart okuma ucu)
yayınlanan biçimle doğrulanır, hiçbir doğrulama kapatılmadı.

**Bizim uygulamalarımız (R25):** uyum modunda Authority `http://localhost:5000` olur. "Uygulamalarım" bağlantısı
(`KimlikSunucusuBilgisi`, `OtomasyonBilgisi`) ve otomasyonların bölüm şartı okuması (`BolumSartAyarlari`) bu adresi
yalnızca tek ortak kuralla kabul eder (`Selcuk.Istemci.Ortak/YerelHttpAdresi`): Authority http + loopback (localhost,
127.0.0.1, [::1]) ve **uygulamanın kendi ortamı Development**. Loopback olmayan http her yerde reddedilir; Development
dışında kural eskisi gibidir (https veya http://127.0.0.1). Discovery/JWKS için `RequireHttpsMetadata` R24'teki gibi
yalnızca loopback http'de kalkar (Demo.Api aynı yardımcıyı bağlantıyla derler). Mod kapalıyken Authority https olduğu
için hiçbir şey değişmez.

## İstemci dosyaları: dosya, klasör, birden çok dosya

- `--teksifre` (start.py) tekrarlanabilir; `-TekSifreIstemci` (run-all) virgülle ayrılmış tek metindir; kimlik sunucusu
  `--istemci` (tekrarlanabilir) veya `TekSifreUyum:IstemciDosyalari:<n>` alır. Her yol bir dosya veya **klasör**dür:
  klasörün kendisindeki ve **bir alt düzeyindeki** `teksifre-istemci.json` dosyaları (ad sırasıyla) alınır, daha derini
  alınmaz. Dosyasız klasör, bulunamayan yol veya virgül/tırnak içeren yol başlatmayı durdurur. Aynı dosya iki kez
  verilirse bir kez okunur.
- **Aynı `clientId` iki dosyada** olursa açılış iki dosyayı da adlandıran bir hatayla durur.
- Dosya kendi okuyucumuzla doğrulanır; hata iletisi dosya yolunu ve alan adını söyler. Kurallar: `clientId`
  `^[a-z0-9][a-z0-9-]{2,63}$`; `tur` `gizli` (en az 24 karakterlik `sir`) veya `acik` (`sir` yasak); rol kodları
  `^[A-Z][A-Za-z0-9]{2,49}$`; dönüş, çıkış ve Back-Channel adresleri `http(s)://localhost` veya `127.0.0.1`; `kapsamlar`
  `openid profile email roles kurum offline_access` kümesinden; `SistemYoneticisi` hiçbir `izinliRoller`'de ve demo
  kullanıcıda olamaz; demo kullanıcının rolü yerleşik üç tür, `BolumBaskani` veya `yeniRoller`'de olmalı.
  `corsKaynaklari` okunur ama uygulanmaz (CORS genişletilmez).
- Kayıt idempotenttir (`kaynak = teksifre-istemci`, onay yok, PKCE zorunlu). Dosyadan çıkarılan istemci silinmez.

## Devralma: bizim otomasyonlarımızla aynı client_id

Kitin port tablosundaki on bir `client_id`'den **beşi** bizim otomasyonlarımızla aynıdır: `iskur-otomasyonu`,
`intibak-otomasyonu`, `staj-otomasyonu`, `mezuniyet-otomasyonu`, `mudek-otomasyonu`. (Diğer altısı farklıdır:
`selcuk-sds`, `etik-kurul`, `cap-yandal`, `ogrenci-danismanlik`, `bolum-kurul-karari`, `lisans-projeleri`; bizimkiler
`-otomasyonu` ile biter.)

Uyum modunda bir dosya **11 bölüm otomasyonumuzdan** biriyle aynı kimliği taşırsa o açılışta **dosya kazanır**: bizim
tanımımız kaydedilmez, dosyadaki istemci yazılır ve açılışta tek satır uyarı düşülür
("TekSifre istemci dosyaları şu istemcilerimizi bu açılışta devraldı: …"). Devralınan istemci:

- TekSifre istemcisidir (TekSifre claim'leri ve rolleri, onay yok, 403 ekranı);
- `client_credentials` ve `bolum-ayarlari.oku` (şart okuma) izni almaz;
- bölüm başkanının **Uygulama erişimi** (R22) ekranında listelenmez.

Mod kapatılınca veya dosya çıkarılınca **bir sonraki açılışta** tanım koddaki hâline birebir döner (izinler, adresler,
onay türü, özel ayarlar, sır; her açılışta aynı sonuç). Demo OBİS, Demo Yemekhane, Tek Kapı ve Demo API devralınamaz:
bu kimliklerden biri dosyada geçerse açılış durur (R21 davranışı).

## Başlatılan uygulamalar ve portlar

`--teksifre` ile varsayılan olarak yalnızca **kimlik sunucusu (5000) ve Demo OBİS** başlar; `--sadece` ile diğerleri
eklenir (Demo OBİS her zaman eklenir). Dosyalardaki bütün yerel adreslerin portları okunur; **portu çakışan uygulamamız
başlatılmaz** ve bir uyarı yazılır. Dosyada 5000 geçerse başlatma durur. Portlar değiştirilmedi.

Bilinen çakışmalar ([KNOWN_ISSUES](KNOWN_ISSUES.md) R38): kitin kendi örnek uygulamaları **5101–5103**'ü kullanır
(Demo OBİS 5101, Demo Yemekhane 5102 ile çakışır; o koşuda Demo OBİS atlanır); kitin port tablosundaki MÜDEK 5300/5301
İntibak (5301), Lisans Projeleri 5310/5311 Sınav Analizi (5310) ve ÇAP-Yandal (5311) ile çakışır.

## Roller

TekSifre istemcisi rolü bizim katalogdan **türetilmiş** biçimde görür; katalog değişmedi.

| Bizdeki | TekSifre'ye giden |
|---|---|
| `ogrenci` / `akademisyen` / `personel` | `Ogrenci` / `AkademikPersonel` / `IdariPersonel` |
| `bolum_baskani` | `BolumBaskani` |
| danışman, komisyon, kurul, sekreter, İŞKUR, ÇAP-Yandal koordinatörü, MÜDEK | **Gitmez** |
| dosyadaki `yeniRoller` (demo kullanıcılar) | `teksifre_rol` kullanıcı claim'i |
| `TekSifreUyum:RolAtamalari` | `teksifre_rol` kullanıcı claim'i (her girişte) |

`role` tek rolde bile JSON dizisidir; `izinliRoller` bu türetilmiş kümeye göre değerlendirilir.

**`TekSifreUyum:RolAtamalari`**: gerçek (kurumsal veya yerel) kullanıcılara kitin rollerini vermek için. Her kayıtta bir
`Rol` ve tam olarak biri dolu `KullaniciAdi` veya `Sicil`:

```json
"TekSifreUyum": { "RolAtamalari": [
  { "Rol": "StajYoneticisi", "KullaniciAdi": "hoca.test" },
  { "Rol": "OrnekYoneticisi", "Sicil": "12345" } ] }
```

İzinli roller: kitin `<X>Yoneticisi` rolleri (kodda: `TekSifreRolleri.KitYoneticiRolleri`), yüklenen dosyaların
`yeniRoller`'i ve `SistemYoneticisi`. Bilinmeyen rol ve katalog rolleri (kullanıcı türleri, `BolumBaskani`, 15 katalog
rolü) açılışı durdurur. Atama her girişte uygulanır ve `teksifre_rol` olarak saklanır; ayardan çıkarılan atamanın rolü
sonraki girişte kalkar (rol başka kaynaktan da geliyorsa kalır). Katalog rollerine bir şey eklenmez; bu roller bizim
istemcilerimizin token'larına ve erişim kararlarına girmez.

## Claim'ler (yalnızca TekSifre istemcileri)

id_token ve userinfo: `sub`, `sid` (id_token), `name`, `given_name`, `family_name`, `preferred_username`, `email`,
`email_verified` (boolean), `role` (dizi), `user_type`, `title`, `student_no`, `personnel_no`, `department`; `kurum`
kapsamıyla gelenler `user_type`/`title`/`student_no`/`personnel_no`/`department`. Access token küçük kalır. Bizim
istemcilerimizin claim'leri (`fakulte`, `bolum`, `sicil`, `ogrenci_no`) TekSifre istemcisine gitmez.

## Demo kullanıcılar

Yalnızca uyum modunda ve `TekSifreUyum:DemoParola` varsa: `yonetici` (yalnızca `SistemYoneticisi`), `231101001`,
`231101002`, `akademik1`, `idari1`, `baskan1` ve dosyalardaki `demoKullanicilar`. Var olan kullanıcının bilgilerine ve
rollerine dokunulmaz.

**Parola eşitlemesi (R25):** uyum modunda, Development'ta ve DemoParola tanımlıysa açılışta bu hesapların parolası
DemoParola'dan farklıysa Identity'nin sıfırlama akışıyla DemoParola'ya eşitlenir (R13'teki gösterim hesabı eşitlemesi
gibi: o hesabın oturumları ve token'ları kapanır, `SifreSifirlandi` denetim kaydı `neden=teksifre-demo-parola-esitleme`
ile yazılır). Yalnızca TekSifre demo hesapları etkilenir: kullanıcı adı **ve ad soyadı** demo tanımıyla aynı olmalı;
bizim test ve gösterim hesaplarımız, ölçüm kullanıcıları, yerel şifresi olmayan veya kurumsal (dış) girişi olan
hesaplar ve diğer kullanıcılar atlanır. Kilitli hesabın kilidi ve hatalı deneme sayacı değişmez. Günlüğe yalnızca
"TekSifre demo hesapları: N hesabın parolası eşitlendi." yazılır; parola ve özeti yazılmaz. Mod kapalıyken, DemoParola
yoksa veya ortam Development değilse hiçbir şey yapılmaz.

## Örnek istemciler (çözüm dışı)

Kitin dosyaları (paketler, test aracı), örneklerin derleme çıktısı, `node_modules` ve git dışı `teksifre-istemci.json`
dosyaları **deponun dışındaki kit klasörüne** iner (R27): varsayılan `%LOCALAPPDATA%\selcuk-sso\teksifre`, iki betikte de
`-KitKlasoru <klasör>` veya `SELCUK_TEKSIFRE_KIT` ortam değişkeniyle değişir (depo içi klasör reddedilir). `.gitignore`
satırları yalnızca güvenlik ağıdır.

- `ornekler/teksifre-ornek-istemci`: .NET, kitin `TekSifre.Client.AspNetCore` 0.2.1 paketi, `http://localhost:5401`.
  `indir.ps1` paketi `<kit>\dotnet\paketler`'e, test aracını `<kit>\dotnet`'e indirir (SHA256 doğrulamasıyla),
  `<kit>\dotnet\teksifre-istemci.json`'u ve user-secrets'taki sırrı üretir, `dotnet restore` yapar. Proje paketi
  `Directory.Build.props`'taki `RestoreAdditionalProjectSources` ile bulur, derleme çıktısı (`bin`/`obj`, kitin dll'i dahil)
  `<kit>\dotnet\artifacts`'e yazılır (`ArtifactsPath`). Çalıştırma: `dotnet run --project ornekler/teksifre-ornek-istemci`
  (kit klasörünü değiştirdiysen `SELCUK_TEKSIFRE_KIT` de verilmeli). `Properties/launchSettings.json` Development ortamını
  verir (user-secrets yalnızca o ortamda okunur).
- `ornekler/teksifre-ornek-node`: Node, kitin `@teksifre/client` 0.1.0 paketi + Express, `http://localhost:5403`.
  `kur.ps1` paketi ve aracı `<kit>\node`'a indirir, örneğin kaynağını (`sunucu.mjs`, `package.json`; bağımlılık
  `file:teksifre-client-0.1.0.tgz`) oraya kopyalar ve `npm install`'ı orada yapar (Node modülleri betiğin klasöründen
  arar), `<kit>\node\teksifre-istemci.json`'u yazar. Çalıştırma: `node "%LOCALAPPDATA%\selcuk-sso\teksifre\node\sunucu.mjs"`;
  depodaki `sunucu.mjs` değişirse `kur.ps1` yeniden çalıştırılır.
- İkisi birden: `python start.py --teksifre "%LOCALAPPDATA%\selcuk-sso\teksifre"` (klasör kuralı: bir alt düzeydeki
  `dotnet\` ve `node\` dosyalarını bulur). Test aracı kendi klasöründe varsayılan argümanlarla:
  `node teksifre-dogrula.mjs teksifre-istemci.json`.

## Doğrulama (2026-12-11)

- Yerel TekSifre (`TekSifre-yerel-win-x64.zip`, v0.3.2, deponun dışında) iki örnekle: test aracı varsayılan
  argümanlarla 9/9 ve 9/9 (taban çizgisi).
- Bu sunucu uyum modunda (`python start.py --teksifre …` iki örnekle, DemoParola yalnızca ortam değişkeninden, geçici
  veritabanı): varsayılan argümanlarla .NET örneği **9/9**, Node örneği **9/9**.
- Tek giriş/çıkış: Node örneğine girildikten sonra Demo OBİS parola sorulmadan açıldı (yalnızca demo-obis'in kendi onay
  ekranı); Node örneğinden çıkınca Demo OBİS oturumu kapandı ve yeniden girişte parola soruldu.
- Klasör: `--teksifre ornekler` iki örneği bir alt düzeyden buldu (R27'den beri aynı kural kit klasörüyle: `--teksifre <kit>`).
- Devralma: `staj-otomasyonu` kimlikli bir kopya dosyayla açılışta tek satır uyarı, kayıt TekSifre istemcisine geçti,
  R22 ekranında staj yoktu (diğer 10 otomasyon vardı); mod kapalı açılışta kayıt koddaki hâline döndü ve Staj'a
  `https://localhost:5001` üzerinden giriş çalıştı; mod kopyasız yeniden açılınca kayıt bizde kaldı.

- R25 (geçici veritabanı, `--teksifre` iki örnek + `--sadece intibak`): İntibak'ta "Uygulamalarım" bağlantısı
  `http://localhost:5000/`; baskan.test'in değiştirdiği şart "bölüm değeri" etiketiyle göründü; R22 kısıtı uyum modunda
  da çalıştı (oturum kapandı, 403 + kısıt cümlesi, açınca giriş). DemoParola rastgele değerden kitin parolasına
  değiştirilip yeniden başlatılınca 7 demo hesabın parolası eşitlendi; kitin aracı iki örnekte yine 9/9 ve 9/9.
- R27 (2026-12-12, kit klasörü deponun dışında): `indir.ps1` ve `kur.ps1` varsayılan klasöre bir kez çalıştırıldı; geçici
  LocalDB veritabanı (`--migration-uygula`), DemoParola yalnızca ortam değişkeninden, `run-all.ps1 -TekSifreIstemci <kit>
  -ArkaPlan` (klasör kuralı iki dosyayı buldu). Test aracı her iki örneğin kit klasöründe varsayılan argümanlarla:
  .NET **9/9**, Node **9/9**. Ardından depoda kit dosyası yok (`git status --ignored ornekler`: yalnızca izlenen
  dosyalar), uygulamalar `durdur-hepsi.ps1` ile durduruldu, portlar boş, veritabanı silindi.

## Test

`tests/Selcuk.Identity.Tests/TekSifreUyumTests.cs` ve `TekSifreUyumTests.YerineGecme.cs` (ağ ve Node yok),
`StartPyTutarlilikTests.Start_py_TekSifre_klasor_varsayilan_liste_ve_port_cakismasi_kurallari` (start.py'nin öz testini
çalıştırır; Python 3 yoksa "Python 3 bulunamadı; start.py testleri atlandı" nedeniyle atlanır),
`tests/Selcuk.Istemci.Ortak.Tests/HttpsMetadataTests.cs`; R25: `TekSifreUyumTests.ParolaEsitleme.cs`,
`tests/Selcuk.Istemci.Ortak.Tests/YerelHttpAdresiTests.cs`, `tests/Selcuk.Otomasyon.Ortak.Tests/YerelHttpSartTests.cs`.
