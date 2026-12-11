# Rol modeli

Kimlik sunucusunun rolleri tek bir katalogda tanımlıdır: `src/Selcuk.Roller/Roller.cs` (`Roller.Katalog`). Kimlik
sunucusu açılışta katalogdaki bütün rolleri oluşturur; kullanıcının bütün rolleri `roles` kapsamıyla id_token'a ve
access token'a `role` claim'i olarak yazılır (tek rolde metin, birden çok rolde JSON dizisi). Alt uygulamalar
`Selcuk.Istemci.Ortak` ile bağlanır ve `User.IsInRole(Roller.…)` ile ekranlarını gösterir; görünen adlar da
katalogdan gelir. Kapsamlı rollerin birimi id_token'daki `bolum` ve `fakulte` claim'leridir (yeni claim yok).

Roller başlangıç verisiyle, kurumsal hesaplarda fakülte test API'sinden (unvandan kullanıcı türü, danışmanlık,
`/ayarlar`'daki bölüm başkanı e-postası), yapılandırmayla (`KurumsalHesap:EkRoller`, anahtar personel e-postası) ve bölüm başkanının
[Bölüm yönetimi](#bölüm-yönetimi-başkanın-görev-ataması) ekranıyla atanır; genel bir yönetim paneli yoktur. İki aşamalı
doğrulama hiçbir rol için zorunlu değildir (`IkiAdimZorunluRoller` boş).

## Katmanlar

| Katman | Kullanıcı başına | Açıklama |
|---|---|---|
| Kullanıcı türü | Tam olarak bir | Kişinin kurumdaki temel konumu |
| İdari görev | Sıfır veya daha fazla | Bölüm veya fakültedeki görev |
| Komisyon ve kurul | Sıfır veya daha fazla | Komisyon ve kurul üyelikleri |

## Rol kataloğu

| Kimlik | Türkçe ad | Katman | Kural (verilebileceği tür) | Kapsam |
|---|---|---|---|---|
| `ogrenci` | Öğrenci | Kullanıcı türü | Görev ve komisyon rolü alamaz | — |
| `akademisyen` | Akademisyen | Kullanıcı türü | — | — |
| `personel` | İdari personel | Kullanıcı türü | — | — |
| `bolum_baskani` | Bölüm başkanı | İdari görev | Yalnızca akademisyen | Bölüm (`Bolum` dolu olmalı) |
| `bolum_sekreteri` | Bölüm sekreteri | İdari görev | Yalnızca personel | Bölüm (`Bolum` dolu olmalı) |
| `fakulte_sekreteri` | Fakülte sekreteri | İdari görev | Yalnızca personel | Fakülte (`Fakulte` dolu olmalı) |
| `danisman` | Danışman | İdari görev | Yalnızca akademisyen | — |
| `cap_yandal_koordinatoru` | ÇAP-Yandal koordinatörü | İdari görev | Yalnızca akademisyen | — |
| `iskur_sorumlusu` | İŞKUR sorumlusu | İdari görev | Yalnızca personel | — |
| `intibak_komisyonu` | İntibak komisyonu üyesi | Komisyon ve kurul | Yalnızca akademisyen | — |
| `staj_komisyonu` | Staj komisyonu üyesi | Komisyon ve kurul | Yalnızca akademisyen | — |
| `etik_kurul_uyesi` | Etik kurul üyesi | Komisyon ve kurul | Yalnızca akademisyen | — |
| `mezuniyet_komisyonu` | Mezuniyet komisyonu üyesi | Komisyon ve kurul | Yalnızca akademisyen | — |
| `bolum_kurulu_uyesi` | Bölüm kurulu üyesi | Komisyon ve kurul | Yalnızca akademisyen | — |
| `mudek_komisyonu` | MÜDEK komisyonu üyesi | Komisyon ve kurul | Yalnızca akademisyen | — |

Kapsamlı rol, kullanıcının kendi `Bolum` veya `Fakulte` alanı için geçerlidir ve öyle gösterilir: "Bölüm başkanı
(Bilgisayar Mühendisliği)". Bölümü veya fakültesi boş kullanıcıya verilemez.

## Tutarlılık kuralları (`RolDogrulayici`)

1. Her kullanıcının tam olarak bir kullanıcı türü vardır (hiç yoksa veya iki tane varsa reddedilir).
2. Görev ve komisyon rolleri yalnızca katalogda belirtilen kullanıcı türüne verilir (tablodaki "Kural" sütunu).
3. Öğrenciye idari görev veya komisyon rolü verilmez.
4. `bolum_baskani` ve `bolum_sekreteri` için `Bolum`, `fakulte_sekreteri` için `Fakulte` dolu olmalıdır.
5. Katalogda olmayan rol reddedilir.

Development başlangıç verisi (`BaslangicVerisi.TestKullanicilari`) açılışta bu kurallardan geçer; kurala uymayan bir
tanım açılışı açık bir hatayla durdurur. Test kullanıcıları ve rolleri README'de (Roller ve test kullanıcıları).
Var olan kullanıcıya eksik rol eklenirse (ve ileride rol çıkarılırsa) değişiklik `RolDegisikligiIslemi` üzerinden yapılır:
rol kümesi değişince kullanıcının oturumları kapanır, Back-Channel Logout gider, token'ları iptal edilir ve `RolDegisti`
denetim kaydı yazılır; küme değişmiyorsa hiçbir şey yapılmaz (bkz. tehdit-modeli.md E7).

## Bölüm yönetimi: başkanın görev ataması

Kimlik sunucusunda `/Yonetim/Bolum`. Bölüm başkanı kendi bölümündeki akademisyen ve personele görev ve komisyon verir
veya bunları kaldırır. Atanabilir roller tek yerde tanımlıdır (`Roller.BolumBaskaniAtayabilir`):

| Rol | Hedefin kullanıcı türü |
|---|---|
| `danisman` | Akademisyen |
| `bolum_sekreteri` | Personel |
| `intibak_komisyonu` | Akademisyen |
| `staj_komisyonu` | Akademisyen |
| `etik_kurul_uyesi` | Akademisyen |
| `mezuniyet_komisyonu` | Akademisyen |
| `bolum_kurulu_uyesi` | Akademisyen |
| `mudek_komisyonu` | Akademisyen |
| `cap_yandal_koordinatoru` | Akademisyen |
| `iskur_sorumlusu` | Personel |

Listede **olmayanlar**: `ogrenci`, `akademisyen`, `personel`, `bolum_baskani`, `fakulte_sekreteri`. Genel bir yönetici
rolü yoktur. (`cap_yandal_koordinatoru` ve `iskur_sorumlusu` R20'de listeye eklendi; `RolDogrulayici` kuralları
değişmedi.)

Kurallar:

1. **Başkan kimdir:** seed (yerel hesap); kurumsal hesapta fakülte API'sinin `/ayarlar`'ında o bölümün
   `bolum_baskani_eposta`'sı **veya** `KurumsalHesap:EkRoller:<e-posta>` (iki kaynak birleşir, R26). Ekrandan kimse
   başkan ya da fakülte sekreteri yapılamaz veya bu rolden çıkarılamaz.
2. **Her istekte kontrol** (`BolumBaskani` politikası): güncel kaynakta başkanlık (yerelde `AspNetUserRoles`, kurumsalda
   ayrıca canlı `EkRoller` veya `/ayarlar` (5 dk önbellek; API kullanılamazsa API kaynaklı başkanlık verilmez,
   fail-closed)), kullanıcı kaydında dolu `Bolum` ve en çok 15 dakikalık kimlik doğrulama (`auth_time`).
   Çerezdeki rol claim'i yetki için kullanılmaz.
3. **Kapsam:** bölüm ve fakülte başkanın kendi kaydından gelir; istekten bölüm alınmaz. Hedefin bölümü sunucuda
   yeniden bulunur. Hedef akademisyen veya personel olmalıdır; öğrenciye görev verilemez.
4. **Başkan kendi görevlerini değiştiremez.**
5. Her atama ve kaldırma `RolDogrulayici`'dan geçer; ihlal varsa hiçbir şey kaydedilmez ve nedeni gösterilir.
6. **Saklama:** yerel hesapta `AspNetUserRoles` (`RolDegisikligiIslemi` ile: oturumlar kapanır, Back-Channel Logout).
   Kurumsal kişide e-postayla `BolumGorevAtamalari` (R26'dan önceki sicil kayıtları migration'la taşındı; taşınamayanlar
   uygulanmaz); kişi her girişte API rolleri + `EkRoller` + bu atamaları alır (tabloda
   yalnızca atanabilir, aynı fakülte ve bölümdeki, kurallara uyan satırlar uygulanır). Kişinin kaydı varsa değişiklik
   hemen uygulanır.
7. **Salt okunur roller:** fakülte API'sinden hesaplananlar ("Fakülte sistemi") ve `EkRoller`'dekiler
   ("Yapılandırma") gösterilir, kaldırılamaz. Atanabilir listede olmayan yerel roller de kaldırılamaz.
8. Kişi listesi: yerel akademisyen ve personel ile (kurumsal giriş açıksa) `/ayarlar`'daki başkan ve
   `GET /birim/{kod}/danismanlar`. API bölüm listesinde **yalnızca danışmanlık öğrencisi olan öğretim elemanlarını**
   verir; ekranda bunu söyleyen bir not vardır. API'ye ulaşılamazsa yalnızca yerel kişiler gösterilir ve bunu söyleyen
   bir not çıkar.

Development seed'i, seed kullanıcılarında eksik rolleri açılışta geri ekler: ekrandan kaldırılan bir seed rolü yeniden
başlatmada geri gelir ([KNOWN_ISSUES](KNOWN_ISSUES.md) R35).

## Bölüm yönetimi: uygulama erişimi (R22)

Kimlik sunucusunda `/Yonetim/Bolum/Erisim` ("Uygulama erişimi" sekmesi). Bölüm başkanı, **kendi bölümündeki**
kullanıcılar için hangi rolün hangi bölüm otomasyonuna girebileceğini kapatır ve yeniden açar. Genel `izinliRoller`
listeleri ve rol kataloğu değişmez; başkan erişimi yalnızca **daraltır**.

Kurallar:

1. **Daraltma.** Bir rol bir otomasyonda ancak o otomasyonun genel `izinliRoller` listesindeyse ekranda görünür; listede
   olmayan rol ne kapatılır ne açılır (sunucu reddeder). Açmak, kapalılık kaydını silmektir.
2. **Kapsam.** Yalnızca 11 bölüm otomasyonu. Kampüs uygulamaları (Demo OBİS, Demo Yemekhane), Demo API, Tek Kapı ve
   TekSifre uyum modunda kaydedilen istemciler ekranda görünmez, POST ile istense de reddedilir ve karar kuralı onlara
   uygulanmaz.
3. **Kimlere uygulanır.** Yalnızca kullanıcı kaydındaki fakülte ve bölümü başkanınkiyle birebir aynı olanlara; bölümü
   olmayan ve başka bölümdeki kullanıcılar etkilenmez. Fakülte ve bölüm istekten alınmaz.
4. **Erişim kararı** (`Yonetim/BolumErisimi`, tek yer): kişinin, otomasyonun genel listesinde olan ve kendi bölümü için
   kapatılmamış **en az bir rolü** varsa girer; yoksa girmez. Karar authorize, token ve refresh token isteğinde,
   Uygulamalarım kartlarında ve ekrandaki "etkilenen kişi" sayımında aynıdır.
5. **Menü yetkisi değişmez.** Kısıt giriş kapısıdır: birden çok rolü olan ve rollerinden biri açık olan kişi
   uygulamaya girer; uygulama içi menü yine kişinin **bütün** rollerine göre görünür (ör. `intibak_komisyonu` kapalıyken
   `bolum_sekreteri` rolüyle giren, aynı kişi olarak komisyon ekranlarını da görür). Menüyü daraltmak ayrı bir iştir.
6. **Kilitli roller (kapatılamaz): `bolum_baskani` ve `fakulte_sekreteri`.**
   - `bolum_baskani`: başkanın kendi bölümündeki otomasyonlardaki yeri bu rolle gelir (ör. özet ekranları); kapatılabilseydi
     başkan, bölümünü yönetirken yanlışlıkla kendi erişimini keser ve başkansız bir bölüm için başkasının
     müdahalesi gerekirdi. Başkan her zaman en az bir açık rolle (başkanlık) girebilir.
   - `fakulte_sekreteri`: fakülte kapsamlı bir görevdir; bölüm başkanının yetkisi bölümle sınırlıdır.
   Diğer roller (öğrenci, akademisyen, komisyon/kurul üyeleri, danışman, sekreter, koordinatör, İŞKUR sorumlusu,
   MÜDEK) kilitli değildir: hiçbir otomasyonun işleyişi tek bir role bağlı değildir ve her otomasyonda başkan açık kalır
   (İŞKUR'un genel listesinde başkan yoktur; bölüm o uygulamayı kullanmıyorsa listedeki rolleri kapatabilir). Kilit
   ekranda gri "Kilitli" etiketi ve gerekçeyle görünür, sunucu da kapatma isteğini reddeder.
7. **Açık oturumlar.** Kapatınca, rolün kapanmasıyla o uygulamaya erişimini **tamamen** kaybeden kişilerin (başka açık
   rolü kalmayanların) yalnızca o uygulamadaki açık oturumları Back-Channel Logout ile kapanır ve o uygulamaya bağlı
   token'ları (refresh dahil) iptal edilir. Kişinin başka uygulamalardaki oturumları ve kimlik sunucusu oturumu açık
   kalır. Yeniden açmak hiçbir oturumu kapatmaz.
8. **Onay adımı.** "Kapat" önce sayfa içi bir onay gösterir ("Bu işlem X kişinin bu uygulamadaki açık oturumunu
   kapatır."; X, o rolün kapanmasıyla erişimini tamamen kaybedecek kişi sayısı, başka açık rolüyle girmeye devam
   edenler sayılmaz). GET hiçbir şey değiştirmez; kapatma yalnızca onay formunun POST'uyla olur. "Aç" onaysızdır.
9. **Reddedilen kişi** kimlik sunucusunun "Erişim reddedildi" ekranını 403 ile görür ve yalnızca şu cümleyi okur: "Bölümün bu
   uygulamaya erişimi kapattı. Bilgi için bölüm başkanlığına başvur." (genel "Bu sayfayı açma yetkin yok" cümlesi bu durumda çıkmaz; ikisi çelişir). Kısıtın nedeni olmadığı retlerde (rol yok)
   davranış ve metin değişmez.
10. **Denetim:** `BolumErisimKapatildi`, `BolumErisimAcildi` (client_id, rol, bölüm, fakülte, etkilenen kişi, kapatılan
    oturum), reddedilen işlemler `BolumYonetimReddedildi` + neden, kısıt yüzünden reddedilen girişler
    `IstemciErisimiReddedildi` (`neden=bolum_kisiti`).

## Yeni rol eklemek

`Roller.Katalog`'a bir satır eklenir: kimlik, Türkçe ad, katman, kısa açıklama, (görev rolüyse) verilebileceği
kullanıcı türü ve gerekiyorsa kapsam. `[Authorize(Roles = …)]` gibi kullanımlar için aynı dosyaya bir sabit de
eklenebilir. Kimlik sunucusu rolü bir sonraki açılışta oluşturur; Hesabım ve Profilim onu kendi katmanında gösterir.

## Plan matrisi

> **Uygulandı.** Bütün satırlar (11 otomasyon) uygulamalardaki gerçek temsili ekranlardır (menüdeki adlarıyla; kaynağı
> her otomasyonun `<Ad>Otomasyonu.Menu`'sü).

| Otomasyon | Rol | Temsili ekranlar |
|---|---|---|
| İntibak | `ogrenci` | İntibak başvurusu, Başvurum (durum ve aşamalar), İntibak sonucu |
| | `intibak_komisyonu` | Bekleyen başvurular, Ders eşleştirme (muafiyet kararıyla), Komisyon kararları |
| | `bolum_baskani` | Onay listesi |
| | `bolum_sekreteri` | İntibak raporları |
| | `fakulte_sekreteri` | Yönetim kurulu evrakı (fakülte, bölümlere göre) |
| Staj | `ogrenci` | Stajlarım, Staj başvurusu, Staj defterim, Sonuç |
| | `staj_komisyonu` | Başvuru inceleme, Defter değerlendirme, Yıllara göre takip |
| | `bolum_sekreteri` | Evrak takibi |
| | `bolum_baskani` | Özet |
| Etik Kurul | `akademisyen` | Etik başvurusu, Başvurularım |
| | `etik_kurul_uyesi` | Atanan dosyalar, Görüş |
| | `bolum_baskani` | Karar listesi |
| Mezuniyet | `ogrenci` | Mezuniyet durumum, Mezuniyet başvurusu, İlişik kesme |
| | `mezuniyet_komisyonu` | Mezuniyet adayları (Onayla, Eksik bildir) |
| | `bolum_sekreteri` | Dekanlığa gidecek liste |
| | `fakulte_sekreteri` | Gelen mezuniyet listeleri (diploma hazırlık durumu) |
| Bölüm Kurul Karar | `bolum_baskani` | Toplantı ve gündem |
| | `bolum_kurulu_uyesi` | Gündem, Oylama |
| | `bolum_sekreteri` | Tutanak ve arşiv |
| | `fakulte_sekreteri` | Gelen kararlar |
| Öğrenci Danışmanlık | `danisman` | Öğrenci listesi (görüşme uyarısıyla), Görüşme notları |
| | `ogrenci` | Danışmanım, Görüşme talebi |
| | `bolum_baskani` | Danışman atama |
| İŞKUR | `iskur_sorumlusu` | Devam girişi, Takip (bölüm) |
| | `ogrenci` | Devam durumum |
| MÜDEK | `mudek_komisyonu` | Raporlar, Program çıktıları, Eksikler |
| | `akademisyen` | Ders çıktısı veri girişi |
| | `bolum_baskani` | Raporlar |
| | `bolum_sekreteri` | Rapor ve evrak arşivi |
| Lisans Projeleri | `ogrenci` | Konu seçimi, Proje aşamalarım |
| | `akademisyen` | Konu önerisi, Değerlendirme |
| | `bolum_baskani` | Eşleştirme |
| Sınav Başarısı Analizi | `akademisyen` | Kendi derslerim |
| | `bolum_baskani` | Bölüm geneli |
| | `mudek_komisyonu` | Çıktı bazlı analiz |
| ÇAP-Yandal | `ogrenci` | Başvuru (şart göstergesi), Başvurularım, Programdaki ilerlemem |
| | `cap_yandal_koordinatoru` | Gelen başvurular, Öğrenci takibi |
| | `bolum_sekreteri` | Evrak |
| | `bolum_baskani` | Başvuru onayı |

Danışman hoca ve proje hocası gibi kişiye bağlı ilişkiler rol değildir, uygulama verisinde tutulur (ör. danışmanın
öğrenci listesi, projenin hocası); rol yalnızca ekranın kime açık olduğunu belirler.

Bölümün 11 otomasyonunun hepsi temsili ekranlarıyla eklendi: **İntibak** (5301), **Staj** (5302), **Etik Kurul** (5303),
**Mezuniyet** (5304), **Bölüm Kurul Karar** (5305), **Öğrenci Danışmanlık** (5306), **İŞKUR** (5307), **MÜDEK** (5308),
**Lisans Projeleri** (5309), **Sınav Başarısı Analizi** (5310) ve **ÇAP-Yandal** (5311) (`src/Selcuk.Otomasyon.<Ad>`;
ekranlar ve roller `<Ad>Otomasyonu.Menu`'de, README > Bölüm otomasyonları). Yeni bir otomasyon
[otomasyon-sablonu.md](otomasyon-sablonu.md)'deki kontrol listesiyle eklenir.

Rol sahibi kullanıcılar kullanıcı türlerinin ekranlarını da görür: örneğin `bolum_baskani` aynı zamanda
`akademisyen`'dir ve Etik Kurul'da başvuru, Lisans Projeleri'nde konu önerisi ekranlarını da görür.
