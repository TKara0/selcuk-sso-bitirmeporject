# KNOWN_ISSUES

Kaynak: [tehdit-modeli.md](tehdit-modeli.md) "Açık kalan riskler" (R1-R14; burada özet, ayrıntı orada); R15-R20 bu
belgede eklendi. Hepsi
bilinçli, belgelenmiş sınırlamalardır; hiçbirinin "denenmiş ve başarısız çözümü" depoda kayıtlı değil
(BİLİNMİYOR / DOĞRULANMALI). "Çözüm durumu": kapananlar üstü çizili; kalanlar kabul edilmiş tasarım dengesi.

| # | Problem | Modül | Belirti / etki | Workaround | Olası çözüm |
|---|---|---|---|---|---|
| R1 | Durumsuz JWT access token | Demo API, token | İptal sonrası ≤15 dk geçerli | Kısa ömür | Introspection (RFC 7662; bilinçli yapılmadı) |
| R2 | Denetim (10 000) ve e-posta (1 000) kuyrukları bellek içi | `Denetim/`, `Eposta/` | Çökmede kayıt/e-posta kaybı | – | DB outbox |
| R3 | `OturumIptalDeposu` ve jti kaydı bellek içi | `Istemci.Ortak` | Yeniden başlayınca iptal edilmiş çerez geçerli olabilir | Çerez süresi | Redis/SQL dağıtık önbellek |
| R4 | Hız sınırı ve tek uçuş yenileme örnek başına | `HizSiniri` | Çok örnekte gevşer | – | Ağ geçidi sınırı |
| R5 | Yönetim paneli yok | Identity | Hesap kapatma/kayıt inceleme elle | DB/yapılandırma | Panel ([NEXT_TASKS](NEXT_TASKS.md)) |
| R6 | Back-Channel Logout tekrar denenmez | `BackChannelLogoutGonderici` | Ulaşılamayan istemcide oturum çerez süresine kadar açık | Denetim kaydı | Kalıcı yeniden deneme |
| R7 | Denetim kaydı imzasız/zincirsiz | `DenetimKayitlari` | Tek başına güçlü kanıt değil | – | Eklenebilir depo/özet zinciri |
| R8 | Production anahtar yönetimi yok | `Program.cs` | Development/Testing dışında açılmaz | – | X.509, rotasyon |
| R9 | 2FA isteğe bağlı, TOTP kimlik avına açık | 2FA | Çoğu kullanıcı yalnız şifreli | `mfaZorunlu` (yalnız tek-kapi) | Rol zorunluluğu, WebAuthn |
| R10 | Kimlik sunucusu tek nokta | Identity | Yeni giriş/yenileme yapılamaz | Açık oturumlar çerezle sürer | Çok örnek + paylaşılan anahtar/önbellek |
| R11 | Tek Kapı yerel kasası | `araclar/tek-kapi` | Kasa açıkken yerel zararlı yazılım erişebilir | 15 dk kilit | Gerçek sistemlerin OIDC'ye geçmesi |
| R12 | Authorize/token/userinfo'da hız sınırı yok | Identity | Dağıtık denemede yalnız hesap kilidi | – | WAF/ağ geçidi |
| R13 | ~~CSRF için doğrudan test yok~~ **Kapandı (2026-11-24):** her Razor POST işleyicisi için antiforgery'siz 400 + yan etkisizlik testi; işleyici listesi koddan toplanır, yeni/unutulan işleyici testi düşürür (`docs/tehdit-modeli.md` T2) | Identity, Demo OBİS, Demo Yemekhane testleri | – | – | – |
| R14 | Yanıt süresi eşitliği testle doğrulanmadı | `SahteSifreDogrulayici` | Zamanlama farkı hesap varlığını sızdırabilir | Kod incelemesi | İstatistiksel ölçüm |
| R15 | ~~Demo OBİS ve Demo Yemekhane büyük token çerezi kullanıyor~~ **Kapandı:** iki demo da sunucu tarafı oturum bileti kullanıyor (`SunucuTarafliOturum`); demo başına 4 parçalı ≈12,4 KB çerez yerine tek 304 karakterlik çerez | `Selcuk.Demo.Obis`, `.Yemekhane` | – | Uçtan uca ölçüldü (2026-11-24, baskan.test, 11 uygulama): localhost Cookie başlığı 31.022 bayt → 6.740 bayt, 431 yok (`docs/CURRENT_STATE.md`) | – |
| R16 | `OturumBiletDeposu` varsayılan olarak bellek içi (otomasyonlar ve iki demo) | `Selcuk.Istemci.Ortak` | Uygulama yeniden başlayınca kullanıcı sessizce yeniden giriş yapar; çok örnekte biletler paylaşılmaz | Tek girişle sessiz yeniden giriş | Paylaşımlı `IDistributedCache` (Redis/SQL) |
| R17 | `RolDogrulayici` yalnızca seed verisinde çalışır | `Selcuk.Roller`, `BaslangicVerisi` | Elle/DB ile atanan rol kurallara uymayabilir | Roller yalnızca seed ile atanıyor | Rol atama yoluna (gelecekteki panel) doğrulayıcı |
| R18 | Rol başına kapsam yok | `KullaniciKapsami` | Bütün bölüm rolleri kullanıcının tek `bolum`/`fakulte` alanına bağlı; iki birimde görevli kişi modellenemez | – | Rol atamasına birim alanı ([DECISIONS](DECISIONS.md)) |
| R19 | ~~Rol değişince Back-Channel Logout gönderilmiyor ve denetim kaydı yazılmıyor~~ **Kapandı (2026-11-24):** `RolDegisikligiIslemi` rol kümesi değişince oturumları kapatır, Back-Channel Logout gönderir, token'ları iptal eder ve `RolDegisti` denetim kaydı yazar (başlangıç verisi çağırır; arayüz/uç nokta yok). Kalan sınır: verilmiş access token'ın rol claim'i en çok 15 dk eski kalır | Identity | – | – | – |
| R20 | ~~Güvenlik geçmişinde IP adresi (`::1`) Mono yazı tipinde aralıklı görünüyor~~ **Kapandı:** IP hücresi gövde yazı tipi ve `tabular-nums` ile gösteriliyor (kimlik sunucusunun `site.css`'i, `.gecmis td.mono`); D2 ekran görüntüleri 2026-11-24'te yenilendi ve düzeltme görüntüde doğrulandı | Identity (Güvenlik geçmişi) | – | – | – |
| R21 | ~~Otomasyon test projelerindeki `Gecersiz_veri_kaynagi_ayari_acilista_duruyor` testi paralel koşuda rastgele düşüyor~~ **Kapandı (2026-11-24):** kök neden `WebApplicationFactory`'nin `DeferredHost.StartAsync`'inin, giriş noktasında `app.Run()` başlarken `ValidateOnStart` hatası yüzünden hemen dispose edilen host'un servislerine erişmesiydi (yük altında `OptionsValidationException` yerine `ObjectDisposedException`). Otomasyon ayar doğrulaması (`VeriKaynagi` ve `Ayarlar<T>`) artık `UseSelcukOtomasyon` içinde, host başlamadan fırlar; üretimde de açılış aynı Türkçe iletiyle durur | `Selcuk.Otomasyon.Ortak` | – | – | – |
| R22 | Kurumsal giriş tek bir dış servise bağlı | `Kurumsal/` | Fakülte test API'si kapalı veya yavaşsa kurumsal hesapla giriş (ve kurumsal hesapta 2FA kapatma/kod yenileme) yapılamaz; servisin "doğru" dediği herkes kabul edilir | Yerel hesaplar; açık oturumlar sürer | Yedekli/kurumsal OIDC sağlayıcısı |
| R23 | Personel e-posta kuralı tahmindir; çakışan adres reddedilir | `KurumsalKurallar` | API e-posta–sicil eşlemesi vermiyor. 2026-12-03 verisinde 50 personelde tek çakışma: `oaksoy` hem Ömer Aksoy hem Onur Aksoy üretiyor; bu adresle giriş **reddedilir** (`neden=kisi-belirsiz`), ikisi de kurumsal hesapla giremez. Kurala uymayan gerçek adresler "kişi bulunamadı" olur | Yerel hesap | API'nin e-posta alanı vermesi |
| R24 | Öğrenci e-posta biçimi doğrulanamadı | `KurumsalGiris` | `<ogrenci_no>@ogr.selcuk.edu.tr` kabulü; öğrenci test şifresi bilinmediği için gerçek API ile öğrenci girişi denenmedi (yalnızca sahte API testi) | – | Öğrenci test hesabı bilgisi |
| R25 | API'deki kişiler için otomasyon örnek verisi yok | Otomasyonlar, Demo OBİS, Demo API | Kurumsal kullanıcının ekranları "Kayıt yok" gösterebilir | Yerel gösterim hesapları | Veri kaynaklarını API'ye bağlamak ([NEXT_TASKS](NEXT_TASKS.md)) |
| R26 | Kurumsal girişte ek sınırlamalar | `KurumsalGiris` | Kilitli hesapta API'ye sorulmadığı için yanıt süresi (ve servis kesintisinde mesaj) farklıdır; öğrencinin `ogrenim_durumu` denetlenmez (hesabın aktifliğine API karar verir); hesap e-postayla eşlenir, API aynı e-postayı başka kişiye verirse aynı yerel kayıt güncellenir | – | Öğrenim durumu kuralı; sicil/numarayla eşleme (şema gerekir) |
| R27 | Fakülte API'sinde AKTS ve ders ayrıntısı yok | Mezuniyet durumum, Danışmanlık | Kurumsal öğrencide AKTS ve zorunlu dersler "Kayıt yok."; GNO şartı/eksik listesi yalnızca örnek kaydı olanda hesaplanır; Danışmanlık'ta AKTS sütunu gösterilmez | – | API'nin bu alanları vermesi veya öğrenci işleri API'si |
| R28 | Öğrenci ekranları gerçek API ile uçtan uca denenmedi | Danışmanım, Mezuniyet durumum, OBİS anasayfa | Öğrenci e-posta biçimi doğrulanamadı ve öğrenci test şifresi yok (R24); yalnızca sahte API testleri | – | Öğrenci test hesabı |
| R29 | Melez ekranlarda sınırlamalar | Danışmanlık, `FakulteApiIstemcisi` | Danışmanı olmayan öğrenci API'de listelenemez ("Kayıt yok."); veri 5 dk bellekte eski kalabilir; Danışman atama bölümdeki her akademisyen için bir istek atar; "Temsili ekran" bandı API verisinde de görünür | – | Birim bazlı öğrenci ucu |
| R30 | Öğrenim durumu yalnızca girişte kontrol ediliyor | Identity | Sonradan "Pasif" olan öğrencinin açık oturumu en fazla oturum süresi kadar (kimlik sunucusu ve uygulama çerezi 8 saat, kayan; refresh zinciri en çok 12 saat) sürer | – | Gerçek kurulumda periyodik durum kontrolü veya kurumdan bildirim (olay/webhook) ile oturum kapatma |
| R31 | Melez listeler danışmanlık verisine dayanır | `FakulteApiIstemcisi` yardımcıları | Danışmanı olmayan öğrenci Mezuniyet ve Lisans listelerinde görünmez; fakülte listesi ilk açılışta fakültedeki her akademisyen için bir istek atar | 5 dk önbellek | Bölüm/fakülte bazlı öğrenci ucu |
| R32 | ÇAP-Yandal GNO'su gerçek API ile görülemiyor | ÇAP-Yandal | Örnek başvuruların numaraları (`ORN-…`) API'de bulunmaz; ekran "örnek veri" gösterir (Mezuniyet adayları R17'de gösterim hesabıyla gerçek API'de görüntülendi) | Sahte API testleri | API'deki numaralarla örnek başvuru |
| R33 | ~~Mezuniyet "Mezuniyet adayları" tablosu karta sığmıyor~~ **Kapandı (2026-12-03):** sütunlar birleştirildi (Melez: "AKTS, GNO ve uygunluk"; Mock: "AKTS ve GNO"), öğrenci adı ve numarası iki satır, düğmeler yan yana ("Onayla", "Eksik"; erişilebilir ad "Eksik bildir: …"), boşluklar yalnızca `.aday-tablosu` için daraltıldı. 1280 ve 1440 px'te yatay kaydırma yok; dar ekranda kaydırma sürüyor | Mezuniyet | – | Tarayıcıda ölçüldü ve tez görseli 18 ve 48'de görüldü | – |

Ek notlar:
- Kilit yalnızca yeni girişleri engeller (kilitli hesapta önceden açık oturum token almaya devam eder); DoS'a karşı
  bilinçli denge ([DECISIONS.md](DECISIONS.md)).
- Tek Kapı: toplantı kararıyla yeni işlere dahil edilmez ve sonra iptal edilecek ([DECISIONS](DECISIONS.md)); iptal
  tarihi belirlenmedi. O zamana kadar R11 geçerli.
- Test kapsamı 2026-12-03'te (R16) 18 test projesiyle yeniden ölçüldü: satır %93,4, dal %79,7 (`docs/test-kapsami.md`); "yalnızca kendi test projesi" sütunu hesaplanmadı. `Selcuk.Olcum` dal kapsamı %57,7 (tek %60 altı değer).
- Performans ölçümünde tek kullanıcılı süreler ölçüm anındaki ortama duyarlı: 26 Ekim'deki ilk giriş p50 123 ms, aynı kod bugün aynı makinede 207 ms verdi; Release ile Debug arasında fark yok (`docs/olcumler/derleme-karsilastirmasi-2026-11-24.md`). Nedeni ölçülmedi; tezde aynı gün alınmış ölçümler karşılaştırılmalı.
