# CURRENT_STATE

Son güncelleme: 2026-12-12 (R27, teslim öncesi temizlik ve prova).
Son commit: bu belgeyi içeren "Teslim öncesi temizlik ve prova" (öncesi `db18f4b`), etiket `v1.0-rc1`; hash için `git log -1`.
Dal `main`.

- R28 (2026-12-12): makinedeki .NET 10 winget ile SDK 10.0.405 / çalışma zamanı 10.0.16'ya yükseltildi (eskiler duruyor, `global.json` yok); kimlik sunucusu 10.0.16 ile açıldı, build 0 uyarı, 1560 test ve Tek Kapı 35 + 14 geçti, `start.py` provası geçti; kod değişmedi.

## Çalışanlar (kodda var ve testle kapsanıyor)

- OIDC sunucusu: authorize, token, userinfo, end-session, revocation, discovery/JWKS; code + PKCE S256; refresh.
- Tek giriş/tek çıkış (Back-Channel Logout), `sid` takibi.
- Token yaşam döngüsü: 15 dk access, 8 sa kayan refresh, 12 sa mutlak sınır, tekrar kullanım tespiti, budama.
- Şifre sıfırlama/değiştirme, kilit (5/15 dk), hız sınırı, 2FA (TOTP, kurtarma kodu, cihaz hatırlama, step-up),
  denetim kaydı + güvenlik geçmişi, uygulama bazlı erişim izni, rol kataloğu (çok rollü kullanıcı).
- Tek komutla başlatma: `python start.py` (ön kontrol, `run-all.ps1 -ArkaPlan`, https bekleme, Ctrl+C / `--durdur`;
  `--kurulum` eksik user-secrets'ı üretir; her başlatmada ve `--hesaplar` ile git dışı `TEST_KULLANICILARI.md`). Bkz.
  README > Hızlı başlangıç.
- Kurumsal hesapla giriş (yalnızca Development, `KurumsalHesap:Mod=TestApi`): üniversite e-postasıyla giriş, şifre
  fakülte test API'sinde doğrulanır ve saklanmaz; profil ve unvandan gelen roller API'den, görev rolleri yerel eşlemeden.
- "Melez" veri kaynağı (Development): Danışmanlık, Mezuniyet, ÇAP-Yandal, Lisans Projeleri, Bölüm Kurul Karar ve Demo
  OBİS anasayfası kurumsal kullanıcıda kişi bilgisini fakülte test API'sinden gösterir; pasif öğrenci kurumsal hesapla
  giremez.
- Ortak tasarım sistemi; Demo OBİS (gerçek bir öğrenci bilgi sisteminin sayfa düzenine benzeyen temsili arayüz: mavi şerit,
  sekme çubuğu, 10 öğrenci ve 2 akademisyen sekmesi), Demo Yemekhane, Demo API; on bir bölüm otomasyonunun hepsi hazır (temsili ekran,
  Mock veri): İntibak 5301, Staj 5302, Etik Kurul 5303, Mezuniyet 5304, Bölüm Kurul Karar 5305, Öğrenci Danışmanlık
  5306, İŞKUR 5307, MÜDEK 5308, Lisans Projeleri 5309, Sınav Başarısı Analizi 5310, ÇAP-Yandal 5311.
- Tek Kapı SSO modu (bağımsız mod 35 + SSO 14 kontrol).
- Otomatik ölçüm aracı ve ölçümler: ilk ölçüm (`docs/olcumler/sso-olcumler-2026-10-26-0037.*`) ve 2026-11-24 Release/Debug
  ölçümleri (`sso-olcumler-2026-11-24-*`, `derleme-karsilastirmasi-2026-11-24.md`).

- Bölüm yönetimi (`/Yonetim/Bolum`): bölüm başkanı kendi bölümünde görev ve komisyon verir/kaldırır; kurumsal atamalar
  `BolumGorevAtamalari` tablosunda. R22: "Uygulama erişimi" sekmesi (`/Yonetim/Bolum/Erisim`, tablo `BolumErisimKisitlari`):
  başkan kendi bölümündeki bir rolün bir bölüm otomasyonuna girişini kapatır/açar (yalnızca daraltır; `bolum_baskani` ve
  `fakulte_sekreteri` kilitli); kapatınca etkilenenlerin yalnızca o uygulamadaki oturumu ve token'ları kapanır.
- TekSifre uyum modu (R21; varsayılan kapalı, yalnızca Development): TekSifre kitiyle yazılmış fakülte otomasyonları
  yalnızca Authority'yi değiştirerek bağlanır (`/giris`, `/hesabim`, `/cikis`, `kurum` kapsamı, TekSifre claim ve rolleri,
  `teksifre-istemci.json` kaydı, demo kullanıcılar). `run-all.ps1 -TekSifreIstemci`, `start.py --teksifre`.
  R24: kit istemcileri hiçbir ayarı değiştirmeden bağlanır; sunucu bu modda `http://localhost:5000`'de (yalnızca loopback),
  issuer sonda `/` olmadan; aynı client_id'li dosya 11 otomasyondan birini devralır; `RolAtamalari`; dosya veya klasör.
