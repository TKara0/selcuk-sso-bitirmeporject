# Test kapsamı

Sayılar elle sayılmadı: .NET testleri `dotnet test <proje> --no-build --list-tests` çıktısından (her `[InlineData]`
satırı ayrı test), Tek Kapı kontrolleri `npm test` çıktısından ("35 kontrol geçti.", "14 SSO kontrolü geçti."), kod
kapsamı `dotnet test SelcukSSO.sln --collect:"XPlat Code Coverage"` (test projelerinde zaten olan
`coverlet.collector` 6.0.4) ile üretilen Cobertura raporlarından alındı. Test
sayıları R13 adımında (2026-11-26) yeniden ölçüldü: bütün çözüm varsayılan paralel ayarla adımın başında (970) ve sonunda (978, hepsi geçti) çalıştırıldı, Identity ayrıca `--list-tests` ile sayıldı (287); azalan proje yok. R14'te (2026-12-03) bütün çözüm adımın başında (978) ve sonunda (1047, hepsi geçti) çalıştırıldı, Identity `--list-tests` ile sayıldı (356). R15'te (2026-12-03) bütün çözüm adımın başında (1047) ve sonunda (1104, hepsi geçti) çalıştırıldı; değişen beş proje `--list-tests` ile sayıldı. R16'da (2026-12-03) bütün çözüm adımın başında (1104) ve sonunda (1126, hepsi geçti) çalıştırıldı; kod kapsamı R16'da yeniden ölçüldü. R17'de (2026-12-03) başta 1126, sonda 1129 (hepsi geçti); kod kapsamı yeniden ölçülmedi, aşağıdaki R16 değeri geçerli. R18'de (2026-12-03) başta 1129, sonda 1131 (hepsi geçti); Mezuniyet `--list-tests` ile sayıldı (55); kod kapsamı yeniden ölçülmedi. R19'da (2026-12-04) başta 1131, sonda 1169 (hepsi geçti); Identity `--list-tests` ile sayıldı (413); kod kapsamı yeniden ölçülmedi.

## Test sayıları

