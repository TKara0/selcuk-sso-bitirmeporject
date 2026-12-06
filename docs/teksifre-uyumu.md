# TekSifre uyum modu (R21)

Fakülte grubundaki otomasyonlar TekSifre kitiyle (v0.3.2) yazıldıysa, bu kimlik sunucusuna **yalnızca Authority'yi
`https://localhost:5001` yaparak** bağlanabilir. Uyum modu açıkken kitin kendi doğrulama aracı
(`node teksifre-dogrula.mjs <teksifre-istemci.json> --teksifre https://localhost:5001`) 9 denetimin 9'unu geçer
(2026-12-07'de elle çalıştırıldı, aşağıdaki bölüm).

Bu proje bir kimlik sağlayıcıdır; TekSifre'nin istemci tarafı iskeleti veya kitin hiçbir dosyası depoda yoktur
(kit "tüm hakları saklıdır" lisanslıdır). Sözleşme yalnızca kendi kodumuzda ve kendi sözlerimizle uygulandı; ayrıntılı
tablo [DECISIONS.md](DECISIONS.md) > "TekSifre uyum modu".

## Varsayılan: kapalı

`TekSifreUyum:Etkin` varsayılan `false`. Kapalıyken:

- `/giris`, `/giris/dogrulama`, `/hesabim`, `/cikis` yoktur (404).
- `kurum` kapsamı kayıtlı değildir; discovery'de `form_post` yanıt kipi ilan edilmeye devam eder.
- Mevcut 14 istemcinin id_token, access token ve userinfo içeriği, onay/çıkış ekranları, oturumsuz authorize'ın
  `/Account/Login`'e yönlenmesi bugünkü gibidir.
- Hiçbir istemci dosyası okunmaz, hiçbir demo kullanıcı oluşturulmaz.

Mod **yalnızca Development** (ve testlerde `Testing`) ortamında açılabilir; başka ortamda `Etkin=true` verilirse uygulama
açılışta Türkçe bir hatayla durur.

## Nasıl açılır

1. Grubun `teksifre-istemci.json` dosyasını (kitin şemasındaki alanlar: `istemci`, `yeniRoller`, `demoKullanicilar`,
   `test`) hazırla. Gizli istemcinin `sir`'i yalnızca yerelde, git dışı bu dosyada durur.
2. Demo kullanıcılar isteniyorsa parolayı user-secrets'a koy (hiçbir dosyaya yazılmaz):
   `dotnet user-secrets set "TekSifreUyum:DemoParola" "<parola>" --project src/Selcuk.Identity`.
   Parola yoksa demo kullanıcılar oluşturulmaz ve açılışta tek satırlık bir uyarı yazılır; istemci yine kaydedilir.
3. Kimlik sunucusunu dosyayla başlat (birden çok `--istemci` verilebilir):
   - `dotnet run --project src/Selcuk.Identity -- --istemci C:\yol\teksifre-istemci.json`
   - veya `powershell -ExecutionPolicy Bypass -File scripts\run-all.ps1 -TekSifreIstemci C:\yol\teksifre-istemci.json`
   - veya `python start.py --teksifre C:\yol\teksifre-istemci.json`
   - veya ayar: `TekSifreUyum:Etkin=true` ve `TekSifreUyum:IstemciDosyalari:0=<yol>`.
4. Otomasyonda Authority `https://localhost:5001` olsun (issuer sondaki `/` ile `https://localhost:5001/` döner;
   kit ikisini de aynı sayar). Geliştirme sertifikasına güven için `dotnet dev-certs https --trust`; Node tabanlı araçlar
   `node --use-system-ca` ile çalıştırılır. Kimlik sunucusunun adresi, https'i ve `Secure` çerezi değişmez.
5. Doğrula: `node --use-system-ca teksifre-dogrula.mjs <json> --teksifre https://localhost:5001 --parola <DemoParola>`.

## İstemci dosyası doğrulaması

Dosya kendi okuyucumuzla doğrulanır; hata iletisi dosya yolunu ve alan adını söyler (`'istemci.clientId' ...`) ve
uygulama açılmaz. Kurallar: `clientId` `^[a-z0-9][a-z0-9-]{2,63}$`; `tur` `gizli` (en az 24 karakterlik `sir` şart) veya
`acik` (`sir` yasak); rol kodları `^[A-Z][A-Za-z0-9]{2,49}$`; dönüş, çıkış ve Back-Channel adresleri `http(s)://localhost`
veya `127.0.0.1`; `kapsamlar` yalnızca `openid profile email roles kurum offline_access` kümesinden; `SistemYoneticisi`
hiçbir `izinliRoller` listesinde ve demo kullanıcıda olamaz; aynı `clientId` iki dosyada olamaz; demo kullanıcının
rolü yerleşik üç tür, `BolumBaskani` veya `yeniRoller`'de tanımlı olmalıdır. `corsKaynaklari` okunur ama **uygulanmaz**
(CORS genişletilmez; açılışta bir uyarı yazılır).

Kayıt idempotenttir: istemci `kaynak = teksifre-istemci` işaretiyle eklenir veya güncellenir. Başka kaynaktan gelen bir
istemcinin (ör. `demo-obis`) kimliği dosyada geçerse açılış durur. Uygulamalarım'da kart "Fakülte otomasyonları"
grubunda görünür (yalnızca izinli rollere). **Dosyadan çıkarılan istemci silinmez**; olduğu gibi kalır (farklı gruplar
sırayla açılabilir); silmek için yerel veritabanını sıfırla.

## Ne uyumlu, ne değil

| Konu | Durum |
|---|---|
| Discovery, authorize (code + PKCE S256), token, userinfo, revocation, refresh | Uyumlu (zaten vardı) |
| Oturumsuz authorize → `/giris` | Uyumlu (yalnızca uyum modunda; çerezin `LoginPath`'i) |
| `/giris` formu (`girisFormu`, `UserName`, `Password`, antiforgery, başarıda 3xx, 2FA'da `/giris/dogrulama`) | Uyumlu; mevcut giriş sayfasının kurumsal giriş, kilit, istek sınırı ve denetimini paylaşır |
| `/hesabim` (oturum açıkken 200 + `/cikis` formu), `POST /cikis` | Uyumlu; çıkış işlemi (`OturumKapatici`) `/connect/logout` ile paylaşılır |
| End-session `id_token_hint` ile onaysız çıkış | Uyumlu: yalnızca TekSifre istemcisinin geçerli hint'i ve oturumdaki kullanıcıyla aynı `sub`; diğer isteklerde onay sayfası kalır (form `cikisOnayFormu`) |
| Onay ekranı | TekSifre istemcilerinde yok (`ConsentTypes.Implicit`) |
| Back-Channel Logout (`logout_token`) | Uyumlu; yalnızca TekSifre istemcisine `http://localhost` adresine gönderim izni eklendi |
| Yetkisiz kullanıcı | Authorize kendi kaynağımızda 403 + "erişim yok" ekranı; istemciye dönülmez. Diğer istemcilerimiz `access_denied` ile dönmeye devam eder |
| Tanı metinleri | Bilinmeyen `client_id` → 400 "client_id gecersiz"; kayıtsız `redirect_uri` → 400 "redirect_uri kayitli degil" (yalnızca uyum modunda) |
| `form_post` yanıt kipi | **Uyumlu değil, bilinçli**: OpenIddict'in otomatik formu satır içi betik ister, CSP gevşetilmez. Uyum modunda ilan edilmez; kit query kullanır |
| `corsKaynaklari` (açık istemci) | **Uygulanmaz** (CORS genişletilmedi) |
| `SistemYoneticisi` | Yalnızca `yonetici` hesabında; hiçbir uygulamaya erişim vermez |
| Kitin portları | Çakışma var, aşağıda |

## Roller ve claim'ler (yalnızca TekSifre istemcileri için)

TekSifre istemcisi rolü bizim katalogdan **türetilmiş** biçimde görür; katalog değişmedi.

| Bizdeki rol | TekSifre'ye giden |
|---|---|
| `ogrenci` | `Ogrenci` |
| `akademisyen` | `AkademikPersonel` |
| `personel` | `IdariPersonel` (idari personel kuralı: yalnızca `personel` türündeki kullanıcı; bölüm sekreteri, fakülte sekreteri, İŞKUR sorumlusu gibi görev rolleri tür vermez) |
| `bolum_baskani` | `BolumBaskani` |
| danışman, komisyon, kurul, sekreter, İŞKUR, ÇAP-Yandal koordinatörü, MÜDEK… | **Gitmez** |
| (dosyadaki `yeniRoller`, ör. `OrnekYoneticisi`) | Kullanıcı claim'i `teksifre_rol` olarak saklanır ve gider |

`role` claim'i tek rolde bile JSON dizisidir. `izinliRoller` bu türetilmiş kümeye göre değerlendirilir; boşsa uygulama
herkese açıktır. **Politika farkı:** TekSifre komisyon ve kurul üyeliğini uygulamanın kendi içinde tutar; bizde bunlar
kimlik sunucusunda atanır ve istemciye gönderilmez. Bir fakülte uygulaması bu rolleri TekSifre'den bekliyorsa onları kendi
kaydından okumalıdır.

id_token ve userinfo: `sub`, `sid` (yalnızca id_token), `name`, `given_name`, `family_name`, `preferred_username`,
`email`, `email_verified` (boolean), `role` (dizi), `user_type`, `title`, `student_no`, `personnel_no`, `department`
(bölüm adı, sondaki " Bölümü" atılmış). `given_name`/`family_name`: son sözcük soyad, kalanı ad; tek sözcüklü adda yalnızca
`given_name`. `user_type`/`title`/`student_no`/`personnel_no`/`department` `kurum` kapsamıyla gelir; `profile` ve `email`
kapsamları kendi claim'lerini verir. Access token küçük kalır (profil yok); bizim 14 istemcimizin claim'leri
(`fakulte`, `bolum`, `sicil`, `ogrenci_no`) TekSifre istemcisine gitmez.

## Demo kullanıcılar

Yalnızca uyum modunda ve `TekSifreUyum:DemoParola` varsa oluşturulur; hepsinin parolası o değerdir, hiçbir dosyada yoktur.
`yonetici` (yalnızca `SistemYoneticisi`), `231101001` ve `231101002` (öğrenci), `akademik1` (akademik personel),
`idari1` (idari personel), `baskan1` (akademik + bölüm başkanı; `/Yonetim/Bolum`'a girer). Var olan kullanıcıya ve
parolasına dokunulmaz; mevcut altı gösterim hesabı etkilenmez. `python start.py --teksifre` ile başlatınca
`TEST_KULLANICILARI.md`'ye yalnızca bu kullanıcı adlarını sayan bir satır eklenir.

## Port çakışması

Kitin örnek dosyalarındaki MÜDEK (5300/5301) ve Lisans Projeleri (5310/5311) adresleri bu projedeki otomasyon
portlarıyla (5301–5311) çakışır. **Portlar değiştirilmedi**; kit istemcisi bizim otomasyonlarımızla aynı anda
çalıştırılacaksa kendi portunu (`teksifre-istemci.json` ve uygulamanın `Urls` ayarı) boş bir porta almalıdır
([KNOWN_ISSUES](KNOWN_ISSUES.md) R38).

## Elle doğrulama (2026-12-07)

Örnek istemci `ornekler/teksifre-ornek-istemci` (çözüm dışı; kitin `TekSifre.Client.AspNetCore` 0.2.1 paketi yalnızca
orada, `indir.ps1` ile indirilir, indirilenler git dışı). `http://localhost:5401`. Kit aracı 9/9:
1 TekSifre ayakta, 2 istemci kayıtlı ve dönüş adresi tanınıyor, 3 uygulama oturum adresi korunuyor (401), 4 giriş,
5 oturum yanıtında kullanıcı, 6 tek çıkış (back-channel), 7 uygulamadan çıkış, 8 izinsiz kullanıcı 403 "erişim yok",
9 güvenlik uyarısı yok.

Demo OBİS ile tek giriş: örneğe girdikten sonra Demo OBİS parola sorulmadan açılır (yalnızca bu istemcinin kendi
"izin ver" onayı çıkar); örnekten çıkınca Demo OBİS oturumu da kapanır (back-channel) ve yeniden girişte parola sorulur.

## Test

`tests/Selcuk.Identity.Tests/TekSifreUyumTests.cs` (ağ ve Node yok; Back-Channel POST'ları sahte alıcıya gider).