- Fakülte test API 2.1.0 (R26): kurumsal giriş ve Melez ekranlar yeni uçlarla (`/ayarlar`, `/birim/{kod}/danismanlar`,
  `/danisman/{eposta}`, `/ogrenci/{no}`). Personelin kimliği küçük harfli e-posta (`personel_eposta` claim'i; eski `sicil`
  claim'i silinmez); bölüm başkanlığı `/ayarlar` + `EkRoller` birleşimi (API kapalıyken API kaynaklı başkanlık yok);
  görev atamaları e-postayla (migration `BolumGorevAtamaEpostasi`); öğrenci e-postasıyla giriş varsayılan kapalı
  (`KurumsalHesap:OgrenciGirisi`; KNOWN_ISSUES R24). R27: açmak için ayrıca
  `KurumsalHesap:OgrenciNoKurali=EpostaYerelKismi` gerekir (varsayılan `Yok`). Hata ayrımı: 404 kayıt yok, ağ/5xx ulaşılamıyor, 422/beklenmeyen "sözleşme uyuşmuyor".

## Çalışmayan / eksik

- Genel yönetim paneli yok (bölüm başkanının görev, şart değeri ve uygulama erişimi yönetimi R19-R22'de yapıldı). Production sertifika/anahtar yönetimi yok (Development/Testing dışında açılış bilerek durur).
- Otomasyon API'leri yok (`VeriKaynagi:Mod=Api` yalnızca istemci tarafı + sözleşme).
- Elle ölçümler, Tek Kapı ölçüm kayıtları ve SUS yanıtları "henüz ölçülmedi".
- Eksik otomasyon yok: planlı 11 otomasyonun hepsi hazır (temsili ekran, Mock veri; `mimari.md`).

## Doğrulama durumu

- R27 (2026-12-12, teslim öncesi temizlik): `dotnet build` **0 uyarı** (NU190x dahil), `dotnet test SelcukSSO.sln`
  (varsayılan paralel; 18 proje, **1560** test, başta 1526; Identity 664 → 698; atlanan 0), Tek Kapı `npm test` 35 + 14.
  Kod kapsamı yeniden ölçüldü: satır **%93,3** (15043 / 16123), dal **%80,7** (5342 / 6617), 21 kaynak proje, Migrations
  hariç (`test-kapsami.md`). Tez görselleri 52 (klasör = README listesi). Teslim provası: depodan ayrı bir klona
  (`--no-local`, origin/main ile aynı commit), geçici LocalDB veritabanıyla `start.py --kurulum --deneme`, `--kurulum`
  (7 migration), `--tarayici-acma`: 15 uygulama ayakta, discovery 200, `203011002` ile giriş, Uygulamalarım, Staj'a tek
  girişle geçiş; `--durdur` sonrası portlar boş; klon ve veritabanı silindi. User-secrets bu makinenin değerleri olduğu
  için temiz makine provası değildir. TekSifre uyum modunda .NET ve Node örnekleri depo dışı kit klasöründen 9/9.
- R26 (2026-12-11, fakülte test API 2.1.0): `dotnet build` **0 uyarı** (NU190x dahil), `dotnet test SelcukSSO.sln`
  (varsayılan paralel; 18 proje, **1526** test, başta 1503; Identity 650 → 664, Otomasyon.Ortak 125 → 128, Demo OBİS
  71 → 73, Danışmanlık 55 → 58, Mezuniyet 55 → 56; atlanan 0), Tek Kapı `npm test` 35 + 14. Sözleşme ölçümü: 8 GET
  (openapi, health, ayarlar, üç bölümün danışmanları, ekaraca, bir öğrenci). Geçici LocalDB veritabanında (migration
  zinciri `BolumGorevAtamaEpostasi` dahil uygulandı) `ekran-goruntuleri.mjs --sadece kurumsal` ile **tek**
  `POST /hesap/dogrula` (ekaraca): giriş oldu, Uygulamalarım 12 kart; Hesabım rolleri Akademisyen, Bölüm başkanı
  (Bilgisayar Mühendisliği), Danışman, Mezuniyet komisyonu üyesi, Bölüm kurulu üyesi; Danışmanlık öğrenci listesi (8
  satır), Danışman atama, Lisans Projeleri eşleştirme, ÇAP-Yandal başvuru onayı, Bölüm Kurul toplantıları ve Mezuniyet
  adayları fakülte verisiyle (kesinti notu yok); Bölüm yönetimi danışman notuyla, API'den 6 danışman + yerel kullanıcılar.
  Öğrenci girişi kapalı olduğu için öğrenci POST'u ve OBİS anasayfası elle denenmedi (testlerle). Gerçek `SelcukSSO`
  veritabanında `BolumGorevAtamalari` 0 kayıt (taşınacak 0, eşlenemeyen 0; migration henüz uygulanmadı:
  `python start.py --kurulum`). Veritabanı silindi, uygulamalar durduruldu.
- R23 (2026-12-07, migration denetimi ve ret metni): `dotnet build` (0 uyarı), `dotnet test SelcukSSO.sln` (varsayılan paralel; 18 proje,
  **1402** test, başta 1392; yalnızca Identity 582 → 592, hepsi geçti), Tek Kapı `npm test` 35 + 14. Geçici LocalDB veritabanıyla
  (`ConnectionStrings__SelcukSSO` ortam değişkeniyle; geliştirme veritabanına dokunulmadı, iş sonunda silindi) elle 4/4:
  (a) boş veritabanıyla kimlik sunucusu 3 koduyla durdu (6 bekleyen migration adıyla ve çözümle), `python start.py` hiçbir uygulama başlatmadı;
  (b) `--kurulum --deneme` 6 migration'ı "uygulanacak" diye listeledi, veritabanında 0 tablo kaldı; (c) `--kurulum` 6 migration'ı uyguladı
  (17 tablo, geçmişte 6 kayıt), ikinci çalıştırma "güncel" dedi; (d) normal başlatma açıldı (discovery 200). Ön kontrolün migration
  adımı ölçülen ~7 sn (6,8-7,6 sn; `dotnet run` ile). Yenilenen görüntü: `docs/tasarim/d2/yonetim-erisim-kisiti-403-acik.png` ve `-koyu.png`
  (mobil sürümü yok: o ekran `mobil: false` ile çekilir). Fakülte API'sine bu işte yeni bir istek eklenmedi (start.py'nin mevcut GET /health
  ön kontrolü dışında).
- R22 (2026-12-07, bölüm uygulama erişimi): `dotnet build` (0 uyarı), `dotnet test SelcukSSO.sln` (varsayılan paralel; 18 proje,
  **1392** test, başta 1367; Identity 557 → 582, hepsi geçti), Tek Kapı `npm test` 35 + 14. Geçici LocalDB veritabanında
  (geliştirme veritabanına dokunulmadı; migration `BolumErisimKisitlari` uygulandı, iş sonunda veritabanı silindi) elle
  14/14: komisyon.test İntibak'a girmişken baskan.test `intibak_komisyonu` erişimini kapattı; İntibak oturumu ~0,5 sn
  içinde kapandı, yeniden girişte 403 + ek satır, Uygulamalarım'da İntibak kartı gizlendi, Mezuniyet oturumu ve kimlik
  sunucusu oturumu açık kaldı; yeniden açınca giriş çalıştı ve hiçbir oturum kapanmadı. Yeni görüntüler: `docs/tasarim/d2/yonetim-erisim-*`,
  tez 52.

- R25 (2026-12-11, uyum modunda özelliklerimiz, demo parola eşitlemesi, paket yamaları): `dotnet build` **0 uyarı**
  (NU190x dahil; önce 160 NU1902/NU1903), `dotnet test SelcukSSO.sln` (varsayılan paralel; 18 proje, **1503** test, başta
  1459; Identity 641 → 650, Istemci.Ortak 39 → 64, Otomasyon.Ortak 115 → 125; atlanan 0), Tek Kapı `npm test` 35 + 14.
  Geçici LocalDB veritabanında uyum modu (`--teksifre` iki örnek + `--sadece intibak`): komisyon.test'in İntibak
  sayfasında "Uygulamalarım" bağlantısı `http://localhost:5000/`; baskan.test'in İntibak için değiştirdiği
  `EnFazlaMuafAkts` 4-16 sn içinde "bölüm değeri" etiketiyle göründü (varsayılan notu yok); R22 kısıtı kapatılınca açık
  İntibak oturumu kapandı, yeniden giriş 403 + kısıt cümlesi, açınca giriş 200. DemoParola önce rastgele, sonra kitin
  parolası (yalnızca ortam değişkeni) ile ikinci açılışta günlükte "TekSifre demo hesapları: 7 hesabın parolası
  eşitlendi."; ardından kitin aracı .NET ve Node örneklerine **9/9** ve **9/9**. Veritabanı silindi, uygulamalar
  durduruldu; fakülte API'sine yalnızca start.py ön kontrolü (GET), `POST /hesap/dogrula` 0.

- R24 (2026-12-11, TekSifre yerine geçme): `dotnet build` (0 uyarı), `dotnet test SelcukSSO.sln` (varsayılan paralel; 18 proje,
  **1459** test, başta 1402; Identity 592 → 641, Istemci.Ortak 31 → 39), Tek Kapı `npm test` 35 + 14. Kitin .NET ve Node örnekleri
  ve kit doğrulama aracı önce yerel TekSifre'ye, sonra hiçbir ayarı değiştirilmeden bizim sunucumuza karşı **9/9** (ikisi de);
  Node örneğiyle girişten sonra Demo OBİS parola sorulmadan açıldı, Node'dan çıkınca OBİS oturumu kapandı. Klasörle açılışta
  devralma, mod kapanınca geri dönüş ve R22 ekranı elle doğrulandı. Geçici LocalDB veritabanı silindi, uygulamalar durduruldu;
  fakülte API'sine yalnızca start.py ön kontrolü (GET), `POST /hesap/dogrula` 0. Ayrıntı [teksifre-uyumu.md](teksifre-uyumu.md).

- R21 (2026-12-07, TekSifre uyum modu): `dotnet build` (0 uyarı), `dotnet test SelcukSSO.sln` (varsayılan paralel; 18 proje,
  **1367** test, başta 1268; Identity 458 → 557). Kit doğrulama aracı örnek istemciye (`ornekler/teksifre-ornek-istemci`,
  :5401) karşı **9/9** geçti. Demo OBİS ile elle: örneğe girdikten sonra OBİS parola sorulmadan açıldı (yalnızca kendi
  "izin ver" onayı); örnekten çıkınca OBİS oturumu kapandı ve yeniden girişte parola soruldu. Geçici LocalDB veritabanı
  silindi, uygulamalar durduruldu; fakülte API'sine istek atılmadı. Ayrıntı [teksifre-uyumu.md](teksifre-uyumu.md).

- R20b (2026-12-06): Mock modunda şart okuma ve ayarlanabilir önbellek. `dotnet build` (0 uyarı), `dotnet test SelcukSSO.sln`
  (varsayılan paralel; 18 proje, **1268** test, başta 1231), Tek Kapı `npm test` (35 + 14). Elle doğrulama geçici LocalDB
  veritabanında (kimlik sunucusu + İntibak, Mock modu, Development ayarı 15 sn): baskan.test `EnFazlaMuafAkts`'i 120'den
  90'a çekti; İntibak ekranında (komisyon.test) yeni değer değişiklikten 14,7 sn sonra göründü ("bölüm değeri" etiketiyle,
  varsayılan notu yok; ilk koşuda 15,0 sn). Veritabanı silindi, uygulamalar durduruldu; geliştirme veritabanına (`SelcukSSO`)
  migration uygulanmadı. Gerçek test API'sine istek atılmadı.
