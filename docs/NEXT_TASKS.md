# NEXT_TASKS

Kaynak: README > Yapılacaklar, tehdit modeli, mimari.md. Öncelikler koddan/belgelerden **önerilmiştir**;
İŞ ÖNCELİĞİ DOĞRULANMALI (tez teslim tarihi ve danışman beklentisi bilinmiyor).

| Görev | Öncelik (öneri) | Durum | Bağımlılık | Risk |
|---|---|---|---|---|
| **Teslimden sonra kalan işler (R27):** (1) tez metni ve görsellerin yerleştirilmesi; (2) elle ölçümler ve SUS anketi (aşağıdaki satır); (3) gerçek bir öğrenci test hesabıyla `KurumsalHesap:OgrenciNoKurali=EpostaYerelKismi` kuralının doğrulanması (KNOWN_ISSUES R24) | P0 | Bekliyor | Danışman, katılımcılar, fakülteden öğrenci test hesabı | Kural doğrulanmadan öğrenci kurumsal girişi açılmamalı |
| Elle giriş ölçümleri (`manuel-giris-protokolu.md`), Tek Kapı ölçüm kayıtları ve SUS anketi — **kullanıcı yapacak** (şablonlar hazır; henüz ölçülmedi) | P0 (tez için) | Bekliyor | Gerçek katılımcı/gerçek sistem erişimi | Ölçülmemiş sayı yazılmaz |
| Otomasyon API'si örneği (en az bir otomasyon için kaynak sunucusu; `VeriKaynagi:Mod=Api`) | P2 (isteğe bağlı) | Planlı | `api-sozlesmeleri/`, `<ad>.oku/.yaz` kapsamları | Gerçek veri/KVKK |
| Tek Kapı'nın kaldırılması | Karar verildi ([DECISIONS](DECISIONS.md)): yeni işlere dahil edilmez, sonra iptal edilecek | **Kullanıcı kararı bekliyor** (tarih belirlenmedi) | Toplantı kararı | Kaldırılana kadar mevcut testleri (npm test 35 + 14) geçmeli |
| Production hazırlığı (sertifika/anahtar yönetimi, gerçek `OpenIddict:Issuer`, dağıtık önbellek) | Öneri; mevcut kapsam dışı | Planlı | X.509 deposu/Key Vault; Redis/SQL | R3, R4, R8, R10; şu an Dev dışı açılmaz |
| Test kapsamını yeniden ölç | P1 | Tamamlandı (2026-12-12, R27: satır %93,3, dal %80,7; `test-kapsami.md`) | – | – |
| Performans ölçümü Release derlemesiyle | P1 | Tamamlandı (2026-11-24; `olcumler/derleme-karsilastirmasi-2026-11-24.md`) | – | Tek kullanıcılı süreler ortama duyarlı (KNOWN_ISSUES) |
| Ekran görüntülerini ve tez görsellerini yenile | P1 | Tamamlandı (2026-11-25, R12; 96 ekran, 276 d2 PNG, tez 01-44) | `scripts/ekran-goruntuleri.mjs` | – |
| `dotnet build`/`test`/`npm test` güncel yeşil durumunu doğrula | P1 | Yapıldı (R19: 1169 test, 35 + 14) | – | Her adımda tekrarlanır |
| Fakülte test API'sine kalan ekranları (diğer otomasyonlar, OBİS sekmeleri, Demo API) bağlama | P2 (öneri) | R15-R16'da beş otomasyon ve OBİS anasayfa bağlandı; kalanı planlı | Kurumsal giriş (R14); `VeriKaynagi:Mod=Api` sözleşmeleri | R25: kurumsal kullanıcıda ekranlar boş |
| Öğrenci kurumsal girişini açma (e-posta → öğrenci numarası kuralı belgelenince `KurumsalHesap:OgrenciGirisi=true`) ve gerçek API'de doğrulama; engelli öğrenim durumlarını OBS değerlerine güncelleme | P2 | Bekliyor (R26: kural belgede yok, `TEST_VERILERI.md` yok; giriş kapalı. R27: kural `KurumsalHesap:OgrenciNoKurali=EpostaYerelKismi` olarak kodlandı, varsayılan `Yok`; gerçek öğrenci test hesabıyla doğrulanmadı) | `TEST_VERILERI.md` veya API belgesinde kural (hocadan) | KNOWN_ISSUES R24, R43 |
| R19: Bölüm yönetimi, görev ve komisyon atama | P1 | Tamamlandı (2026-12-04; `/Yonetim/Bolum`) | `roller.md` | R34-R36 |
| R20: bölüm başkanının kendi bölümü için otomasyon şart değerlerini yönetmesi | P1 | Tamamlandı (2026-12-06; `/Yonetim/Bolum/Sartlar`) | `DECISIONS.md`, tehdit modeli E11-E12 | R37 (önbellek süresi kadar gecikme: varsayılan 5 dk, Development'ta 15 sn; R20b ile Mock modunda da okunur) |
| R21: TekSifre uyum modu (kit istemcileri yalnızca Authority değiştirerek bağlanır) | P1 | Tamamlandı (2026-12-07; `docs/teksifre-uyumu.md`; kit aracı 9/9) | `docs/DECISIONS.md` | R38, R39 |
| R24: TekSifre yerine geçme (kit istemcileri hiçbir ayarı değiştirmeden; `http://localhost:5000`, devralma, rol atamaları) | P1 | Tamamlandı (2026-12-11; `docs/teksifre-uyumu.md`; .NET ve Node örnekleri 9/9) | `docs/DECISIONS.md` fark tablosu | R38, R39 |
| R25: uyum modunda bizim özelliklerimiz (Uygulamalarım, şart okuma), TekSifre demo parola eşitlemesi, NU190x paket yamaları, Python'suz StartPy atlaması | P1 | Tamamlandı (2026-12-11; R39'un iki sınırı kapandı; derleme 0 uyarı) | `docs/DECISIONS.md` (R25) | R39 |
| R26: fakülte test API 2.1.0 uyumu (yeni uçlar, e-postayla personel kimliği, `/ayarlar`'dan başkanlık, hata ayrımı, görev atamalarının e-postaya taşınması) | P1 | Tamamlandı (2026-12-11; `api-sozlesmeleri/fakulte-test-api.md`, migration `BolumGorevAtamaEpostasi`) | `DECISIONS.md`, tehdit modeli D6, E16 | KNOWN_ISSUES R42-R46 |
| R22: bölüm başkanının uygulama erişimini yönetmesi (kendi bölümü; "Uygulama erişimi" sekmesi) | P1 | Tamamlandı (2026-12-07; `/Yonetim/Bolum/Erisim`, tablo `BolumErisimKisitlari`) | `docs/DECISIONS.md`, `roller.md`, tehdit modeli E14-E15 | R40 |
| Genel yönetim paneli (kullanıcı, istemci, denetim görüntüleme) | P2 | Planlı | Rol modeli (`Selcuk.Roller`) hazır | R5; kapsam büyük |
| Otomasyon API'leri (11 otomasyonun hepsi: Staj, İntibak, Etik Kurul, Mezuniyet, Bölüm Kurul Karar, Öğrenci Danışmanlık, İŞKUR, MÜDEK, Lisans Projeleri, Sınav Başarısı Analizi, ÇAP-Yandal) | P2 | Planlı | `api-sozlesmeleri/`, `<ad>.oku/.yaz` kapsamları | Gerçek veri/KVKK |
| Planlı otomasyonlar: Öğrenci Danışmanlık 5306, İŞKUR 5307, MÜDEK 5308, Sınav Başarısı Analizi 5310 | P2 | Tamamlandı (temsili ekran, Mock veri; 11 otomasyonun hepsi hazır) | `otomasyon-sablonu.md` kontrol listesi | – |
| Kalıcı denetim/e-posta kuyruğu (outbox), back-channel yeniden deneme | P2 | Açık (R2, R6) | DB şeması | Migration |
| CSRF testi (tokensiz POST=400) | P2 | Tamamlandı (R13 kapandı; `CsrfTests`) | `docs/tehdit-modeli.md` T2 | – |
| Rol değişince oturum kapatma + denetim | P2 | Tamamlandı (KNOWN_ISSUES R19 kapandı; `RolDegisikligiIslemi`; bölüm yönetimi bu servisi çağırır) | `docs/tehdit-modeli.md` E7 | Yeni rol atama yolları da bu servisi çağırmalı |
| WebAuthn/passkey, rol bazlı 2FA zorunluluğu | P2 | Açık (R9) | Ürün kararı | Kullanılabilirlik |
| Introspection (RFC 7662) | P2 | Bilinçli ertelendi (R1) | – | Karmaşıklık |