| Test projesi | Test | Kategori (test sınıfı: test sayısı) |
|---|---:|---|
| `tests/Selcuk.Identity.Tests` | 413 | BolumYonetimiTests (bölüm yönetimi: atanabilir roller, başkan kontrolü ve eski çerez, 15 dakikalık doğrulama, bölüm dışı ve kural ihlali retleri, yerel ve kurumsal atama, salt okunur roller, antiforgery, istek sınırı, denetim, migration): 36 · KurumsalKartTests (gösterim hesabının gerçek eşlemeyle rolleri ve kartları): 1 · KurumsalKimlikTests (sicil/ogrenci_no claim'leri, öğrenim durumu kuralı, ayar doğrulaması): 18 · KurumsalGirisTests (kurumsal hesapla giriş: kapalı mod, yerel hesaplar, profil ve roller, ret ve servis hataları, kilit, istek sınırı, 2FA, yerel şifre atanamaması, şifrenin sızmaması, token, ayar doğrulaması): 69 · KalanOtomasyonIstemcileriTests (Öğrenci Danışmanlık, İŞKUR, MÜDEK, Sınav Başarısı Analizi: kayıt, access_denied, token, kartlar ve simgeler): 30 · KurulVeProjeIstemcileriTests (Etik Kurul, Bölüm Kurul Karar, Lisans Projeleri: kayıt, access_denied, token, kartlar ve simgeler): 23 · OtomasyonIstemcileriTests (İntibak, Mezuniyet, ÇAP-Yandal: kayıt, izinsiz rollerin access_denied'ı, izinli rollerin token'ı, Uygulamalarım kartları, simge): 27 · StajOtomasyonuIstemciTests (kayıt, izinsiz rollerin access_denied'ı, izinli dört rolün token'ı, Uygulamalarım kartı): 9 · RolModeliTests (rol kataloğu doğrulayıcısı, seed, role dizisi, Hesabım rolleri, 2FA'nın hiçbir rolde zorunlu olmaması): 24 · KabaKuvvetTests (istek sınırı, kullanıcı adı tahmini, ölçüm gevşetmesi): 22 · IkiAdimTests (2FA): 17 · TokenYasamDongusuTests (token, refresh, iptal, mutlak sınır): 10 · IstemciErisimiTests (uygulama bazlı erişim, Tek Kapı): 10 · SifreSifirlamaTests: 9 · OidcAkisTests (protokol): 8 · DenetimKaydiTests: 8 · TekOturumTests (tek giriş/çıkış): 6 · GirisTests (giriş, kilit): 5 · GuvenilenProxyTests: 5 · IstemciMfaTests (istemci bazlı 2FA, önbellek): 5 · DiscoveryTests: 3 · SifreDegistirmeTests: 3 · ArayuzTests (tasarım sistemi: statik dosyalar ve CSP, etiketler, boş durum, HTML e-posta, kapı SVG'leri, D1 düzeltmeleri): 8 · TokenBudamaTests: 2 · PkceTests: 1 · RolTests (katalogdaki bütün roller): 1 · UygulamalarimGruplariTests (gruplar, sıra, boş grup yok, "Diğer", başlık erişilebilirliği, kayıt grupları): 5 · CsrfTests (POST işleyicisi listesi, antiforgery'siz 400 ve yan etkisizlik, protokol uçları): 17 · RolDegisikligiTests (rol eklenince/çıkarılınca oturum kapatma, Back-Channel Logout, denetim): 6 · YerlesimTests (gezinti yolu yalnızca Hesabım sayfalarında, üst çubuk ve Test rozeti kontrastı, başlık çizgisi, giriş sayfasında harici görsel/logo yok): 5 · StartPyTutarlilikTests (start.py'deki test kullanıcıları, kullanıcı-uygulama eşlemesi ve gösterim hesapları koddakiyle aynı; `TEST_KULLANICILARI.md` git dışı): 4 · TestSifresiEsitlemeTests (gösterim hesabında Development şifre eşitlemesi, oturum kapatma, şifresiz denetim; diğer ortam ve hesaplarda çalışmaması): 6 · UygulamalarimGorunumuTests (hesap düğmesinde görünen ad ve kullanıcı adına düşme, kart açıklamalarında "(temsili, örnek veri)" eki yok, bölüm otomasyonları notu yalnızca otomasyon kartı gören kullanıcıda ve bir kez, Demo OBİS "OB" ve Demo Yemekhane "YM" simgesi ve vurgusu, kontrast): 10 |
| `tests/Selcuk.Istemci.Ortak.Tests` | 31 | BackChannelLogoutTests: 8 · OturumGuvenligiTests (çerez süresi, iss, JWKS, dağıtık önbellek): 7 · TokenYenilemeTests: 4 · RolTests (çok rollü IsInRole, tam OIDC girişi): 2 · SunucuTarafliOturumSecenekTests (seçenek varsayılan kapalı/açık, Authority kökü): 10 |
| `tests/Selcuk.Demo.Obis.Tests` | 71 | TokenKurumsalClaimTests (sicil/ogrenci_no açıklaması): 2 · ObisFakulteTests (Melez anasayfa tablosu, kesinti, rozet): 6 · ObisEkranTests (yeni arayüz: sekmeler ve roller, claim'lerden Anasayfa, kişiye özel örnek veri, Demo ekran bandı / Test rozeti / resmî sistem değildir, dış kaynak yok, no-store ve güvenlik başlıkları, baş harfler, örnek veri tutarlılığı, Onay Takip): 19 · TemsiliIslemTests (antiforgery'siz 400, veri değişmez, dönüş adresi): 11 · ObisArayuzTests (mavi tonların AA kontrastı, ortak CSS'e dokunulmaması): 2 · GirisDonusHatasiTests: 8 · YetkilendirmeTests: 4 · NotlarimApiTests (API, toplam kredi ve ortalama): 4 · TokenIncelemeTests: 3 · ProfilimTests (gruplu roller): 2 · ArayuzTests (ortak düzen, `_content`): 2 · OnbellekTests: 1 · SunucuTarafliOturumTests (tek küçük çerez, token'sız çerez, Notlarım/Token İnceleme, çıkışta ve Back-Channel Logout'ta silme, Uygulamalarım bağlantısı): 5 · CsrfTests: 2 |
| `tests/Selcuk.Demo.Yemekhane.Tests` | 17 | YetkilendirmeTests: 4 · GirisDonusHatasiTests: 2 · ArayuzTests (ortak düzen, `_content`): 2 · OnbellekTests: 1 · SunucuTarafliOturumTests (aynı, Notlarım/Token İnceleme hariç): 4 · CsrfTests: 4 |
| `tests/Selcuk.Demo.Api.Tests` | 2 | NotlarApiTests: 2 |
| `tests/Selcuk.Otomasyon.Ortak.Tests` | 87 | FakulteYardimciTests (bölüm/fakülte öğrencileri): 4 · FakulteApiTests (fakülte istemcisi, Melez mod, kurumsal claim'ler): 18 · SablonTests (Uygulamalarım adresi türetme, menü, kapsam, veri kaynağı ayarları ve seçimi, şablon tanım hataları, oturum bileti deposu, Api istemcisi): 40 · AcilisVeParcaTests (açılış denetimi, oturum bileti süreleri ve silinmesi, ortak parçalar): 8 · YerlesimBilesenleriTests (menü simgesi kataloğu, `MenuOgesi.Simge`, gezinti yolu mantığı ve h1 altına ekleme): 17 |
| `tests/Selcuk.Otomasyon.Staj.Tests` | 46 | StajEkranTests (menü, yetki, kapsam, temsili işlem, düzen, güvenlik başlıkları, kontrast, Uygulamalarım bağlantısı): 21 · VeriKaynagiTests (Mock/Api seçimi, geçersiz ayar, Api modu ve hata sayfaları, Back-Channel Logout): 17 · StajYerlesimTests (gezinti yolu, menü simgeleri ve ana sayfa kısayol simgeleri, dar ekranda tek satırlık üst çubuk, üst çubuk kontrastı, başlık çizgisi; Staj'ın kendi fabrikasıyla): 8 |
| `tests/Selcuk.Otomasyon.Intibak.Tests` | 49 | IntibakTemelTestleri (ortak: menü, yetki, düzen, başlıklar, kontrast, temsili işlem, Mock/Api, Api hataları, Back-Channel Logout, çıkış, dar ekran üst çubuğu, kısayol simgeleri): 39 · IntibakEkranTests (kapsam, bölüm/fakülte süzmesi, ortak parçalar, şartlar, form): 10 |
| `tests/Selcuk.Otomasyon.Mezuniyet.Tests` | 55 | AdayTablosuTests (birleştirilmiş aday tablosunda alanlar, düğmeler, erişilebilir adlar ve data-* öznitelikleri, Melez/Mock): 2 · MezuniyetListeMelezTests: 4 · MezuniyetMelezTests (GNO ve uygunluk API'den, kesinti, yerel hesap): 4 · MezuniyetTemelTestleri: 39 · MezuniyetEkranTests (eksikler, şartlar, aşamalar, ilişik kesme, kapsam): 6 |
| `tests/Selcuk.Otomasyon.CapYandal.Tests` | 51 | CapYandalMelezTests: 5 · CapYandalTemelTestleri: 39 · CapYandalEkranTests (öğrenci, şart göstergesi, kontenjan, devam uyarısı, kapsam): 7 |
| `tests/Selcuk.Otomasyon.EtikKurul.Tests` | 47 | EtikKurulTemelTestleri: 39 · EtikKurulEkranTests (kendi başvuruları, atanan dosyalar, bölüm, şartlar, form, çok rol): 8 |
| `tests/Selcuk.Otomasyon.BolumKurul.Tests` | 52 | MelezAltBilgiTests (alt bilgi metni Melez/Mock): 2 · BolumKurulMelezTests (üyeler, yeter sayı, Melez bandı): 5 · BolumKurulTemelTestleri: 39 · BolumKurulEkranTests (bölüm ve fakülte süzmesi, oylama, şartlar): 6 |
| `tests/Selcuk.Otomasyon.LisansProjeleri.Tests` | 47 | LisansProjeleriMelezTests: 2 · LisansProjeleriTemelTestleri: 39 · LisansProjeleriEkranTests (kendi kaydı, kendi projeleri, eşleştirme, şartlar): 6 |
| `tests/Selcuk.Otomasyon.Danismanlik.Tests` | 55 | DanismanlikMelezTests (API'deki öğrenciler, danışman ve personel, kapsam, kesinti, yerel hesap): 11 · DanismanlikTemelTestleri: 39 · DanismanlikEkranTests (kendi öğrencileri ve notları, kendi kaydı ve talepleri, danışman atama ve kontenjan, şartlar): 5 |
| `tests/Selcuk.Otomasyon.Iskur.Tests` | 43 | IskurTemelTestleri: 39 · IskurEkranTests (kendi devam kayıtları, bölüm süzmesi, şartlar): 4 |
| `tests/Selcuk.Otomasyon.Mudek.Tests` | 43 | MudekTemelTestleri: 39 · MudekEkranTests (kendi ders çıktıları, program çıktısı gerçekleşmesi, eksikler, arşiv, şartlar): 4 |
| `tests/Selcuk.Otomasyon.SinavAnalizi.Tests` | 45 | SinavAnaliziTemelTestleri: 39 · SinavAnaliziEkranTests (kendi dersleri, bölüm geneli, çıktı bazlı analiz, öğrenci düzeyinde veri ve satır içi stil yok, şartlar): 6 |
| `tests/Selcuk.Olcum.Tests` | 15 | YerelAgTests (localhost dışı reddi, form ayrıştırma, istatistik): 14 · OlcumAkisTests (dört uygulamayla bellek içi uçtan uca tur): 1 |
| **.NET toplam** | **1169** | Adım 7 sonunda 137; Adım 8'de 36 yeni (Identity 21, Olcum 15); Tasarım D1'de 4 yeni (Identity); Tasarım D2'de 12 yeni (Identity 4, Demo OBİS 6, Demo Yemekhane 2); Rol modelinde 29 yeni (Identity 24, Istemci.Ortak 2, Demo OBİS 3); otomasyon şablonu ve Staj'da 74 yeni (Identity 9, Otomasyon.Ortak 28, Otomasyon.Staj 37); İntibak, Mezuniyet ve ÇAP-Yandal'da 133 yeni (Identity 27, Otomasyon.Ortak 8, İntibak 35, Mezuniyet 31, ÇAP-Yandal 32); Etik Kurul, Bölüm Kurul Karar ve Lisans Projeleri'nde 118 yeni (Identity 23, Etik Kurul 33, Bölüm Kurul 31, Lisans Projeleri 31); Öğrenci Danışmanlık, İŞKUR, MÜDEK ve Sınav Başarısı Analizi'nde 149 yeni (Identity 30, Danışmanlık 30, İŞKUR 29, MÜDEK 29, Sınav Analizi 31), hiçbiri silinmedi; Uygulamalarım bağlantısında 43 yeni (Otomasyon.Ortak 12, Staj 1, ortak TemelTestleri 3 × 10 otomasyon), hiçbiri silinmedi; Uygulamalarım grupları, demolarda dönüş bağlantısı ve sunucu tarafı oturumda 24 yeni (Identity 5, Istemci.Ortak 10, Demo OBİS 5, Demo Yemekhane 4), hiçbiri silinmedi; kararsız test düzeltmesi, CSRF testleri ve rol değişikliğinde 27 yeni (Identity 21, Demo OBİS 2, Demo Yemekhane 4), hiçbiri silinmedi; Demo OBİS yeni arayüzünde 32 yeni (Demo OBİS), hiçbiri silinmedi; fakülte sitesinden esinlenen yerleşimde ve start.py tutarlılığında 110 yeni (Identity 7, Otomasyon.Ortak 17, Staj 6, ortak TemelTestleri 8 × 10 otomasyon), hiçbiri silinmedi; R12 arayüz düzeltmelerinde 42 yeni (Identity 10, Staj 2, ortak TemelTestleri 3 × 10 otomasyon), hiçbiri silinmedi; `OtomasyonIstemcileriTests.Simge_kayittan_geliyor_…` testinde yalnızca "simgesiz kayıt" kurulumu değişti (Demo OBİS artık kendi simgesini taşıdığı için simge ve vurgu özelliği silinmiş kopyası kaydedilir; assert'ler aynı); R13 test hesaplarında 8 yeni (Identity), hiçbiri silinmedi ve değiştirilmedi; R14 kurumsal hesapla girişte 69 yeni (Identity), hiçbiri silinmedi ve değiştirilmedi; R15 fakülte verisinde 57 yeni (Identity 18, Otomasyon.Ortak 18, Danışmanlık 11, Demo OBİS 6, Mezuniyet 4), hiçbiri silinmedi ve değiştirilmedi (test yardımcılarına yalnızca isteğe bağlı başlık/parametre eklendi); R16 kalan Melez ekranlarda 22 yeni (Otomasyon.Ortak 4, Mezuniyet 4, ÇAP-Yandal 5, Lisans Projeleri 2, Bölüm Kurul 5, Demo OBİS 2), hiçbiri silinmedi ve değiştirilmedi (sahte API'ye varsayılan kapalı ek veri eklendi); R17 kapanışta 3 yeni (Identity 1, Bölüm Kurul 2); `KurumsalGirisTests`'te gösterim eşlemesinin tam rol listesi beklentisine `mezuniyet_komisyonu` eklendi (eşleme verisi değişti; kontrol yine tam eşleşme); R18'de 2 yeni (Mezuniyet), hiçbiri silinmedi veya değiştirilmedi; R19 bölüm yönetiminde 38 yeni (Identity: BolumYonetimiTests 36, CsrfTests'te iki yeni POST işleyicisi senaryosu), hiçbiri silinmedi veya zayıflatılmadı |
| `araclar/tek-kapi` `test/e2e.js` (bağımsız mod) | 35 kontrol | Kasa, otomatik/yarı otomatik girişler (sahte siteler 5600-5606), ölçüm kaydı, hesap kilitletmeme, "Hepsinden çık", CSV, Host/CSRF korumaları, CSP'de Google Fonts olmaması, `public/arayuz/` kopyalarının kaynakla aynı olması (SHA-256), günlüklerde kimlik bilgisi olmaması |
| `araclar/tek-kapi` `test/sso.js` (SSO modu) | 14 kontrol | Sahte OIDC sağlayıcıyla (5190) giriş, state/PKCE, id_token doğrulama, izinli kullanıcılar, `iss`, Back-Channel Logout doğrulama ve kilitleme, çıkış |
| **Tek Kapı toplam** | **49 kontrol** | Tasarım D2'de 2 yeni (e2e), hiçbiri silinmedi |

Her testin ne doğruladığı README > Testler tablosunda.

## Kod kapsamı

Ölçüm tarihi: 2026-12-03 (R16). Satır ve dal kapsamı kaynak projeye göre; 18 test projesinin raporları birleştirildi (bir
satır herhangi bir test projesinde çalıştıysa kapsanmış sayılır; dallarda aynı satır için raporlar arasındaki en
yüksek kapsanan dal sayısı alındı, bu yüzden dal oranı bir alt sınırdır). Tabloda Demo OBİS dahil 20 kaynak projenin hepsi
var; `Selcuk.Olcum.Tests`'in uçtan uca testi dört web uygulamasını da çalıştırdığı için onların kapsamına da katkı verir. EF
Core'un ürettiği `Data/Migrations` kodu (kimlik sunucusunda 2 583 satır) hariç tutuldu; Razor sayfalarının derlenmiş kodu
dahildir. Demo OBİS'in bağlantıyla derlediği `FakulteApi.cs` `Selcuk.Otomasyon.Ortak` yolunda sayılır. "Yalnızca kendi test
projesi" sütunu hesaplanmadı.

| Kaynak proje | Satır | Satır % | Dal | Dal % |
|---|---:|---:|---:|---:|
| `Selcuk.Arayuz` | 163 / 168 | 97,0 % | 108 / 118 | 91,5 % |
| `Selcuk.Demo.Api` | 69 / 72 | 95,8 % | 5 / 8 | 62,5 % |
| `Selcuk.Demo.Obis` | 796 / 819 | 97,2 % | 277 / 328 | 84,5 % |
| `Selcuk.Demo.Yemekhane` | 189 / 200 | 94,5 % | 85 / 100 | 85,0 % |
| `Selcuk.Identity` | 3269 / 3578 | 91,4 % | 1278 / 1581 | 80,8 % |
| `Selcuk.Istemci.Ortak` | 518 / 569 | 91,0 % | 203 / 254 | 79,9 % |
| `Selcuk.Olcum` | 805 / 1047 | 76,9 % | 226 / 392 | 57,7 % |
| `Selcuk.Otomasyon.BolumKurul` | 401 / 419 | 95,7 % | 104 / 128 | 81,2 % |
| `Selcuk.Otomasyon.CapYandal` | 590 / 609 | 96,9 % | 169 / 220 | 76,8 % |
| `Selcuk.Otomasyon.Danismanlik` | 585 / 606 | 96,5 % | 142 / 174 | 81,6 % |
| `Selcuk.Otomasyon.EtikKurul` | 349 / 357 | 97,8 % | 77 / 97 | 79,4 % |
| `Selcuk.Otomasyon.Intibak` | 655 / 673 | 97,3 % | 137 / 163 | 84,0 % |
| `Selcuk.Otomasyon.Iskur` | 223 / 226 | 98,7 % | 28 / 38 | 73,7 % |
| `Selcuk.Otomasyon.LisansProjeleri` | 619 / 639 | 96,9 % | 109 / 136 | 80,1 % |
| `Selcuk.Otomasyon.Mezuniyet` | 650 / 677 | 96,0 % | 168 / 223 | 75,3 % |
| `Selcuk.Otomasyon.Mudek` | 325 / 334 | 97,3 % | 55 / 69 | 79,7 % |
| `Selcuk.Otomasyon.Ortak` | 915 / 944 | 96,9 % | 427 / 494 | 86,4 % |
| `Selcuk.Otomasyon.SinavAnalizi` | 305 / 306 | 99,7 % | 20 / 32 | 62,5 % |
| `Selcuk.Otomasyon.Staj` | 344 / 356 | 96,6 % | 95 / 111 | 85,6 % |
| `Selcuk.Roller` | 118 / 123 | 95,9 % | 50 / 56 | 89,3 % |
| **Toplam (Migrations hariç)** | 11888 / 12722 | **93,4 %** | 3763 / 4722 | **79,7 %** |

Önceki ölçüm (2026-11-25, R12): 10301 / 11180 satır (%92,1), 2962 / 3797 dal (%78,0); aradaki fark kurumsal giriş ve
"Melez" mod koduyla testleridir (R14-R16). %60'ın altında kalan tek değer `Selcuk.Olcum` dal kapsamıdır (%57,7).

Tek Kapı (Node.js) için kod kapsamı ölçülmedi: depoda bir kapsam aracı yok ve yeni araç kurulmadı.

## Nasıl yeniden üretilir

```powershell
dotnet build SelcukSSO.sln
foreach ($p in Get-ChildItem tests -Directory | Where-Object { Test-Path (Join-Path $_.FullName "*.csproj") }) { dotnet test $p.FullName --no-build --list-tests }
dotnet test SelcukSSO.sln --no-build --collect:"XPlat Code Coverage" --results-directory TestResults\kapsam
python scripts\kapsam_birlestir.py TestResults\kapsam
cd araclar\tek-kapi; npm test
```

`TestResults/` ve `coverage*.xml` `.gitignore`'dadır. Cobertura raporlarını birleştirmek için ReportGenerator gibi bir
araç kullanılmadı; yukarıdaki tablo raporların `<line>` öğeleri `scripts/kapsam_birlestir.py` ile (Python, standart
kütüphane) birleştirilerek hesaplandı: dosya yolları raporun `<source>` köküyle mutlak yola çevrildi, satırlar dosya +
satır numarasına göre birleştirildi, Migrations hariç tutuldu.