- R20 (2026-12-06): `dotnet build` (0 uyarı), `dotnet test SelcukSSO.sln` (varsayılan paralel; 18 proje, **1231** test, başta 1169),
  Tek Kapı `npm test` (35 + 14). Migration `20261206192325_BolumSartDegerleri` geçici bir LocalDB veritabanında
  (`dotnet ef database update --connection …`) elle uygulandı: sütunlar, benzersiz indeks ve aynı anahtarın ikinci
  eklemesinin reddi doğrulandı, veritabanı silindi (otomatik test yalnızca SQLite). Geliştirme veritabanına (`SelcukSSO`)
  uygulanmadı: `dotnet ef database update --project src/Selcuk.Identity` gerekir (`start.py --kurulum` migration
  uygulamaz). Gerçek test API'sine istek atılmadı.
- Ekran görüntüleri: `--ekranlar yonetim-sartlar-liste,yonetim-sartlar-hata,yonetim-sartlar-otomasyon` ile 9 yeni d2
  PNG ve tez 51; mevcut PNG'ler değişmedi.
- Aşağıdaki maddeler önceki adımlara aittir.

- R19 (2026-12-04): `dotnet build` (0 uyarı), `dotnet test SelcukSSO.sln` (varsayılan paralel; 18 proje, **1169** test),
  Tek Kapı `npm test` (35 + 14). Migration geçici bir LocalDB veritabanında elle uygulandı ve veritabanı silindi
  (otomatik test yalnızca SQLite). Geliştirme veritabanına (`SelcukSSO`) uygulanmadı:
  `dotnet ef database update --project src/Selcuk.Identity` gerekir. Gerçek test API'sine istek atılmadı.
- Ekran görüntüleri: `--sadece yonetim` ile 12 yeni d2 PNG ve tez 49-50; mevcut PNG'ler değişmedi (başkanın eski
  Uygulamalarım görüntülerinde yeni bağlantı görünmez).
- Aşağıdaki maddeler önceki adımlara aittir.

- Bu adımda çalıştırıldı ve geçti: `dotnet build` (0 uyarı), `dotnet test SelcukSSO.sln` (varsayılan paralel; 18 .NET test
  projesi, **1131** test), Tek Kapı `npm test` (**49** kontrol: 35 + 14). Sayılar `docs/test-kapsami.md`'de.
- Ekran görüntüleri: 96 ekran / 276 d2 PNG ve 48 tez görseli (son toplu yenileme R17). R18'de yalnızca aday tablosunu
  gösterenler yenilendi: 5 d2 PNG ile tez 18 ve 48 (48 gerçek test API'siyle, tek kurumsal girişle).
- Son uçtan uca (R16, yerel, gerçek test API'si): `ekaraca` ile Lisans Projeleri, Bölüm Kurul ve ÇAP-Yandal; yerel
  `baskan.test` ile eski örnek veri.
- Kod kapsamı R17 ve R18'de yeniden ölçülmedi; geçerli ölçüm 2026-12-03 (R16): satır %93,4 (11888 / 12722), dal %79,7
  (3763 / 4722).

## Bu adımın değişiklikleri (R27)

- `ekran-goruntuleri.mjs` ve `olcum-calistir.ps1`: uygulamaları `run-all.ps1 -ArkaPlan` ile başlatır, `finally`'de
  yalnızca kendi PID kayıtlarını `durdur-hepsi.ps1` ile kapatır ve portların boş olduğunu denetler (KNOWN_ISSUES R47);
  veritabanını `--migration-uygula` ile hazırlar (0/4/5 kodları için mesaj).
- `ornekler/teksifre-ornek-*`: kit dosyaları ve `node_modules` deponun dışına (`%LOCALAPPDATA%\selcuk-sso\teksifre`,
  `-KitKlasoru` veya `SELCUK_TEKSIFRE_KIT`).
- `KurumsalHesap:OgrenciNoKurali` (`Yok` | `EpostaYerelKismi`, varsayılan `Yok`); varsayılanda davranış aynı.
- `start.py --kurulum --deneme` artık "Kurulum tamam" yerine "Deneme tamam" yazar.
- README başı teslim özeti olarak yeniden yazıldı; test-kapsami, KNOWN_ISSUES (R24, R41, R43, R47, R48), DECISIONS.

## Önceki adım (R26)

- `Selcuk.Otomasyon.Ortak/FakulteApi.cs` (2.1.0 uçları, `FakulteDurumu.SozlesmeUyusmuyor`), `Kurumsal/KurumsalApiIstemcisi.cs`,
  `Kurumsal/KurumsalAyarKaynagi.cs` (yeni; `/ayarlar` 5 dk önbellek, hata 30 sn), `KurumsalGiris.cs`, `KurumsalRolleri.cs`,
  `Yonetim/BolumBaskaniPolitikasi.cs`, `Yonetim/BolumYonetimi.cs`, `Data/BolumGorevAtamasi.cs` + migration
  `BolumGorevAtamaEpostasi`, `KurumsalKimlik.PersonelEposta`, Melez veri kaynakları (Danışmanlık, Mezuniyet, ÇAP-Yandal,
  Lisans Projeleri, Bölüm Kurul, Demo OBİS). Ayrıntı: [fakulte-test-api.md](api-sozlesmeleri/fakulte-test-api.md),
  [DECISIONS](DECISIONS.md), sınırlar: R42-R46. Testler: 1503 → 1526.

## Önceki adım (R23)

- `Data/MigrasyonKomutlari.cs` (`IMigrasyonKaynagi`, `EfMigrasyonKaynagi`, çıkış kodları 0/2/3/4/5), `Program.cs`: `builder.Build()`'den
  hemen sonra (hiçbir hosted service başlamadan) `--migration-durumu` / `--migration-uygula` seçenekleri ve yalnızca SQL Server'da
  çalışan açılış denetimi; `start.py`: ön kontrol, `--kurulum` ve `--kurulum --deneme` migration adımı; `_ErisimReddedildi.cshtml`: kısıt
  reddinde yalnızca kısıt cümlesi, "sen" hitabıyla. Karar: [DECISIONS](DECISIONS.md), sınırlar: R41. Testler: 1392 → 1402.

## Önceki adım (R22)

- Tablo `BolumErisimKisitlari` (migration `20261206234254_BolumErisimKisitlari`), `Yonetim/BolumErisimi` (tek erişim kararı),
  `Yonetim/BolumErisimYonetimi`, `Pages/Yonetim/Bolum/Erisim`, `IstemciErisimi.KararAsync` (`ErisimKarari`), Uygulamalarım
  süzmesi, Authorize 403 + ek satır, `BackChannelLogoutGonderici.KullaniciIstemciOturumlariniKapatAsync`,
  `TokenIptali.KullaniciIstemciyiIptalEtAsync`, iki denetim olayı. Karar ve riskler: [DECISIONS](DECISIONS.md), tehdit modeli
  E14-E15, R40. Testler: 1367 → 1392.

## Önceki adım (R20)

- Yeni `src/Selcuk.Sartlar` (şart kataloğu: tür, birim, sınır, adım, sabit gerekçesi). Kimlik sunucusu: `BolumSartDegerleri`
  tablosu, `Pages/Yonetim/Bolum/Sartlar` ("Görevler" / "Şart değerleri" sekmeleri), `Yonetim/BolumSartYonetimi`,
  korumalı okuma ucu `GET /api/bolum-sartlari/{uygulama}` (`client_credentials`, `bolum-ayarlari.oku`), iki denetim olayı,
  `Roller.BolumBaskaniAtayabilir`'e `cap_yandal_koordinatoru` ve `iskur_sorumlusu`.
- Otomasyonlar: `BolumSartlari<T>` / `BolumSartDeposu` (önbellek süresi `BolumSartlari:OnbellekSuresi`: varsayılan 5 dk, Development'ta 15 sn; varsayılana düşme + not; R20b'den beri Mock modunda da okur, yalnızca secret yoksa okumaz);
  10 otomasyonun şart kullanan ekranları kayıt bazında değerlendirir ve "bölüm değeri" etiketi gösterir (Bölüm Kurul'un
  değerleri sabit olduğu için değişmedi; Staj'ın şartı yok).
- Karar ve riskler: [DECISIONS](DECISIONS.md), tehdit modeli E11-E12, R37.
- Testler: 1169 → 1231 (R20) → 1268 (R20b).

## Önceki adım (R19)

- Kimlik sunucusu: `Yonetim/` (politika, liste ve atama, kurumsal rol birleştirme), `Pages/Yonetim/Bolum`, `auth_time`,
  `BolumGorevAtamalari` tablosu (migration `20261204105155_BolumGorevAtamalari`), üç denetim olayı, başkana görünen
  bağlantı. `Roller.BolumBaskaniAtayabilir`.
- `CsrfTests`'e iki yeni POST işleyicisi senaryosu eklendi (envanter testi yeni işleyici için senaryo ister).
- Testler: 1131 → 1169.

## Önceki adım (R18)

- Mezuniyet "Mezuniyet adayları" (Melez ve Mock): sütunlar birleştirildi, düğmeler yan yana ("Onayla", "Eksik"),
  stiller yalnızca `.aday-tablosu` (Mezuniyet `site.css`). 1280 ve 1440 px'te yatay kaydırma yok (KNOWN_ISSUES R33).
- "Dekanlığa gidecek liste" ve "Gelen mezuniyet listeleri" ölçüldü: 1280 ve 1440 px'te taşma yok, değişmedi.
- "Dekanlığa gidecek liste": gönder düğmesinin altına boşluk (`.dekanlik-gonder`). Bu ekranın depoda görüntüsü yok.
- Testler: 1129 → 1131; hiçbiri silinmedi veya değiştirilmedi.

## Önceki adım (R17, kapanış)

- Gösterim hesabı (sicil 7121) `EkRoller`'ine `mezuniyet_komisyonu` eklendi (kullanıcı onayıyla); `start.py` açıklaması.
- "Melez" modda otomasyon alt bilgisi banda uyarlandı.
- Bütün ekran görüntüleri yenilendi, tez 48 (Mezuniyet adayları) eklendi.
- Testler: 1126 → 1129; `KurumsalGirisTests`'te tek beklenti (tam rol listesi) güncellendi, silinen yok.
- Bilinen kusur: Melez "Mezuniyet adayları" tablosu 1440 px'te karta sığmıyor, "İşlem" sütunu yatay kaydırılıyor (R18'de giderildi).

## Önceki adım (R16)

- "Melez" mod: Mezuniyet (komisyon, bölüm ve fakülte sekreteri listeleri), ÇAP-Yandal (öğrenci GNO'su; başvuranın GNO ve
  sınıfı), Lisans Projeleri (eşleştirme), Bölüm Kurul Karar (kurul üyeleri, yeter sayı). `FakulteApiIstemcisi`'ne
  bölüm/fakülte yardımcıları ve Debug istek sayacı.
- "Temsili ekran" bandı Melez modda kaynağı söylüyor; Token İnceleme'de sicil/ogrenci_no açıklamaları; KNOWN_ISSUES R30.
- Ekran görüntüleri: değişen 6 ekran (d2) ve tez 45-47 (`--sadece kurumsal`).
- Gösterim hesabına `mezuniyet_komisyonu` **eklenmedi** (mevcut bir testi değiştirmek gerekirdi; öneri).
- Testler: 1104 → 1126; hiçbiri silinmedi veya değiştirilmedi.

## Önceki adım (R15, fakülte verisi, melez mod)

- Kimlik sunucusu: `sicil`/`ogrenci_no` claim'leri (id_token + userinfo; access token'da yok), öğrenim durumuna göre
  giriş engeli. Şema ve paket değişmedi.
- `Selcuk.Otomasyon.Ortak`: `FakulteApiIstemcisi`, "Melez" modu, `KullaniciKapsami.Sicil/OgrenciNo`, kesinti notu ve
  rozet. `Selcuk.Roller/FakulteKurallari` (bölüm ve unvan kuralı tek yerde).
- Danışmanlık ve Mezuniyet melez veri kaynakları, Demo OBİS anasayfa tablosu; diğer sekiz otomasyon `Mock`.
- Testler: 1047 → 1104; hiçbiri silinmedi veya değiştirilmedi.

## Önceki adım (R14, kurumsal hesapla giriş)

- `src/Selcuk.Identity/Kurumsal/` (yeni), giriş sayfası (alan etiketi "Kullanıcı adı veya üniversite e-postası"), üç
  denetim olayı, `KurumsalHesap` ayarları. Veritabanı şeması değişmedi (hesap `AspNetUserLogins` ile işaretlenir); yeni
  paket yok.
- Yerel şifresi olmayan hesapta şifremi unuttum/sıfırlama/değiştirme kapalı; 2FA kapatma ve kod yenileme şifreyi API'ye
  sorar ([DECISIONS](DECISIONS.md)).
- `start.py`: test API'si ön kontrol satırı (yalnızca uyarı) ve `TEST_KULLANICILARI.md`'de kurumsal örnek hesap.
- Otomasyonlar, Demo OBİS ve Demo API API'ye **bağlanmadı** (sonraki adım; [NEXT_TASKS](NEXT_TASKS.md)).
- Testler: 978 → 1047 (+69 Identity); hiçbiri silinmedi veya değiştirilmedi.

## Önceki adım (R13, test hesapları)

- Altı gösterim hesabı (203011002, hoca.test, baskan.test, sekreter.test, fakultesekreter.test, komisyon.test) bu
  bilgisayarın user-secrets'ında akılda kalır, politikaya uyan şifreler aldı; depoda şifre yok. Diğer hesapların,
  ölçüm kullanıcılarının ve istemci sırlarının değerleri değişmedi. `start.py --kurulum` değişmedi (her şeyi rastgele
  üretir). Karar gerekçesi [DECISIONS.md](DECISIONS.md).
- `BaslangicVerisi`: yalnızca Development'ta ve yalnızca `GosterimHesaplari` için veritabanı şifresi user-secrets'tan
  farklıysa Identity ile sıfırlanır; `SifreDegisikligi.SifirlandiAsync` (artık isteğe bağlı denetim ayrıntısı alır)
  oturumları kapatır ve denetim yazar.
- `start.py`: `TEST_KULLANICILARI.md` üretimi (her başlatmada ve `--hesaplar`), `.gitignore`'a eklendi.
- 203011001: iki aşamalı doğrulama yerel veritabanında **açık** (kapatılmadı) ve şifresi user-secrets'taki değerden
  farklı; eşitleme kapsamında olmadığı için ikisi de değişmedi.
- Testler: 970 → 978 (+8 Identity); hiçbiri silinmedi veya değiştirilmedi.

## Önceki adım (R12, son arayüz düzeltmeleri, kapsam ve ekran görüntüleri)

- **A1 (otomasyonlar):** 600 px altında üst çubuk tek satır: uygulama adı ellipsis (metin DOM'da tam), "Uygulamalarım"
  yalnızca ızgara simgesi (CSS ile çizilir; metin `font-size: 0` ile görsel olarak gizli ama ekran okuyucuya açık), hesap
  düğmesi sağda, 44x44 px hedefler. Yalnızca `otomasyon.css`; işaretleme değişmedi (mevcut testler `<span>Ad</span>` ve
  `<a class="uygulamalarim-baglantisi" …>Uygulamalarım</a>` biçimini sabitliyor). Geniş ekran aynı.
- **A2:** ana sayfadaki kısayol listesinde menü simgeleri (`MenuSimgeleri.Isaret`; `aria-hidden`, bağlantı metni ve adresi aynı).
- **A3 (kimlik sunucusu):** hesap düğmesinde görünen ad (ad soyad, gövde yazı tipi; boşsa kullanıcı adı); menüde görünen ad,
  altında kullanıcı adı (Mono, ikincil) ve kullanıcı türü. Açılır liste başlığı üst çubuktan açık renk miras alıyordu (beyaz
  zeminde okunmuyordu); mürekkep rengi verildi.
- **A4:** 11 otomasyon kartının açıklamasından "(temsili, örnek veri)" eki çıkarıldı; ilk otomasyon grubunun başlığının
  üstünde tek satırlık not ("Bölüm otomasyonları temsili ekranlardan oluşur ve örnek veri gösterir."), yalnızca otomasyon
  kartı gören kullanıcıda ve bir kez. Otomasyonların kendi "Temsili ekran" bandı değişmedi.
- **A5:** Demo OBİS "OB" (`obis`, #2A6AB0 / #E4EEF8 açık 4,72:1, #9CC7F2 / #16324D koyu 7,43:1) ve Demo Yemekhane "YM" (`nar`,
  #9C3D54 / #F7E4E9 açık 5,37:1, #E99AAE / #3B1E28 koyu 6,92:1) simge ve vurgu (istemci kaydı, `site.css`, `IndexModel.VurguRenkleri`).
- Kod kapsamı yeniden ölçüldü (yukarıda), bütün ekran görüntüleri ve tez görselleri yenilendi: 96 ekran, `docs/tasarim/d2` 276
  PNG, tez 01-44 (yeni: 42 Staj defterim, 43 aynı ekran 390 px, 44 Hesabım; d2'ye Hesabım, Staj defterim eklendi).
  Görüntülerde gerçek veri yok (kurgusal test numaraları, `@test.local`, Tek Kapı'da sahte bilgiler).
- Testler: 928 → 970 (+42: Identity +10, Staj +2, 10 otomasyonun ortak tabanında +3 × 10); hiçbiri silinmedi. Tek istisna:
  `OtomasyonIstemcileriTests.Simge_kayittan_geliyor_…` testinin "simgesiz kayıt" kurulumu (Demo OBİS artık simge taşıdığı için
  simge/vurgu özelliği silinmiş kopyası kaydedilir; assert'ler aynı).

## Önceki adım (R11, fakülte sitesinden esinlenen yerleşim)

- Kimlik sunucusu sayfalarına ve bölüm otomasyonlarının ortak düzenine fakülte sitesinin sayfa yerleşiminden dört öğe
  eklendi (yeniden tasarım değil; renkler `selcuk.css` token'ları, yazı tipi aynı; gerekçe ve neden kopyalanmadığı
  [DECISIONS.md](DECISIONS.md)): koyu lacivert üst çubuk, h1 altında kısa kalın çizgi, gezinti yolu, ikonlu sol menü
  (otomasyonlarda ayrıca beyaz yuvarlatılmış gölgesiz kartlar). Değişen yerler: `Selcuk.Otomasyon.Ortak` (`otomasyon.css`,
  `_OtomasyonDuzen`, `_OtomasyonMenuListesi`, yeni `GeziniYolu`, `MenuSimgeleri`, `_GeziniYolu`, `_MenuSimgeleri`,
  `MenuOgesi.Simge`), 11 otomasyonun menü tanımları (yalnızca `Simge`), kimlik sunucusu (`site.css`, `_GeziniYolu`, Hesabım,
  Şifre değiştir, Güvenlik geçmişi ve İki aşamalı doğrulama ayarları sayfaları). `_SelcukDuzen`, `selcuk.css`,
  `Selcuk.Arayuz/wwwroot`, Demo OBİS, Demo Yemekhane, Demo API ve Tek Kapı değişmedi.
- Gezinti yolu: otomasyonlarda "Uygulamalarım / Otomasyon adı / Ekran adı" (ilk bağlantı Authority kökü); kimlik sunucusunda
  yalnızca Hesabım ve alt sayfaları; giriş, girişin ikinci adımı (`Account/IkiAdim`), onay, çıkış ve hata sayfalarında yok.
- `start.py` tutarlılık testi (`StartPyTutarlilikTests`): start.py'deki test kullanıcıları, roller ve kullanıcı-uygulama
  eşlemesi koddakiyle karşılaştırıldı; **uyuşmazlık çıkmadı**, start.py değişmedi.
- `scripts/ekran-goruntuleri.mjs`: `--cikti <klasör>` (docs dışına yazar, docs PNG'lerine dokunmaz) ve `--ekranlar <ad,...>`
  eklendi; yeni `hesabim` ekranı. docs/ altındaki PNG'ler R11'de yenilenmedi (R12'de toplu yenilendi); önizleme
  `TestResults/onizleme/` (`.gitignore`'da).
- Testler: 818 → 928 (+110: Identity +7, Otomasyon.Ortak +17, Staj +6, 10 otomasyonun ortak tabanında +8 × 10); hiçbiri
  silinmedi, hiçbiri zayıflatılmadı ve değiştirilmedi.

## Önceki adım (R10, Demo OBİS arayüzü ve start.py)

- Demo OBİS arayüzü yeniden tasarlandı (yalnızca `src/Selcuk.Demo.Obis` ve testleri): mavi üst şerit ("Demo OBİS · Öğrenci
  Bilgi Sistemi", "Test" rozeti, hesap menüsünde yuvarlak baş harf görseli), gri sekme çubuğu (kare amblem alanında projenin
  kendi kapı işareti), sabit "Demo ekran" bandı, açık mavi sayfa başlığı şeridi, renkli bilgi kutuları. Yeni öğrenci
  ekranları: Onay Takip, Son Yıl Notları, Transkript, Harç Durumu, Sınav Tarihleri, Uzaktan Eğitim, Uzaktan Sınav, YKK
  Kararı (Not Durumu = mevcut `/Notlarim`, adres değişmedi, Demo API'den). Akademisyen: Anasayfa + Ders Yönetimi. Token
  İnceleme hesap menüsünde. Temsili düğmeler tek `/TemsiliIslem` POST ucuna (antiforgery zorunlu, veri değişmez). Örnek veri
  (`Data/OrnekOgrenciVerisi.cs`) uydurma ve 203011001-003 için ayrı ayrı. Gerçek kurum logosu, duyuru metni, adresi ve giriş
  formu yok; simgeler yerel SVG; CSP, `selcuk.css` ve `Selcuk.Arayuz/wwwroot` değişmedi. Mavi tonlar ve kontrast oranları
  `site.css` başlığında (açık ve koyu tema).
- `start.py` (depo kökü): ön kontrol (Python, .NET 10, LocalDB + veritabanı, sertifika, user-secrets anahtar adları,
  portlar), `run-all.ps1 -ArkaPlan` ile başlatma, her portun https cevabını bekleme, durum tablosu, test kullanıcıları
  (şifresiz), tarayıcı, Ctrl+C / `--durdur` ile kapatma ve doğrulama; `--kurulum [--deneme]` eksik user-secrets'ı üretir
  (var olana dokunmaz, değer yazmaz). Tek Kapı başlatılmaz.
- Testler: Demo OBİS 31 → 63 (+32); toplam 786 → 818; hiçbiri silinmedi, hiçbiri zayıflatılmadı.
  `CsrfTests.Senaryolar` listesine yeni POST işleyicisi (`TemsiliIslem`) eklendi (test, yeni işleyici için senaryo ister);
  `ObisFactory` sahte kimliğe kullanıcı adı, ad ve e-posta başlıkları aldı.
- `scripts/ekran-goruntuleri.mjs`: OBİS grubuna Transkript ve dar ekran çekimleri eklendi; yalnızca OBİS grubu çekildi
  (`--sadece obis`: 13 ekran, 6 tez görseli); OBİS PNG'leri aynı adlarla yenilendi, tez 39-41 eklendi (tez görseli toplamı 41).

## Önceki adım (R9, ölçüm, ekran görüntüleri ve belgeler)

- Performans ölçümü yayın (Release) derlemesiyle yenilendi: `scripts/olcum-calistir.ps1 -Yapilandirma Release`
  (`run-all.ps1` da `-Yapilandirma` alır). İki Release turu, bir Debug turu ve 26 Ekim kodunun (`07121a6`) bugünkü
  makinede Debug turu alındı; hepsi 100 deneme, hata yok. Sonuç: Release ile Debug arasında ölçülebilir fark yok (ilk giriş
  p50 ≈ 204-211 ms); verim 25 eşzamanlı kullanıcıda doyuyor (≈49-53 giriş/sn). 26 Ekim'deki 123 ms'lik tek kullanıcılı
  süre yeniden elde edilmedi: aynı kod bugün 207 ms verdi, fark kod veya derleme türünden değil ortamdandır (nedeni
  ölçülmedi). Tablo: `docs/olcumler/derleme-karsilastirmasi-2026-11-24.md` (`scripts/olcum_derleme_karsilastir.py`);
  `karsilastirma.md` ve grafikleri en yeni tura göre yeniden üretildi. Eski 26 Ekim dosyaları değişmedi.
- `tools/Selcuk.Olcum/Rapor.cs`: ölçüm raporundaki "Debug derleme" ifadesi sabitti, aracın derleme türünü yazıyor.
- Ekran görüntüleri toplu yenilendi: 91 ekran, 266 PNG (`docs/tasarim/d2`), 38 tez görseli. Yeni: Uygulamalarım gruplu
  (baskan.test) ve öğrenci gözüyle, otomasyonda ve Demo OBİS'te "Uygulamalarım" dönüş bağlantısı (tez 35-38). `scripts/
  ekran-goruntuleri.mjs` düzeltmeleri: giriş sayfası istek sınırına takılmamak için giriş hız ayarı, İŞKUR öğrencisi
  2FA'sız 203011002, onay zaten verilmişse geçen Staj başkan akışı. Güvenlik geçmişinde IP (`::1`) artık aralıksız.
  `docs/tez-gorselleri/README.md` eklendi.
- Belgeler son duruma göre düzeltildi (test sayısı, kapsam, ölçüm, NEXT_TASKS, KNOWN_ISSUES, mimari, roller).

## Önceki adım (R8, güvenlik ve testler)

- R21 (kararsız test) kapandı: kök neden `WebApplicationFactory`'nin `DeferredHost.StartAsync`'inin, `app.Run()` ile
  başlarken `ValidateOnStart` hatası yüzünden hemen dispose edilen host'a erişmesiydi (`ObjectDisposedException`).
  Otomasyon ayar doğrulaması `UseSelcukOtomasyon` içinde, host başlamadan fırlıyor (üretimde de aynı Türkçe hatayla
  açılış durur). `OturumBiletDeposu` ad alanı `Selcuk.Istemci.Ortak` oldu (testlere yalnızca `using` eklendi).
- CSRF (R13 kapandı): `CsrfTests` (Identity 15, Demo OBİS 2, Demo Yemekhane 4); POST işleyicisi listesi çalışan
  uygulamadan toplanır, antiforgery'siz 400 ve yan etkisizlik, token'la aynı istek 400 almaz; protokol uçları antiforgery
  beklemez.
- Rol değişikliği (R19 kapandı): `RolDegisikligiIslemi` (servis; arayüz/uç nokta yok), `BaslangicVerisi` çağırır; rol
  kümesi değişince güvenlik damgası + Back-Channel Logout + token iptali + `RolDegisti` denetim kaydı; değişmiyorsa hiçbir
  şey. `RolDegisikligiTests` (6).
- Kod kapsamı yeniden ölçüldü (11 otomasyon, Otomasyon.Ortak, Roller, Arayuz dahil): satır %91,7, dal %77,4
  (`docs/test-kapsami.md`); `scripts/kapsam_birlestir.py` eklendi.
- Testler: +27 (Identity 21, Demo OBİS 2, Demo Yemekhane 4), hiçbiri silinmedi.

## Önceki adım (R7, kullanılabilirlik)

- Uygulamalarım: kartlar istemci `grup` özelliğine göre h2 başlıklı gruplarda (Kampüs uygulamaları, Öğrenci işleri,
  Kurullar ve komisyonlar, Kalite ve analiz; grupsuz "Diğer"); kartı olmayan grup gösterilmez. Tek Kapı kaydı değişmedi.
- Demo OBİS ve Demo Yemekhane: üst çubukta "Uygulamalarım" bağlantısı (`KimlikSunucusuBilgisi`, otomasyonlarla ortak
  türetme) ve sunucu tarafı oturum (`OturumBiletDeposu` `Selcuk.Istemci.Ortak`'a taşındı, `AddSelcukSSO` seçeneği
  `SunucuTarafliOturum`, varsayılan kapalı; şablon ve iki demo açar). KNOWN_ISSUES R15 kapandı.
- Güvenlik geçmişi: IP adresi gövde yazı tipiyle ve tabular rakamla (R20 kodda kapandı; PNG'ler R9'da yenilendi).
- Uçtan uca ölçüm (run-all.ps1 -ArkaPlan, geçici betik, baskan.test, 11 uygulama sırayla): localhost Cookie başlığı
  31.022 bayt (demolar 4 parçalı çerez) → 6.740 bayt (demo başına tek 304 karakterlik çerez); hiçbir yanıtta 431 yok;
  öğrenciyle Demo OBİS Notlarım (Demo API çağrısı) ve Token İnceleme çalıştı. Token yenileme (15 dk) uçtan uca beklenmedi;
  yenileme testleri Istemci.Ortak.Tests'tedir.
- Testler: +24 (Identity 5, Istemci.Ortak 10, Demo OBİS 5, Demo Yemekhane 4), hiçbiri silinmedi.

## Önceki adım (kullanılabilirlik)

- Otomasyonların ortak düzeni (`_OtomasyonDuzen`): giriş yapmış kullanıcının üst çubuğunda hesap menüsünün solunda
  "Uygulamalarım" bağlantısı (kimlik sunucusunun kök adresi; `Kimlik:Authority`'den `OtomasyonBilgisi.KimlikSunucusuKoku`
  ile, yalnızca https veya `http://127.0.0.1`; aynı sekme; betik gerekmez). Stil `otomasyon.css`'te. Ekran görüntüleri
  (üst çubuk değişti) R9'da yenilendi.
- `scripts/run-all.ps1`: `-Sadece <adlar>` (seçili uygulamalar; kimlik sunucusu her zaman), `-ArkaPlan` (gizli pencere,
  `logs/<uygulama>.log`, PID kaydı `logs/run-all.pids`); `scripts/durdur-hepsi.ps1` yalnızca kayıttaki PID'leri ve alt
  işlemlerini durdurur. Varsayılan davranış ve `-TekKapi` değişmedi. Betik kodlaması UTF-8 BOM'lu (diğer betiklerle aynı).
- Testler: +43 (Otomasyon.Ortak 12, Staj 1, ortak `OtomasyonTemelTestleri` 3 × 10 otomasyon), hiçbiri silinmedi.

## Aşama ve son işler

Adım 1-8 (çekirdek → ölçüm), Köprü A-C (Tek Kapı), Tasarım D1/D2, rol modeli, otomasyon şablonu + Staj, ardından
İntibak/Mezuniyet/ÇAP-Yandal, belge sistemi, ardından Etik Kurul/Bölüm Kurul Karar/Lisans Projeleri, ardından Öğrenci
Danışmanlık/İŞKUR/MÜDEK/Sınav Başarısı Analizi (11 otomasyonun sonuncuları). Git geçmişi:
`git log --oneline`. Proje bitirme tezi için ölçüm ve
değerlendirme aşamasında; yeni özellik yerine ölçüm/yönetim paneli/production hazırlığı bekliyor.
