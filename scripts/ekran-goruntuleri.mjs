// Ekran görüntüleri: kimlik sunucusu, Demo OBİS, Demo Yemekhane, bölüm otomasyonları (Staj, İntibak, Mezuniyet,
// ÇAP-Yandal, Etik Kurul, Bölüm Kurul Karar, Lisans Projeleri, Öğrenci Danışmanlık, İŞKUR, MÜDEK, Sınav Başarısı
// Analizi) ve Tek Kapı ekranlarını Playwright ile çeker.
//
//   docs/tasarim/d2/    gözden geçirme için her ekranın açık, koyu (1280 × 800) ve 390px (mobil) hâli, tam sayfa
//   docs/tez-gorselleri/ tez için seçilmiş ekranlar, açık tema, 1440px genişlik, tam sayfa
//     (35-38: Uygulamalarım grupları ve alt uygulamalardaki dönüş bağlantısı; ikisi yalnızca üst çubuğu, öğe görüntüsü)
//     (39-41: Demo OBİS yeni arayüzü: Anasayfa (öğrenci), Transkript ve 390px dar ekran; sonuncusu 390 px genişlikte)
//     (42-44: R11 yerleşimi: gezinti yolu ve ikonlu menünün göründüğü Staj defterim ekranı, aynı ekranın 390 px dar hâli
//      ve Hesabım sayfası)
//     (45-48: kurumsal hesapla, fakülte test API'sinin kurgusal verisini gösteren ekranlar; yalnızca --sadece kurumsal)
//
//     (49-50: bölüm yönetimi: kişi listesi ve görev kaldırma onayı)
//     (51: bölüm yönetimi, Şart değerleri sekmesi)
//     (52: bölüm yönetimi, Uygulama erişimi sekmesi; kapatma onayı ve kısıt yüzünden çıkan 403 yalnızca d2'de)
//
// yonetim grubu: yalnızca yerel hesaplarla (baskan.test; yetkisiz ekran için hoca.test). kurumsal grubu seçilmemişse
// kurumsal giriş bu çalıştırmada kapatılır: kişi listesi için fakülte test API'sine istek gitmez.
//
// kurumsal grubu (varsayılan çalıştırmaya DAHİL DEĞİL, açıkça istenir): belgelenmiş örnek hesap ekaraca ile TEK oturum
// açar (fakülte test API'sine bir doğrulama isteği), yalnızca tez görsellerini yazar. Şifre bu betikte yoktur; git dışı
// TEST_KULLANICILARI.md'den okunur (önce: python start.py --hesaplar), yazdırılmaz ve çekimden önce sayfada aranır.
//
// Kullanım (proje kökünden; bir kez: cd araclar\tek-kapi; npm ci):
//   node --use-system-ca scripts/ekran-goruntuleri.mjs
//   node --use-system-ca scripts/ekran-goruntuleri.mjs --sadece intibak,mezuniyet,cap
//
// --sadece: yalnızca verilen grupların ekranları çekilir ve yalnızca onların eski PNG'leri silinir (diğer PNG'lere
// dokunulmaz). Gruplar: kimlik, obis, yemekhane, staj, tekkapi, intibak, mezuniyet, cap, etik-kurul, bolum-kurul,
// lisans-projeleri, danismanlik, iskur, mudek, sinav-analizi, yonetim. Verilmezse hepsi (ve bütün eski PNG'ler silinir).
//
// --cikti <klasör>: görüntüler docs/ yerine verilen klasöre yazılır (<ad>-acik|koyu|mobil.png); docs/tasarim/d2 ve
//   docs/tez-gorselleri'ne hiçbir şey yazılmaz ve oradaki PNG'ler silinmez (önizleme için; ör. TestResults/onizleme,
//   .gitignore'da). docs/ altındaki klasör reddedilir.
// --ekranlar <ad,ad,...>: yalnızca adı verilen ekranlar çekilir (gruplar adlarından türetilir; akış yine baştan sona
//   yürür). Ör. --ekranlar giris,hesabim,staj-ana --cikti TestResults\onizleme
//
// Ne yapar:
//   - 4545, 5001, 5101, 5102, 5201, 5301-5311 portlarından biri doluysa veya logs/run-all.pids'teki süreçler hâlâ
//     çalışıyorsa durur (kullanıcının uygulamalarına dokunmaz).
//   - Kimlik sunucusu için geçici bir LocalDB veritabanı (SelcukSSO_Ekran_<rastgele>) kurar (şema: kimlik sunucusunun
//     --migration-uygula seçeneği; çıkış kodu 4 bağlanılamadı, 5 uygulanamadı); test kullanıcılarının
//     şifreleri ve demo istemci sırrı bu çalıştırma için rastgele üretilir, yalnızca bellekte ve başlatılan süreçlerin
//     ortam değişkenlerinde durur (yazdırılmaz, dosyaya yazılmaz). Yalnızca test kullanıcıları (203011001,
//     203011002, hoca.test, personel.test, komisyon.test, baskan.test, koordinator.test, etik.test, iskur.test,
//     mudek.test) kullanılır.
//   - Uygulamaları scripts/run-all.ps1 -TarayiciAcma -ArkaPlan ile başlatır (pencere açılmaz, çıktılar
//     logs/<uygulama>.log, PID'ler logs/run-all.pids); Tek Kapı'yı GEÇİCİ bir veri klasörüyle
//     (PORTAL_DATA_DIR) SSO modunda kendisi başlatır. Gerçek kasaya (araclar/tek-kapi/data) dokunmaz, okumaz.
//     Tek Kapı'da yalnızca portal ekranları çekilir: hiçbir sistem "Aç"ılmaz, yönetilen tarayıcı başlatılmaz; kasaya
//     yalnızca test/mock-sites.js'teki sahte bilgiler girilir.
//   - QR kod, doğrulayıcı anahtarı ve kurtarma kodları çekimden önce örnek değerlerle değiştirilir (D1'deki gibi);
//     her çekimden önce sayfada bu çalıştırmanın sırlarından (şifreler, anahtar, kodlar) biri var mı diye bakılır.
//   - Bitince (hata olsa da) yalnızca kendi başlattığı süreçleri durdurur (PID kaydından scripts/durdur-hepsi.ps1 ve
//     kendi başlattığı Tek Kapı), portların boşaldığını denetler, geçici veritabanını ve veri klasörünü siler.
//
// Bağımlılık: araclar/tek-kapi'deki Playwright (yeni paket kurulmaz). TLS doğrulaması kapatılmaz: tarayıcı ve Tek
// Kapı .NET geliştirme sertifikasına Windows sertifika deposu üzerinden güvenir (dotnet dev-certs https --trust).

import { spawn, spawnSync } from 'node:child_process';
import { createRequire } from 'node:module';
import crypto from 'node:crypto';
import fs from 'node:fs';
import net from 'node:net';
import os from 'node:os';
import path from 'node:path';
import { fileURLToPath } from 'node:url';

const KOK = path.resolve(path.dirname(fileURLToPath(import.meta.url)), '..');
const TEK_KAPI = path.join(KOK, 'araclar', 'tek-kapi');
const tekKapiden = createRequire(path.join(TEK_KAPI, 'package.json'));
const { chromium } = tekKapiden('playwright');
const { USER: SAHTE } = tekKapiden('./test/mock-sites.js');

const argDegeri = (ad) => {
  const i = process.argv.indexOf(ad);
  return i >= 0 ? (process.argv[i + 1] ?? '') : null;
};
const CIKTI = argDegeri('--cikti') === null ? null : path.resolve(argDegeri('--cikti') || '');
if (CIKTI !== null && (!argDegeri('--cikti') || !path.relative(path.join(KOK, 'docs'), CIKTI).startsWith('..'))) {
  console.error('--cikti: docs/ dışında bir klasör verilmeli (docs altındaki görüntüler toplu yenilemede güncellenir).');
  process.exit(1);
}
const D2 = CIKTI ?? path.join(KOK, 'docs', 'tasarim', 'd2');
const TEZ = CIKTI ? null : path.join(KOK, 'docs', 'tez-gorselleri');
const KIMLIK = 'https://localhost:5001';
const OBIS = 'https://localhost:5101';
const YEMEKHANE = 'https://localhost:5102';
const STAJ = 'https://localhost:5302';
const INTIBAK = 'https://localhost:5301';
const MEZUNIYET = 'https://localhost:5304';
const CAP = 'https://localhost:5311';
const ETIK_KURUL = 'https://localhost:5303';
const BOLUM_KURUL = 'https://localhost:5305';
const LISANS_PROJELERI = 'https://localhost:5309';
const DANISMANLIK = 'https://localhost:5306';
const ISKUR = 'https://localhost:5307';
const MUDEK = 'https://localhost:5308';
const SINAV_ANALIZI = 'https://localhost:5310';
const TEK_KAPI_ADRES = 'http://127.0.0.1:4545';
const PORTLAR = [4545, 5001, 5101, 5102, 5201, 5301, 5302, 5303, 5304, 5305, 5306, 5307, 5308, 5309, 5310, 5311];

// Ekran grupları (--sadece). Ekran adının öneki grubunu belirler; önekli olmayanlar kimlik sunucusunundur.
const GRUPLAR = ['kimlik', 'obis', 'yemekhane', 'staj', 'tekkapi', 'intibak', 'mezuniyet', 'cap', 'etik-kurul', 'bolum-kurul',
  'lisans-projeleri', 'danismanlik', 'iskur', 'mudek', 'sinav-analizi', 'yonetim', 'kurumsal'];
// Dış servise giriş yapan grup yalnızca açıkça istenince çalışır.
const VARSAYILAN_GRUPLAR = GRUPLAR.filter((g) => g !== 'kurumsal');
const ESKI_GRUPLAR = ['kimlik', 'obis', 'yemekhane', 'staj', 'tekkapi'];
const grubu = (ad) => GRUPLAR.find((g) => g !== 'kimlik' && ad.startsWith(g + '-')) ?? 'kimlik';
const sadeceArg = process.argv.indexOf('--sadece');
const EKRANLAR = argDegeri('--ekranlar') === null ? null
  : new Set(argDegeri('--ekranlar').split(',').map((a) => a.trim()).filter(Boolean));
if (EKRANLAR !== null && EKRANLAR.size === 0) {
  console.error('--ekranlar: en az bir ekran adı verilmeli.');
  process.exit(1);
}
const SECILI = sadeceArg >= 0 ? (process.argv[sadeceArg + 1] ?? '').split(',').map((g) => g.trim()).filter(Boolean)
  : EKRANLAR ? [...new Set([...EKRANLAR].map(grubu))] : VARSAYILAN_GRUPLAR;
const bilinmeyen = SECILI.filter((g) => !GRUPLAR.includes(g));
if (sadeceArg >= 0 && (SECILI.length === 0 || bilinmeyen.length)) {
  console.error(`--sadece: geçersiz grup (${bilinmeyen.join(', ') || 'boş'}). Gruplar: ${GRUPLAR.join(', ')}`);
  process.exit(1);
}
const seciliMi = (ad) => SECILI.includes(grubu(ad)) && (!EKRANLAR || EKRANLAR.has(ad));

// Bu çalıştırmanın sırları: yalnızca bellekte.
const rastgele = (n) => crypto.randomBytes(n).toString('base64url');
const sifreUret = () => `Ek${rastgele(12)}7a`;
const SIFRELER = {
  ogrenci: sifreUret(), ogrenci2: sifreUret(), akademisyen: sifreUret(), personel: sifreUret(), komisyon: sifreUret(),
  baskan: sifreUret(), koordinator: sifreUret(), etik: sifreUret(), iskur: sifreUret(), mudek: sifreUret(),
};
const ISTEMCI_SIRRI = rastgele(32);
const ANA_SIFRE = `Kasa-${rastgele(12)}`;
const sirlar = [...Object.values(SIFRELER), ISTEMCI_SIRRI, ANA_SIFRE, SAHTE.obisPass, SAHTE.mailPass];

const VERITABANI = `SelcukSSO_Ekran_${crypto.randomBytes(4).toString('hex')}`;
const ORTAM = {
  ...process.env,
  ConnectionStrings__SelcukSSO: `Server=(localdb)\\MSSQLLocalDB;Database=${VERITABANI};Trusted_Connection=True;MultipleActiveResultSets=true`,
  TestKullanicilari__Ogrenci__Sifre: SIFRELER.ogrenci,
  TestKullanicilari__Akademisyen__Sifre: SIFRELER.akademisyen,
  TestKullanicilari__Personel__Sifre: SIFRELER.personel,
  TestKullanicilari__Komisyon__Sifre: SIFRELER.komisyon,
  TestKullanicilari__BolumBaskani__Sifre: SIFRELER.baskan,
  TestKullanicilari__Ogrenci2__Sifre: SIFRELER.ogrenci2,
  TestKullanicilari__Koordinator__Sifre: SIFRELER.koordinator,
  TestKullanicilari__Etik__Sifre: SIFRELER.etik,
  TestKullanicilari__Iskur__Sifre: SIFRELER.iskur,
  TestKullanicilari__Mudek__Sifre: SIFRELER.mudek,
  // Gizli istemciler aynı sırrı kullanır (hepsi Kimlik:ClientSecret okur; ortam değişkeni ortak).
  Istemciler__DemoObis__ClientSecret: ISTEMCI_SIRRI,
  Istemciler__DemoYemekhane__ClientSecret: ISTEMCI_SIRRI,
  Istemciler__StajOtomasyonu__ClientSecret: ISTEMCI_SIRRI,
  Istemciler__IntibakOtomasyonu__ClientSecret: ISTEMCI_SIRRI,
  Istemciler__MezuniyetOtomasyonu__ClientSecret: ISTEMCI_SIRRI,
  Istemciler__CapYandalOtomasyonu__ClientSecret: ISTEMCI_SIRRI,
  Istemciler__EtikKurulOtomasyonu__ClientSecret: ISTEMCI_SIRRI,
  Istemciler__BolumKurulOtomasyonu__ClientSecret: ISTEMCI_SIRRI,
  Istemciler__LisansProjeleriOtomasyonu__ClientSecret: ISTEMCI_SIRRI,
  Istemciler__DanismanlikOtomasyonu__ClientSecret: ISTEMCI_SIRRI,
  Istemciler__IskurOtomasyonu__ClientSecret: ISTEMCI_SIRRI,
  Istemciler__MudekOtomasyonu__ClientSecret: ISTEMCI_SIRRI,
  Istemciler__SinavAnaliziOtomasyonu__ClientSecret: ISTEMCI_SIRRI,
  Kimlik__ClientSecret: ISTEMCI_SIRRI,
};
delete ORTAM.Olcum__HizSiniriGevset;
// Bölüm yönetimi görüntüleri yalnızca yerel kişileri gösterir.
if (SECILI.includes('yonetim') && !SECILI.includes('kurumsal')) ORTAM.KurumsalHesap__Mod = 'Kapali';

const sorunlar = [];
const cekilenler = [];

function calistir(komut, argumanlar, ortam = process.env) {
  const sonuc = spawnSync(komut, argumanlar, { cwd: KOK, env: ortam, stdio: 'inherit', shell: false });
  if (sonuc.status !== 0) throw new Error(`${komut} ${argumanlar[0]} başarısız (çıkış kodu ${sonuc.status})`);
}

// run-all.ps1 -ArkaPlan'ın PID kaydı: bu betiğin başlattığı uygulamalar yalnızca bu kayıttan (PID + başlangıç zamanı)
// scripts/durdur-hepsi.ps1 ile kapatılır. Eskiden pencereler komut satırı eşleştirmesiyle bulunuyordu; kapatma komutunu
// çalıştıran powershell'in kendi komut satırı da aynı kalıbı içerdiği için kendini öldürüyor, sıraya göre hiçbir
// pencereyi kapatamıyordu ("0 pencere").
const PID_DOSYASI = path.join(KOK, 'logs', 'run-all.pids');

// Kayıttaki PID'lerden hâlâ çalışan var mı (kullanıcının kendi -ArkaPlan çalıştırması: ona dokunulmaz).
function kayittaCalisanVarMi() {
  if (!fs.existsSync(PID_DOSYASI)) return false;
  return fs.readFileSync(PID_DOSYASI, 'utf8').split(/\r?\n/).some((satir) => {
    const pid = Number(satir.split('\t')[0]);
    if (!Number.isInteger(pid) || pid <= 0) return false;
    try { process.kill(pid, 0); return true; } catch { return false; }
  });
}

// Kimlik sunucusunun --migration-uygula seçeneği (dotnet-ef gerekmez). Çıkış kodları: 0 tamam, 4 veritabanına
// bağlanılamadı, 5 migration uygulanamadı; diğerleri beklenmeyen hata. Bağlantı dizesi yazdırılmaz.
function migrationUygula(ortam) {
  const sonuc = spawnSync('dotnet', ['run', '--no-build', '--project', 'src/Selcuk.Identity', '--', '--migration-uygula'],
    { cwd: KOK, env: ortam, stdio: 'inherit', shell: false });
  switch (sonuc.status) {
    case 0: return;
    case 4: throw new Error('Migration uygulanamadı: LocalDB\'ye bağlanılamadı (çıkış kodu 4). '
      + 'sqllocaldb info MSSQLLocalDB ile LocalDB\'nin çalıştığını denetle (sqllocaldb start MSSQLLocalDB).');
    case 5: throw new Error('Migration uygulanamadı: veritabanı şemaya geçirilemedi (çıkış kodu 5). Ayrıntı yukarıdaki çıktıda.');
    default: throw new Error(`Migration komutu beklenmeyen biçimde bitti (çıkış kodu ${sonuc.status}). `
      + 'dotnet build SelcukSSO.sln ile derleme hatası var mı bak.');
  }
}

const portDoluMu = (port, host) => new Promise((tamam) => {
  const soket = net.connect({ port, host });
  soket.once('connect', () => { soket.destroy(); tamam(true); });
  soket.once('error', () => tamam(false));
  soket.setTimeout(1000, () => { soket.destroy(); tamam(false); });
});

const bekle = (ms) => new Promise((r) => setTimeout(r, ms));

// RFC 6238 TOTP (SHA-1, 30 sn, 6 hane): yalnızca bu betikte, test kullanıcısının doğrulayıcı uygulaması yerine.
function base32(metin) {
  const abc = 'ABCDEFGHIJKLMNOPQRSTUVWXYZ234567';
  let bitler = '';
  for (const c of metin.replace(/[\s=]/g, '').toUpperCase()) bitler += abc.indexOf(c).toString(2).padStart(5, '0');
  const bayt = [];
  for (let i = 0; i + 8 <= bitler.length; i += 8) bayt.push(parseInt(bitler.slice(i, i + 8), 2));
  return Buffer.from(bayt);
}

let sonAdim = 0;

function totp(anahtar) {
  sonAdim = Math.floor(Date.now() / 30000);
  const adim = Buffer.alloc(8);
  adim.writeBigUInt64BE(BigInt(sonAdim));
  const h = crypto.createHmac('sha1', base32(anahtar)).update(adim).digest();
  const o = h[h.length - 1] & 15;
  return String((h.readUInt32BE(o) & 0x7fffffff) % 1000000).padStart(6, '0');
}

// Kabul edilen kod 3 dk tekrar kabul edilmez (TOTP tekrar koruması): önceki koddan sonraki zaman adımını bekler.
async function yeniTotp(anahtar) {
  while (Math.floor(Date.now() / 30000) <= sonAdim) await bekle(1000);
  return totp(anahtar);
}

// ---------- Çekim ----------

async function hazirla(sayfa) {
  await sayfa.mouse.move(0, 0);
  await sayfa.evaluate(async () => {
    if (document.activeElement && document.activeElement !== document.body) document.activeElement.blur();
    await document.fonts.ready;
  });
  await bekle(150);
}

async function sirKontrolu(sayfa, ad) {
  const icerik = await sayfa.content();
  const bulunan = sirlar.filter((s) => s && icerik.includes(s));
  if (bulunan.length) throw new Error(`Sır kontrolü: "${ad}" sayfasında bu çalıştırmanın sırlarından biri var; çekilmedi.`);
}

async function tasmaKontrolu(sayfa, ad, gorunum) {
  const tasma = await sayfa.evaluate(() => document.documentElement.scrollWidth - window.innerWidth);
  if (tasma > 0) sorunlar.push(`Yatay taşma (${tasma}px): ${ad} ${gorunum}`);
}

const TEZ_SIRASI = ['giris', 'onay', 'uygulamalarim', 'obis-notlarim', 'obis-token-inceleme', 'yemekhane-menu',
  'tekkapi-ana', 'tekkapi-kilit', 'guvenlik-gecmisi', 'iki-adim-kurulum',
  'staj-stajlarim', 'staj-basvuru-inceleme', 'staj-ozet', 'staj-erisim-reddedildi',
  'intibak-basvurum', 'intibak-ders-eslestirme', 'mezuniyet-durumum', 'mezuniyet-adaylar', 'cap-basvurularim',
  'cap-gelen-basvurular', 'etik-kurul-basvurularim', 'etik-kurul-atanan-dosyalar', 'bolum-kurul-toplantilar',
  'bolum-kurul-oylama', 'lisans-projeleri-asamalarim', 'lisans-projeleri-eslestirme',
  'danismanlik-gorusme-talebi', 'danismanlik-ogrencilerim', 'iskur-devam-durumum', 'iskur-takip',
  'mudek-program-ciktilari', 'mudek-veri-girisi', 'sinav-analizi-derslerim', 'sinav-analizi-bolum-geneli',
  'uygulamalarim-gruplu-baskan', 'uygulamalarim-ogrenci', 'staj-uygulamalarim-baglantisi', 'obis-uygulamalarim-baglantisi',
  'obis-ana', 'obis-transkript', 'obis-dar-ekran', 'staj-defterim', 'staj-defterim-dar-ekran', 'hesabim',
  'kurumsal-danismanlik-ogrenci-listesi', 'kurumsal-danisman-atama', 'kurumsal-bolum-kurul-uyeleri',
  'kurumsal-mezuniyet-adaylar', 'yonetim-liste', 'yonetim-kaldirma-onayi', 'yonetim-sartlar-liste', 'yonetim-erisim-liste'];

// Dar ekran görünümü (390 × 844): d2'ye <ad>-mobil.png, tez görsellerine (varsa) 390 px genişlikte tam sayfa.
async function darEkranCek(sayfa, ad) {
  if (!seciliMi(ad)) return;
  await sayfa.setViewportSize({ width: 390, height: 844 });
  await sayfa.emulateMedia({ colorScheme: 'light' });
  await hazirla(sayfa);
  await sirKontrolu(sayfa, ad);
  await tasmaKontrolu(sayfa, ad, 'dar ekran');
  await sayfa.screenshot({ path: path.join(D2, `${ad}-mobil.png`), fullPage: true });
  const sira = TEZ_SIRASI.indexOf(ad);
  if (TEZ && sira >= 0) await sayfa.screenshot({ path: path.join(TEZ, `${String(sira + 1).padStart(2, '0')}-${ad}.png`), fullPage: true });
  await sayfa.setViewportSize({ width: 1280, height: 800 });
  cekilenler.push(ad);
  console.log(`  ✓ ${ad}`);
}

// Sayfanın tamamı veya (oge verilirse) yalnızca o öğe (ör. üst çubuk).
const goruntule = (sayfa, yol, oge) =>
  oge ? sayfa.locator(oge).first().screenshot({ path: yol }) : sayfa.screenshot({ path: yol, fullPage: true });

async function cek(sayfa, ad, { mobil = true, oge = null, yalnizTez = false } = {}) {
  if (!seciliMi(ad)) return;
  await hazirla(sayfa);
  await sirKontrolu(sayfa, ad);
  const dosya = (son) => path.join(D2, `${ad}-${son}.png`);
  if (yalnizTez) {
    if (!TEZ) return;
    await sayfa.setViewportSize({ width: 1440, height: 900 });
    await sayfa.emulateMedia({ colorScheme: 'light' });
    await hazirla(sayfa);
    await tasmaKontrolu(sayfa, ad, 'tez');
    await goruntule(sayfa, path.join(TEZ, `${String(TEZ_SIRASI.indexOf(ad) + 1).padStart(2, '0')}-${ad}.png`), oge);
    await sayfa.setViewportSize({ width: 1280, height: 800 });
    cekilenler.push(ad);
    console.log(`  ✓ ${ad}`);
    return;
  }

  await sayfa.setViewportSize({ width: 1280, height: 800 });
  await sayfa.emulateMedia({ colorScheme: 'light' });
  await hazirla(sayfa);
  await tasmaKontrolu(sayfa, ad, 'açık');
  await goruntule(sayfa, dosya('acik'), oge);

  await sayfa.emulateMedia({ colorScheme: 'dark' });
  await hazirla(sayfa);
  await goruntule(sayfa, dosya('koyu'), oge);
  await sayfa.emulateMedia({ colorScheme: 'light' });

  if (mobil) {
    await sayfa.setViewportSize({ width: 390, height: 844 });
    await hazirla(sayfa);
    await tasmaKontrolu(sayfa, ad, 'mobil');
    await goruntule(sayfa, dosya('mobil'), oge);
  }

  const sira = TEZ_SIRASI.indexOf(ad);
  if (TEZ && sira >= 0) {
    await sayfa.setViewportSize({ width: 1440, height: 900 });
    await hazirla(sayfa);
    await goruntule(sayfa, path.join(TEZ, `${String(sira + 1).padStart(2, '0')}-${ad}.png`), oge);
  }

  await sayfa.setViewportSize({ width: 1280, height: 800 });
  cekilenler.push(ad);
  console.log(`  ✓ ${ad}`);
}

// QR kod, anahtar ve kurtarma kodları örnek değerlerle (D1'deki gibi). Gerçek değerler sayfadan silinir.
async function ornekDegerler(sayfa) {
  await sayfa.evaluate(() => {
    const qr = document.querySelector('img.qr');
    if (qr) {
      qr.src = 'data:image/svg+xml,' + encodeURIComponent(
        '<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 184 184"><rect width="184" height="184" fill="#fff"/>' +
        '<rect x="12" y="12" width="160" height="160" fill="none" stroke="#12263A" stroke-width="2" stroke-dasharray="6 6"/>' +
        '<text x="92" y="98" font-family="sans-serif" font-size="16" text-anchor="middle" fill="#12263A">Örnek QR</text></svg>');
    }
    const anahtar = document.querySelector('#anahtar');
    if (anahtar) anahtar.textContent = 'ABCD EFGH IJKL MNOP QRST UVWX YZ23 4567';
    document.querySelectorAll('a[href^="otpauth:"]').forEach((a) => a.setAttribute('href', '#'));
    document.querySelectorAll('#kurtarma-kodlari code').forEach((c, i) => { c.textContent = 'ORNEK-' + String(i + 1).padStart(5, '0'); });
  });
}

// Giriş sayfasının istek sınırı IP başına dakikada 10 POST'tur (HizSiniri; gevşetilmez). Betik sınıra takılmasın diye son
// 65 saniyedeki giriş sayısı 8'e ulaştıysa en eski girişin 65 sn dolmasını bekler.
const girisZamanlari = [];
async function girisHiziniAyarla() {
  const simdi = () => Date.now();
  while (girisZamanlari.length && simdi() - girisZamanlari[0] > 65000) girisZamanlari.shift();
  if (girisZamanlari.length >= 8) {
    await bekle(65000 - (simdi() - girisZamanlari[0]) + 500);
    while (girisZamanlari.length && simdi() - girisZamanlari[0] > 65000) girisZamanlari.shift();
  }
  girisZamanlari.push(simdi());
}

async function girisYap(sayfa, kullaniciAdi, sifre) {
  await girisHiziniAyarla();
  await sayfa.fill('#Input_KullaniciAdi', kullaniciAdi);
  await sayfa.fill('#Input_Sifre', sifre);
  await Promise.all([sayfa.waitForLoadState('load'), sayfa.click('form button[type=submit]')]);
}

async function izinVer(sayfa) {
  await sayfa.waitForSelector('button[name=karar][value=kabul]');
  await Promise.all([sayfa.waitForNavigation(), sayfa.click('button[name=karar][value=kabul]')]);
}

// Adres verilen önekle başlayana (veya düzenli ifadeye uyana) kadar bekler; olmazsa hatada gerçek adresi ve sayfa
// başlığını gösterir (teşhis için).
async function adresiBekle(sayfa, onek, ms = 30000) {
  const uyuyor = () => (onek instanceof RegExp ? onek.test(sayfa.url()) : sayfa.url().startsWith(onek));
  const bitis = Date.now() + ms;
  while (Date.now() < bitis) {
    if (uyuyor()) {
      await sayfa.waitForLoadState('load');
      return;
    }
    await bekle(200);
  }
  const baslik = await sayfa.title().catch(() => '');
  throw new Error(`Beklenen adres ${onek}, gelinen ${sayfa.url().split('?')[0]} ("${baslik}")`);
}

async function git(sayfa, adres) {
  const yanit = await sayfa.goto(adres, { waitUntil: 'load' });
  return yanit;
}

async function yeniBaglam(tarayici) {
  const baglam = await tarayici.newContext({
    viewport: { width: 1280, height: 800 }, locale: 'tr-TR', timezoneId: 'Europe/Istanbul', reducedMotion: 'reduce',
    colorScheme: 'light',
  });
  const sayfa = await baglam.newPage();
  // Kasıtlı açılan 403 (Tek Kapı erişim izni yok) ve 429 (istek sınırı) sayfalarının durum kodu iletisi hata sayılmaz.
  sayfa.on('console', (m) => {
    if (m.type() === 'error' && !/status of (403|429)/.test(m.text())) sorunlar.push(`Konsol hatası (${sayfa.url()}): ${m.text()}`);
  });
  sayfa.on('pageerror', (h) => sorunlar.push(`Betik hatası (${sayfa.url()}): ${h.message}`));
  return { baglam, sayfa };
}

// Uygulamaya Tek Şifre ile girer: kimlik sunucusunda oturum yoksa giriş formu, ilk kez giriliyorsa onay ekranı gelir.
async function uygulamayaGir(sayfa, adres, kullaniciAdi, sifre) {
  await git(sayfa, adres + '/Giris');
  if (await sayfa.$('#Input_KullaniciAdi')) await girisYap(sayfa, kullaniciAdi, sifre);
  if (await sayfa.$('button[name=karar][value=kabul]')) await izinVer(sayfa);
  await adresiBekle(sayfa, new RegExp(`^${adres}/$`));
}

// İntibak, Mezuniyet ve ÇAP-Yandal (temsili, örnek veri): öğrenci (203011002), komisyon üyesi ve koordinatör.
async function otomasyonCekimleri(tarayici) {
  const gruplar = ['intibak', 'mezuniyet', 'cap'].filter((g) => SECILI.includes(g));
  if (gruplar.length === 0) return;
  console.log('İntibak, Mezuniyet ve ÇAP-Yandal otomasyonları (temsili, örnek veri)');

  const ogrenci = await yeniBaglam(tarayici);
  if (gruplar.includes('intibak')) {
    await uygulamayaGir(ogrenci.sayfa, INTIBAK, '203011002', SIFRELER.ogrenci2);
    await cek(ogrenci.sayfa, 'intibak-ana');
    await git(ogrenci.sayfa, INTIBAK + '/Ogrenci/Basvurum');
    await cek(ogrenci.sayfa, 'intibak-basvurum');
    await git(ogrenci.sayfa, INTIBAK + '/Ogrenci/Basvuru');
    await cek(ogrenci.sayfa, 'intibak-basvuru');
  }
  if (gruplar.includes('mezuniyet')) {
    await uygulamayaGir(ogrenci.sayfa, MEZUNIYET, '203011002', SIFRELER.ogrenci2);
    await git(ogrenci.sayfa, MEZUNIYET + '/Ogrenci/Durumum');
    await cek(ogrenci.sayfa, 'mezuniyet-durumum');
    await git(ogrenci.sayfa, MEZUNIYET + '/Ogrenci/Basvuru');
    await cek(ogrenci.sayfa, 'mezuniyet-basvuru');
    await git(ogrenci.sayfa, MEZUNIYET + '/Ogrenci/IlisikKesme');
    await cek(ogrenci.sayfa, 'mezuniyet-ilisik-kesme');
  }
  if (gruplar.includes('cap')) {
    await uygulamayaGir(ogrenci.sayfa, CAP, '203011002', SIFRELER.ogrenci2);
    await git(ogrenci.sayfa, CAP + '/Ogrenci/Basvurularim');
    await cek(ogrenci.sayfa, 'cap-basvurularim');
    await git(ogrenci.sayfa, CAP + '/Ogrenci/Basvuru');
    await cek(ogrenci.sayfa, 'cap-basvuru');
    await git(ogrenci.sayfa, CAP + '/Koordinator/GelenBasvurular');
    await adresiBekle(ogrenci.sayfa, /ErisimReddedildi/);
    await cek(ogrenci.sayfa, 'cap-erisim-reddedildi');
  }
  await ogrenci.baglam.close();

  if (gruplar.includes('intibak') || gruplar.includes('mezuniyet')) {
    const komisyon = await yeniBaglam(tarayici);
    if (gruplar.includes('intibak')) {
      await uygulamayaGir(komisyon.sayfa, INTIBAK, 'komisyon.test', SIFRELER.komisyon);
      await git(komisyon.sayfa, INTIBAK + '/Komisyon/BekleyenBasvurular');
      await cek(komisyon.sayfa, 'intibak-bekleyen-basvurular');
      await git(komisyon.sayfa, INTIBAK + '/Komisyon/DersEslestirme?id=I26-02');
      await cek(komisyon.sayfa, 'intibak-ders-eslestirme');
    }
    if (gruplar.includes('mezuniyet')) {
      await uygulamayaGir(komisyon.sayfa, MEZUNIYET, 'komisyon.test', SIFRELER.komisyon);
      await git(komisyon.sayfa, MEZUNIYET + '/Komisyon/Adaylar');
      await cek(komisyon.sayfa, 'mezuniyet-adaylar');
      // Temsili işlem: Onayla gerçek bir POST yapar, veri değişmez, mesaj gösterilir.
      await Promise.all([komisyon.sayfa.waitForNavigation(), komisyon.sayfa.click('form[action*="handler=Onayla"] button')]);
      await komisyon.sayfa.waitForSelector('.bant-uygulama[role=status]');
      await cek(komisyon.sayfa, 'mezuniyet-temsili-islem', { mobil: false });
    }
    await komisyon.baglam.close();
  }

  if (gruplar.includes('cap')) {
    const koordinator = await yeniBaglam(tarayici);
    await uygulamayaGir(koordinator.sayfa, CAP, 'koordinator.test', SIFRELER.koordinator);
    await git(koordinator.sayfa, CAP + '/Koordinator/GelenBasvurular');
    await cek(koordinator.sayfa, 'cap-gelen-basvurular');
    await git(koordinator.sayfa, CAP + '/Koordinator/OgrenciTakibi');
    await cek(koordinator.sayfa, 'cap-ogrenci-takibi');
    await koordinator.baglam.close();
  }
}

// Etik Kurul, Bölüm Kurul Karar ve Lisans Projeleri (temsili, örnek veri): akademisyen (hoca.test), kurul üyesi
// (etik.test), bölüm başkanı (baskan.test), bölüm kurulu üyesi (komisyon.test) ve öğrenci (203011002).
async function kurulVeProjeCekimleri(tarayici) {
  const gruplar = ['etik-kurul', 'bolum-kurul', 'lisans-projeleri'].filter((g) => SECILI.includes(g));
  if (gruplar.length === 0) return;
  console.log('Etik Kurul, Bölüm Kurul Karar ve Lisans Projeleri otomasyonları (temsili, örnek veri)');

  if (gruplar.includes('etik-kurul') || gruplar.includes('lisans-projeleri')) {
    const hoca = await yeniBaglam(tarayici);
    if (gruplar.includes('etik-kurul')) {
      await uygulamayaGir(hoca.sayfa, ETIK_KURUL, 'hoca.test', SIFRELER.akademisyen);
      await cek(hoca.sayfa, 'etik-kurul-ana');
      await git(hoca.sayfa, ETIK_KURUL + '/Akademisyen/Basvurularim');
      await cek(hoca.sayfa, 'etik-kurul-basvurularim');
      await git(hoca.sayfa, ETIK_KURUL + '/Akademisyen/Basvuru');
      await cek(hoca.sayfa, 'etik-kurul-basvuru');
    }
    if (gruplar.includes('lisans-projeleri')) {
      await uygulamayaGir(hoca.sayfa, LISANS_PROJELERI, 'hoca.test', SIFRELER.akademisyen);
      await git(hoca.sayfa, LISANS_PROJELERI + '/Akademisyen/Degerlendirme');
      await cek(hoca.sayfa, 'lisans-projeleri-degerlendirme');
    }
    await hoca.baglam.close();
  }

  if (gruplar.includes('etik-kurul')) {
    const uye = await yeniBaglam(tarayici);
    await uygulamayaGir(uye.sayfa, ETIK_KURUL, 'etik.test', SIFRELER.etik);
    await git(uye.sayfa, ETIK_KURUL + '/Kurul/AtananDosyalar');
    await cek(uye.sayfa, 'etik-kurul-atanan-dosyalar');
    await git(uye.sayfa, ETIK_KURUL + '/Kurul/Gorus');
    await cek(uye.sayfa, 'etik-kurul-gorus');
    await uye.baglam.close();
  }

  const baskan = await yeniBaglam(tarayici);
  if (gruplar.includes('etik-kurul')) {
    await uygulamayaGir(baskan.sayfa, ETIK_KURUL, 'baskan.test', SIFRELER.baskan);
    await git(baskan.sayfa, ETIK_KURUL + '/Baskan/KararListesi');
    await cek(baskan.sayfa, 'etik-kurul-karar-listesi');
  }
  if (gruplar.includes('bolum-kurul')) {
    await uygulamayaGir(baskan.sayfa, BOLUM_KURUL, 'baskan.test', SIFRELER.baskan);
    await git(baskan.sayfa, BOLUM_KURUL + '/Baskan/Toplantilar');
    await cek(baskan.sayfa, 'bolum-kurul-toplantilar');
  }
  if (gruplar.includes('lisans-projeleri')) {
    await uygulamayaGir(baskan.sayfa, LISANS_PROJELERI, 'baskan.test', SIFRELER.baskan);
    await git(baskan.sayfa, LISANS_PROJELERI + '/Baskan/Eslestirme');
    await cek(baskan.sayfa, 'lisans-projeleri-eslestirme');
  }
  await baskan.baglam.close();

  if (gruplar.includes('bolum-kurul')) {
    const kurul = await yeniBaglam(tarayici);
    await uygulamayaGir(kurul.sayfa, BOLUM_KURUL, 'komisyon.test', SIFRELER.komisyon);
    await git(kurul.sayfa, BOLUM_KURUL + '/Uye/Gundem');
    await cek(kurul.sayfa, 'bolum-kurul-gundem');
    await git(kurul.sayfa, BOLUM_KURUL + '/Uye/Oylama');
    await cek(kurul.sayfa, 'bolum-kurul-oylama');
    // Temsili işlem: Kabul gerçek bir POST yapar, oy kaydedilmez, mesaj gösterilir.
    await Promise.all([kurul.sayfa.waitForNavigation(), kurul.sayfa.click('form[action*="handler=Kabul"] button')]);
    await kurul.sayfa.waitForSelector('.bant-uygulama[role=status]');
    await cek(kurul.sayfa, 'bolum-kurul-temsili-islem', { mobil: false });
    await kurul.baglam.close();
  }

  if (gruplar.includes('lisans-projeleri')) {
    const ogrenci = await yeniBaglam(tarayici);
    await uygulamayaGir(ogrenci.sayfa, LISANS_PROJELERI, '203011002', SIFRELER.ogrenci2);
    await git(ogrenci.sayfa, LISANS_PROJELERI + '/Ogrenci/KonuSecimi');
    await cek(ogrenci.sayfa, 'lisans-projeleri-konu-secimi');
    await git(ogrenci.sayfa, LISANS_PROJELERI + '/Ogrenci/Asamalarim');
    await cek(ogrenci.sayfa, 'lisans-projeleri-asamalarim');
    await ogrenci.baglam.close();
  }
}

// Öğrenci Danışmanlık, İŞKUR, MÜDEK ve Sınav Başarısı Analizi (temsili, örnek veri): öğrenciler (203011001,
// 203011002), akademisyen ve danışman (hoca.test), bölüm başkanı (baskan.test), İŞKUR sorumlusu (iskur.test) ve
// MÜDEK komisyonu üyesi (mudek.test). Sınav Analizi yalnızca toplu sonuç gösterir.
async function kalanOtomasyonCekimleri(tarayici) {
  const gruplar = ['danismanlik', 'iskur', 'mudek', 'sinav-analizi'].filter((g) => SECILI.includes(g));
  if (gruplar.length === 0) return;
  console.log('Öğrenci Danışmanlık, İŞKUR, MÜDEK ve Sınav Başarısı Analizi otomasyonları (temsili, örnek veri)');

  if (gruplar.includes('danismanlik')) {
    const ogrenci = await yeniBaglam(tarayici);
    await uygulamayaGir(ogrenci.sayfa, DANISMANLIK, '203011002', SIFRELER.ogrenci2);
    await cek(ogrenci.sayfa, 'danismanlik-ana');
    await git(ogrenci.sayfa, DANISMANLIK + '/Ogrenci/Danismanim');
    await cek(ogrenci.sayfa, 'danismanlik-danismanim');
    await git(ogrenci.sayfa, DANISMANLIK + '/Ogrenci/GorusmeTalebi');
    await cek(ogrenci.sayfa, 'danismanlik-gorusme-talebi');
    await ogrenci.baglam.close();
  }

  if (gruplar.includes('danismanlik') || gruplar.includes('mudek') || gruplar.includes('sinav-analizi')) {
    const hoca = await yeniBaglam(tarayici);
    if (gruplar.includes('danismanlik')) {
      await uygulamayaGir(hoca.sayfa, DANISMANLIK, 'hoca.test', SIFRELER.akademisyen);
      await git(hoca.sayfa, DANISMANLIK + '/Danisman/Ogrencilerim');
      await cek(hoca.sayfa, 'danismanlik-ogrencilerim');
      await git(hoca.sayfa, DANISMANLIK + '/Danisman/GorusmeNotlari');
      await cek(hoca.sayfa, 'danismanlik-gorusme-notlari');
    }
    if (gruplar.includes('mudek')) {
      await uygulamayaGir(hoca.sayfa, MUDEK, 'hoca.test', SIFRELER.akademisyen);
      await git(hoca.sayfa, MUDEK + '/Akademisyen/VeriGirisi');
      await cek(hoca.sayfa, 'mudek-veri-girisi');
    }
    if (gruplar.includes('sinav-analizi')) {
      await uygulamayaGir(hoca.sayfa, SINAV_ANALIZI, 'hoca.test', SIFRELER.akademisyen);
      await git(hoca.sayfa, SINAV_ANALIZI + '/Akademisyen/Derslerim');
      await cek(hoca.sayfa, 'sinav-analizi-derslerim');
    }
    await hoca.baglam.close();
  }

  if (gruplar.includes('danismanlik') || gruplar.includes('sinav-analizi')) {
    const baskan = await yeniBaglam(tarayici);
    if (gruplar.includes('danismanlik')) {
      await uygulamayaGir(baskan.sayfa, DANISMANLIK, 'baskan.test', SIFRELER.baskan);
      await git(baskan.sayfa, DANISMANLIK + '/Baskan/DanismanAtama');
      await cek(baskan.sayfa, 'danismanlik-danisman-atama');
    }
    if (gruplar.includes('sinav-analizi')) {
      await uygulamayaGir(baskan.sayfa, SINAV_ANALIZI, 'baskan.test', SIFRELER.baskan);
      await git(baskan.sayfa, SINAV_ANALIZI + '/Baskan/BolumGeneli');
      await cek(baskan.sayfa, 'sinav-analizi-bolum-geneli');
    }
    await baskan.baglam.close();
  }

  if (gruplar.includes('iskur')) {
    const ogrenci = await yeniBaglam(tarayici);
    // 203011001'in 2FA'sı tam çalıştırmada bu noktada açıktır (ikinci adım ister); 203011002'nin de İŞKUR kayıtları var.
    await uygulamayaGir(ogrenci.sayfa, ISKUR, '203011002', SIFRELER.ogrenci2);
    await git(ogrenci.sayfa, ISKUR + '/Ogrenci/DevamDurumum');
    await cek(ogrenci.sayfa, 'iskur-devam-durumum');
    await ogrenci.baglam.close();

    const sorumlu = await yeniBaglam(tarayici);
    await uygulamayaGir(sorumlu.sayfa, ISKUR, 'iskur.test', SIFRELER.iskur);
    await cek(sorumlu.sayfa, 'iskur-ana');
    await git(sorumlu.sayfa, ISKUR + '/Sorumlu/DevamGirisi');
    await cek(sorumlu.sayfa, 'iskur-devam-girisi');
    await git(sorumlu.sayfa, ISKUR + '/Sorumlu/Takip');
    await cek(sorumlu.sayfa, 'iskur-takip');
    await sorumlu.baglam.close();
  }

  if (gruplar.includes('mudek') || gruplar.includes('sinav-analizi')) {
    const komisyon = await yeniBaglam(tarayici);
    if (gruplar.includes('mudek')) {
      await uygulamayaGir(komisyon.sayfa, MUDEK, 'mudek.test', SIFRELER.mudek);
      await git(komisyon.sayfa, MUDEK + '/Komisyon/ProgramCiktilari');
      await cek(komisyon.sayfa, 'mudek-program-ciktilari');
      await git(komisyon.sayfa, MUDEK + '/Komisyon/Eksikler');
      await cek(komisyon.sayfa, 'mudek-eksikler');
      await git(komisyon.sayfa, MUDEK + '/Rapor/Donem');
      await cek(komisyon.sayfa, 'mudek-donem-raporu');
    }
    if (gruplar.includes('sinav-analizi')) {
      await uygulamayaGir(komisyon.sayfa, SINAV_ANALIZI, 'mudek.test', SIFRELER.mudek);
      await git(komisyon.sayfa, SINAV_ANALIZI + '/Mudek/CiktiAnalizi');
      await cek(komisyon.sayfa, 'sinav-analizi-cikti-analizi');
    }
    await komisyon.baglam.close();
  }
}

// Uygulamalarım grupları ve alt uygulamalardan Uygulamalarım'a dönüş bağlantısı (R7). 203011001'in 2FA'sı bu çekimden
// sonra (mevcutCekimler) kurulduğu için burada yalnızca şifreyle girer; alt uygulamalara giriş yapılmaz (onay ekranı
// bozulmaz). Bölüm başkanı (baskan.test) Staj ve Demo OBİS'e girer; sır kontrolü her çekimde cek() içinde çalışır.
async function uygulamalarimCekimleri(tarayici) {
  if (!['kimlik', 'obis', 'staj'].some((g) => SECILI.includes(g))) return;
  console.log('Uygulamalarım grupları ve dönüş bağlantısı');
  const ogr = await yeniBaglam(tarayici);
  await git(ogr.sayfa, KIMLIK + '/');
  await girisYap(ogr.sayfa, '203011001', SIFRELER.ogrenci);
  await ogr.sayfa.waitForSelector('.uygulama-grubu');
  await cek(ogr.sayfa, 'uygulamalarim-ogrenci');
  await ogr.baglam.close();

  const { baglam, sayfa } = await yeniBaglam(tarayici);
  await uygulamayaGir(sayfa, STAJ, 'baskan.test', SIFRELER.baskan);
  await sayfa.waitForSelector('.uygulamalarim-baglantisi');
  await cek(sayfa, 'staj-uygulamalarim-baglantisi', { oge: 'header.ust-cubuk' });
  await uygulamayaGir(sayfa, OBIS, 'baskan.test', SIFRELER.baskan);
  await sayfa.waitForSelector('.uygulamalarim-baglantisi');
  await cek(sayfa, 'obis-uygulamalarim-baglantisi', { oge: 'header.ust-cubuk' });
  // Dönüş bağlantısı: aynı sekmede kimlik sunucusunun Uygulamalarım sayfasına (gruplu) gider.
  await Promise.all([sayfa.waitForNavigation(), sayfa.click('.uygulamalarim-baglantisi')]);
  await sayfa.waitForSelector('.uygulama-grubu');
  await cek(sayfa, 'uygulamalarim-gruplu-baskan');
  await baglam.close();
}

// Kurumsal hesap (ekaraca): fakülte test API'sinin kurgusal verisini gösteren ekranlar. Tek oturum, tek doğrulama.
async function kurumsalCekimleri(tarayici) {
  if (!SECILI.includes('kurumsal')) return;
  console.log('Kurumsal hesap (fakülte test API, kurgusal veri)');
  const liste = path.join(KOK, 'TEST_KULLANICILARI.md');
  const satir = fs.existsSync(liste)
    ? fs.readFileSync(liste, 'utf8').split('\n').find((s) => s.startsWith('Kurumsal örnek hesap:')) : null;
  const sifre = satir ? /şifre: `([^`]+)`/.exec(satir)?.[1] : null;
  if (!sifre) throw new Error('Kurumsal örnek şifre TEST_KULLANICILARI.md\'de yok (python start.py --hesaplar).');
  sirlar.push(sifre);

  const k = await yeniBaglam(tarayici);
  await git(k.sayfa, KIMLIK + '/Account/Login');
  await girisYap(k.sayfa, 'ekaraca@selcuk.edu.tr', sifre);
  if (new URL(k.sayfa.url()).pathname === '/Account/Login') throw new Error('Kurumsal giriş yapılamadı; yeniden denenmez.');
  await git(k.sayfa, KIMLIK + '/');
  console.log(`  Uygulamalarım kart sayısı: ${await k.sayfa.locator('.uygulama-simge').count()}`);

  // API verisi görünmüyorsa (kesinti) örnek veri "kurumsal" adıyla görüntülenmez.
  const apiliCek = async (ad) => {
    if (await k.sayfa.$('[data-fakulte-ulasilamiyor]') || !(await k.sayfa.$('[data-kaynak="fakulte"]'))) {
      sorunlar.push(`Fakülte verisi görünmedi, çekilmedi: ${ad}`);
      return;
    }
    await cek(k.sayfa, ad, { yalnizTez: true });
  };
  await uygulamayaGir(k.sayfa, DANISMANLIK, 'ekaraca@selcuk.edu.tr', sifre);
  await git(k.sayfa, DANISMANLIK + '/Danisman/Ogrencilerim');
  await apiliCek('kurumsal-danismanlik-ogrenci-listesi');
  await git(k.sayfa, DANISMANLIK + '/Baskan/DanismanAtama');
  await apiliCek('kurumsal-danisman-atama');
  await uygulamayaGir(k.sayfa, BOLUM_KURUL, 'ekaraca@selcuk.edu.tr', sifre);
  await git(k.sayfa, BOLUM_KURUL + '/Baskan/Toplantilar');
  await apiliCek('kurumsal-bolum-kurul-uyeleri');
  await uygulamayaGir(k.sayfa, MEZUNIYET, 'ekaraca@selcuk.edu.tr', sifre);
  await git(k.sayfa, MEZUNIYET + '/Komisyon/Adaylar');
  await apiliCek('kurumsal-mezuniyet-adaylar');
  await k.baglam.close();
}

// Şart değeri formunu gönderir (gerçek POST, geçici veritabanına yazılır). dogrulamayiKapat: tarayıcının min/max
// denetimi atlanır ki sunucu tarafı doğrulama hatası görülebilsin.
async function sartKaydet(sayfa, uygulama, anahtar, deger, dogrulamayiKapat = false) {
  const form = sayfa.locator(`section[data-uygulama="${uygulama}"] li[data-sart="${anahtar}"] form.sart-formu`);
  if (dogrulamayiKapat) await form.evaluate((f) => { f.noValidate = true; });
  await form.locator('input[name=deger]').fill(deger);
  await Promise.all([sayfa.waitForNavigation(), form.locator('button[type=submit]').click()]);
}

// Bölüm yönetimi (kimlik sunucusu, yerel hesaplar): liste, görev ekleme, kaldırma onayı, şart değerleri ve yetkisiz
// kullanıcının 403 ekranı. Görev ekleme ve şart değişikliği gerçek POST'tur; geçici veritabanında kalır.
async function yonetimCekimleri(tarayici) {
  if (!SECILI.includes('yonetim')) return;
  console.log('Bölüm yönetimi');
  const baskan = await yeniBaglam(tarayici);
  await git(baskan.sayfa, KIMLIK + '/Yonetim/Bolum');
  await girisYap(baskan.sayfa, 'baskan.test', SIFRELER.baskan);
  await baskan.sayfa.waitForSelector('.bolum-kisileri');
  await cek(baskan.sayfa, 'yonetim-liste');
  await Promise.all([baskan.sayfa.waitForNavigation(),
    baskan.sayfa.click('.bolum-kisileri > li:has-text("Test Akademisyen") a')]);
  await baskan.sayfa.selectOption('#rol', 'staj_komisyonu');
  await cek(baskan.sayfa, 'yonetim-gorev-ekle');
  await Promise.all([baskan.sayfa.waitForNavigation(), baskan.sayfa.click('.gorev-formu button[type=submit]')]);
  await baskan.sayfa.waitForSelector('.bant[role=status]');
  await Promise.all([baskan.sayfa.waitForNavigation(), baskan.sayfa.click('li[data-gorev="staj_komisyonu"] a')]);
  await baskan.sayfa.waitForSelector('#onay-baslik');
  await cek(baskan.sayfa, 'yonetim-kaldirma-onayi');

  // Şart değerleri: iki değer değiştirilir (Mezuniyet AKTS ve GNO), liste "Bölüm değeri" etiketleriyle çekilir; sonra
  // sınır dışı bir değer gönderilip sunucu doğrulama hatası çekilir.
  await git(baskan.sayfa, KIMLIK + '/Yonetim/Bolum/Sartlar');
  await baskan.sayfa.waitForSelector('.sart-karti');
  await sartKaydet(baskan.sayfa, 'mezuniyet-otomasyonu', 'GerekenAkts', '220');
  await baskan.sayfa.waitForSelector('.bant[role=status]');
  await sartKaydet(baskan.sayfa, 'mezuniyet-otomasyonu', 'GnoAltSiniri', '2.50');
  await baskan.sayfa.waitForSelector('.bant[role=status]');
  await git(baskan.sayfa, KIMLIK + '/Yonetim/Bolum/Sartlar');
  await baskan.sayfa.waitForSelector('section[data-uygulama="mezuniyet-otomasyonu"] li[data-sart="GerekenAkts"] [data-kaynak]');
  await cek(baskan.sayfa, 'yonetim-sartlar-liste');
  await sartKaydet(baskan.sayfa, 'mezuniyet-otomasyonu', 'GerekenAkts', '9999', true);
  await baskan.sayfa.waitForSelector('.bant[role=alert]');
  await cek(baskan.sayfa, 'yonetim-sartlar-hata');

  // Uygulama erişimi: komisyon.test İntibak'a girmiş olur; başkan İntibak için intibak_komisyonu erişimini kapatır
  // (onay adımı, sonra liste), komisyon.test yeniden girmeye çalışınca kısıt yüzünden 403 ekranını görür. En sonda
  // erişim yeniden açılır (geçici veritabanı, sonraki çekimler etkilenmesin).
  const komisyonErisim = await yeniBaglam(tarayici);
  await uygulamayaGir(komisyonErisim.sayfa, INTIBAK, 'komisyon.test', SIFRELER.komisyon);
  const intibakSatiri = 'section[data-uygulama="intibak-otomasyonu"] li[data-rol="intibak_komisyonu"]';
  await git(baskan.sayfa, KIMLIK + '/Yonetim/Bolum/Erisim');
  await baskan.sayfa.waitForSelector('section[data-uygulama="intibak-otomasyonu"]');
  await Promise.all([baskan.sayfa.waitForNavigation(), baskan.sayfa.click(intibakSatiri + ' a:has-text("Kapat")')]);
  await baskan.sayfa.waitForSelector('[data-onay]');
  await cek(baskan.sayfa, 'yonetim-erisim-kapatma-onayi');
  await Promise.all([baskan.sayfa.waitForNavigation(), baskan.sayfa.click('[data-onay] button[type=submit]')]);
  await baskan.sayfa.waitForSelector('.bant[role=status]');
  await baskan.sayfa.waitForSelector(intibakSatiri + '[data-durum="kapali"]');
  await cek(baskan.sayfa, 'yonetim-erisim-liste');
  await git(komisyonErisim.sayfa, INTIBAK + '/Giris');
  await komisyonErisim.sayfa.waitForSelector('[data-bolum-kisiti]');
  await cek(komisyonErisim.sayfa, 'yonetim-erisim-kisiti-403', { mobil: false });
  await komisyonErisim.baglam.close();
  await Promise.all([baskan.sayfa.waitForNavigation(), baskan.sayfa.click(intibakSatiri + ' button[type=submit]')]);
  await baskan.sayfa.waitForSelector('.bant[role=status]');
  await baskan.baglam.close();

  // Otomasyon: aynı bölümün komisyonu Mezuniyet adaylarında bölüm başkanının değerini ve "bölüm değeri" etiketini görür.
  // (Development'ta Mezuniyet Melez moddadır: yerel kullanıcıda örnek veri, şart değerleri kimlik sunucusundan.)
  if (seciliMi('yonetim-sartlar-otomasyon')) {
    const komisyon = await yeniBaglam(tarayici);
    await uygulamayaGir(komisyon.sayfa, MEZUNIYET, 'komisyon.test', SIFRELER.komisyon);
    await git(komisyon.sayfa, MEZUNIYET + '/Komisyon/Adaylar');
    await komisyon.sayfa.waitForSelector('[data-bolum-degeri]', { timeout: 10000 });
    await cek(komisyon.sayfa, 'yonetim-sartlar-otomasyon');
    await komisyon.baglam.close();
  }

  const hoca = await yeniBaglam(tarayici);
  await git(hoca.sayfa, KIMLIK + '/Yonetim/Bolum');
  await girisYap(hoca.sayfa, 'hoca.test', SIFRELER.akademisyen);
  await hoca.sayfa.waitForSelector('.durum-sayfasi');
  await cek(hoca.sayfa, 'yonetim-erisim-reddedildi');
  await hoca.baglam.close();
}

async function cekimler(tarayici) {
  await kurumsalCekimleri(tarayici);
  await uygulamalarimCekimleri(tarayici);
  // Mevcut ekranlar tek akıştır (kimlik sunucusu oturumu, 2FA kurulumu ve Tek Kapı birbirine bağlı); bu gruplardan
  // biri seçilmişse akış baştan sona yürür, seçilmeyen grupların ekranları çekilmez (cek).
  if (ESKI_GRUPLAR.some((g) => SECILI.includes(g))) await mevcutCekimler(tarayici);
  await otomasyonCekimleri(tarayici);
  await kurulVeProjeCekimleri(tarayici);
  await kalanOtomasyonCekimleri(tarayici);
  await yonetimCekimleri(tarayici);
}

async function mevcutCekimler(tarayici) {
  console.log('Kimlik sunucusu');
  const { sayfa } = await yeniBaglam(tarayici);
  await git(sayfa, KIMLIK + '/');
  await sayfa.waitForSelector('#Input_KullaniciAdi');
  await cek(sayfa, 'giris');
  await girisYap(sayfa, '203011001', SIFRELER.ogrenci);
  await sayfa.waitForSelector('.uygulamalar');
  await cek(sayfa, 'uygulamalarim');
  await sayfa.click('[data-menu-dugme]');
  await cek(sayfa, 'hesap-menusu', { mobil: false });
  await sayfa.keyboard.press('Escape');
  await git(sayfa, KIMLIK + '/Account/Hesabim');
  await cek(sayfa, 'hesabim');

  // 2FA kurulumu: anahtar sayfadan okunur (TOTP için), sonra örnek değerle değiştirilir.
  await git(sayfa, KIMLIK + '/Account/IkiAdimDogrulama');
  await Promise.all([sayfa.waitForNavigation(), sayfa.click('form button[type=submit]')]);
  const anahtar = (await sayfa.textContent('#anahtar')).trim();
  sirlar.push(anahtar, anahtar.replace(/\s/g, ''));
  await ornekDegerler(sayfa);
  await cek(sayfa, 'iki-adim-kurulum');
  await sayfa.fill('#Etkinlestirme_Kod', totp(anahtar));
  await Promise.all([sayfa.waitForNavigation(), sayfa.click('form[action*="Etkinlestir"] button[type=submit]')]);
  const kodlar = (await sayfa.$$eval('#kurtarma-kodlari code', (k) => k.map((c) => c.textContent.trim())));
  if (kodlar.length !== 10) throw new Error('Kurtarma kodları okunamadı.');
  sirlar.push(...kodlar);
  await ornekDegerler(sayfa);
  await cek(sayfa, 'kurtarma-kodlari');

  await git(sayfa, KIMLIK + '/Account/GuvenlikGecmisi');
  await cek(sayfa, 'guvenlik-gecmisi');
  await git(sayfa, KIMLIK + '/Account/AccessDenied');
  await cek(sayfa, 'erisim-reddedildi');
  await git(sayfa, KIMLIK + '/Hata');
  await cek(sayfa, 'hata');

  console.log('Demo OBİS');
  await git(sayfa, OBIS + '/');
  await cek(sayfa, 'obis-karsilama');
  await sayfa.click('.tek-sifre-girisi');
  await adresiBekle(sayfa, /localhost:5001\/connect\/authorize/);
  await cek(sayfa, 'onay');
  await izinVer(sayfa);
  await adresiBekle(sayfa, new RegExp(`^${OBIS}/$`));
  await cek(sayfa, 'obis-ana');
  await git(sayfa, OBIS + '/Transkript');
  await sayfa.waitForSelector('.tablo');
  await cek(sayfa, 'obis-transkript');
  await git(sayfa, OBIS + '/');
  await darEkranCek(sayfa, 'obis-dar-ekran');
  await git(sayfa, OBIS + '/Notlarim');
  await sayfa.waitForSelector('.notlar');
  await cek(sayfa, 'obis-notlarim');
  await git(sayfa, OBIS + '/TokenInceleme');
  await sayfa.waitForSelector('.claimler');
  if ((await sayfa.content()).includes('Bu alan için açıklama yok')) sorunlar.push('Token İnceleme: açıklaması olmayan claim var');
  await cek(sayfa, 'obis-token-inceleme');
  await git(sayfa, OBIS + '/Profilim');
  await cek(sayfa, 'obis-profilim');
  await sayfa.click('[data-menu-dugme]');
  await cek(sayfa, 'obis-hesap-menusu', { mobil: false });
  await sayfa.keyboard.press('Escape');
  await git(sayfa, OBIS + '/DersYonetimi');
  await adresiBekle(sayfa, /ErisimReddedildi/);
  await cek(sayfa, 'obis-erisim-reddedildi');
  await git(sayfa, OBIS + '/GirisHatasi?neden=oturum-suresi');
  await cek(sayfa, 'obis-giris-hatasi');
  await git(sayfa, OBIS + '/Cikis');
  await cek(sayfa, 'obis-cikis');

  console.log('Demo Yemekhane');
  await git(sayfa, YEMEKHANE + '/');
  await cek(sayfa, 'yemekhane-karsilama');
  await sayfa.click('.tek-sifre-girisi');
  await izinVer(sayfa);
  // Yemekhane'nin girişi varsayılan olarak Rezervasyonlarım'a döner (Giris.cshtml.cs).
  await adresiBekle(sayfa, `${YEMEKHANE}/Rezervasyonlarim`);
  await git(sayfa, YEMEKHANE + '/');
  await cek(sayfa, 'yemekhane-menu');
  await git(sayfa, YEMEKHANE + '/Rezervasyonlarim');
  await Promise.all([sayfa.waitForNavigation(), sayfa.click('.rezervasyonlar li:nth-child(2) .dugme-uygulama')]);
  await Promise.all([sayfa.waitForNavigation(), sayfa.click('.rezervasyonlar li:nth-child(4) .dugme-uygulama')]);
  await sayfa.waitForSelector('[data-duyur]');
  await cek(sayfa, 'yemekhane-rezervasyonlarim');
  await git(sayfa, YEMEKHANE + '/Profilim');
  await cek(sayfa, 'yemekhane-profilim');

  console.log('Staj Otomasyonu (temsili, örnek veri)');
  await git(sayfa, STAJ + '/Giris');
  await izinVer(sayfa);
  await adresiBekle(sayfa, new RegExp(`^${STAJ}/$`));
  await cek(sayfa, 'staj-ana');
  await git(sayfa, STAJ + '/Ogrenci/Stajlarim');
  await cek(sayfa, 'staj-stajlarim');
  // R11 yerleşimi (gezinti yolu, ikonlu menü, koyu lacivert üst çubuk): tez için masaüstü ve 390 px dar ekran hâli.
  await git(sayfa, STAJ + '/Ogrenci/Defter');
  await cek(sayfa, 'staj-defterim', { mobil: false });
  await darEkranCek(sayfa, 'staj-defterim-dar-ekran');
  await git(sayfa, STAJ + '/Komisyon/BasvuruInceleme');
  await adresiBekle(sayfa, /ErisimReddedildi/);
  await cek(sayfa, 'staj-erisim-reddedildi');

  console.log('Tek Kapı (geçici veri klasörü, SSO modu)');
  // 2FA kurulunca bu oturum iki aşamalı doğrulanmış sayılır (amr mfa); tek-kapi doğrudan onay ister.
  await git(sayfa, TEK_KAPI_ADRES + '/');
  await izinVer(sayfa);
  await sayfa.waitForSelector('#viewSetup:not([hidden])');
  await cek(sayfa, 'tekkapi-kurulum');
  await sayfa.fill('#setupMaster', ANA_SIFRE);
  await sayfa.fill('#setupMaster2', ANA_SIFRE);
  await sayfa.click('#formSetup button[type=submit]');
  await sayfa.waitForSelector('#viewSettings:not([hidden])');
  await cek(sayfa, 'tekkapi-ayarlar');
  await sayfa.fill('#ogrNo', SAHTE.ogrNo);
  await sayfa.fill('#obisPass', SAHTE.obisPass);
  await sayfa.click('#formCreds button[type=submit]');
  await sayfa.waitForSelector('#viewHome:not([hidden]) .sistemler li');
  await cek(sayfa, 'tekkapi-ana-eksik');
  await sayfa.click('#btnSettings');
  await sayfa.waitForSelector('#viewSettings:not([hidden])');
  await sayfa.fill('#ogrMail', SAHTE.ogrMail);
  await sayfa.fill('#mailPass', SAHTE.mailPass);
  await sayfa.click('#formCreds button[type=submit]');
  await sayfa.waitForSelector('#viewHome:not([hidden]) #setupNotice[hidden]', { state: 'attached' });
  await cek(sayfa, 'tekkapi-ana');
  await sayfa.click('#btnLock');
  await sayfa.waitForSelector('#viewLocked:not([hidden])');
  await cek(sayfa, 'tekkapi-kilit');
  await git(sayfa, TEK_KAPI_ADRES + '/auth/callback?error=access_denied');
  await cek(sayfa, 'tekkapi-erisim-yok');

  console.log('Girişin ikinci adımı (2FA), akademisyen ve personel');
  const ikinci = await yeniBaglam(tarayici);
  await git(ikinci.sayfa, KIMLIK + '/');
  await girisYap(ikinci.sayfa, '203011001', SIFRELER.ogrenci);
  await adresiBekle(ikinci.sayfa, /Account\/IkiAdim/);
  await cek(ikinci.sayfa, 'iki-adim-giris');
  await ikinci.sayfa.click('[data-kod-modu]');
  await cek(ikinci.sayfa, 'iki-adim-giris-kurtarma', { mobil: false });
  // "Bu cihazı hatırla" ile gir, çık, yeniden gir: oturum yalnızca şifreyle açılır (amr pwd). Tek Kapı 2FA istediği
  // için kimlik sunucusu ek doğrulama (step-up) gösterir; tamamlanmaz.
  await ikinci.sayfa.click('[data-kod-modu]');
  await ikinci.sayfa.check('#Input_CihaziHatirla');
  await ikinci.sayfa.fill('#Input_Kod', await yeniTotp(anahtar));
  await Promise.all([ikinci.sayfa.waitForNavigation(), ikinci.sayfa.click('form button[type=submit]')]);
  await ikinci.sayfa.waitForSelector('.uygulamalar');
  await git(ikinci.sayfa, KIMLIK + '/connect/logout');
  await Promise.all([ikinci.sayfa.waitForNavigation(), ikinci.sayfa.click('form button[type=submit]')]);
  await git(ikinci.sayfa, KIMLIK + '/');
  await girisYap(ikinci.sayfa, '203011001', SIFRELER.ogrenci);
  await ikinci.sayfa.waitForSelector('.uygulamalar');
  await git(ikinci.sayfa, TEK_KAPI_ADRES + '/');
  await adresiBekle(ikinci.sayfa, /Account\/EkDogrulama/);
  await cek(ikinci.sayfa, 'ek-dogrulama');
  await ikinci.sayfa.click('[data-kod-modu]');
  await cek(ikinci.sayfa, 'ek-dogrulama-kurtarma', { mobil: false });
  await ikinci.baglam.close();

  const hoca = await yeniBaglam(tarayici);
  await git(hoca.sayfa, OBIS + '/Giris');
  await girisYap(hoca.sayfa, 'hoca.test', SIFRELER.akademisyen);
  await izinVer(hoca.sayfa);
  await git(hoca.sayfa, OBIS + '/DersYonetimi');
  await cek(hoca.sayfa, 'obis-ders-yonetimi');
  await hoca.baglam.close();

  const komisyon = await yeniBaglam(tarayici);
  await git(komisyon.sayfa, STAJ + '/Giris');
  await girisYap(komisyon.sayfa, 'komisyon.test', SIFRELER.komisyon);
  await izinVer(komisyon.sayfa);
  await adresiBekle(komisyon.sayfa, new RegExp(`^${STAJ}/$`));
  await git(komisyon.sayfa, STAJ + '/Komisyon/BasvuruInceleme');
  await cek(komisyon.sayfa, 'staj-basvuru-inceleme');
  // Temsili işlem: Onayla gerçek bir POST yapar, veri değişmez, mesaj gösterilir.
  await Promise.all([komisyon.sayfa.waitForNavigation(), komisyon.sayfa.click('form[action*="handler=Onayla"] button')]);
  await komisyon.sayfa.waitForSelector('.bant-uygulama[role=status]');
  await cek(komisyon.sayfa, 'staj-temsili-islem', { mobil: false });
  await komisyon.baglam.close();

  const baskan = await yeniBaglam(tarayici);
  await git(baskan.sayfa, STAJ + '/Giris');
  await girisYap(baskan.sayfa, 'baskan.test', SIFRELER.baskan);
  // Onay, uygulamalarimCekimleri'nde (dönüş bağlantısı çekimi) zaten verilmiş olabilir.
  if (await baskan.sayfa.$('button[name=karar][value=kabul]')) await izinVer(baskan.sayfa);
  await adresiBekle(baskan.sayfa, new RegExp(`^${STAJ}/$`));
  await git(baskan.sayfa, STAJ + '/Baskan/Ozet');
  await cek(baskan.sayfa, 'staj-ozet');
  await baskan.baglam.close();

  const personel = await yeniBaglam(tarayici);
  await git(personel.sayfa, YEMEKHANE + '/Giris');
  await girisYap(personel.sayfa, 'personel.test', SIFRELER.personel);
  await izinVer(personel.sayfa);
  await git(personel.sayfa, YEMEKHANE + '/YemekhaneYonetimi');
  await cek(personel.sayfa, 'yemekhane-yonetimi');

  // En sonda: istek sınırı (şifremi unuttum sayfası, var olmayan bir @test.local adresiyle; dakikada 10 POST) →
  // 11. gönderimde 429 sayfası. Yalnızca bu sayfanın sayacı dolar.
  await git(personel.sayfa, KIMLIK + '/Account/SifremiUnuttum');
  for (let i = 0; i < 10; i++) {
    await personel.sayfa.request.post(KIMLIK + '/Account/SifremiUnuttum',
      { form: { 'Input.KullaniciAdiVeyaEposta': 'yok@test.local' }, maxRedirects: 0 });
  }
  await personel.sayfa.fill('#Input_KullaniciAdiVeyaEposta', 'yok@test.local');
  const [cokFazla] = await Promise.all([personel.sayfa.waitForNavigation(), personel.sayfa.click('form button[type=submit]')]);
  if (cokFazla?.status() !== 429) throw new Error('İstek sınırı sayfası (429) gelmedi.');
  await cek(personel.sayfa, 'cok-fazla-istek');
  await personel.baglam.close();
}

// ---------- Ana akış ----------

async function main() {
  for (const port of PORTLAR) {
    if (await portDoluMu(port, '127.0.0.1') || await portDoluMu(port, '::1')) {
      console.error(`${port} portu kullanımda. Çalışan uygulamaları kapatıp tekrar deneyin; bu betik onları kapatmaz.`);
      process.exit(1);
    }
  }
  if (kayittaCalisanVarMi()) {
    console.error('logs/run-all.pids içindeki uygulamalar hâlâ çalışıyor (run-all.ps1 -ArkaPlan). Önce onları kapat '
      + '(scripts/durdur-hepsi.ps1 veya python start.py --durdur); bu betik onları kapatmaz.');
    process.exit(1);
  }

  fs.mkdirSync(D2, { recursive: true });
  if (TEZ) fs.mkdirSync(TEZ, { recursive: true });
  // Yalnızca seçili grupların eski PNG'leri silinir (d2: <ad>-acik.png; tez: NN-<ad>.png).
  for (const f of fs.readdirSync(D2).filter((x) => x.endsWith('.png'))) {
    if (seciliMi(f.replace(/-(acik|koyu|mobil)\.png$/, ''))) fs.rmSync(path.join(D2, f));
  }
  if (TEZ) {
    for (const f of fs.readdirSync(TEZ).filter((x) => x.endsWith('.png'))) {
      if (seciliMi(f.replace(/^\d+-/, '').replace(/\.png$/, ''))) fs.rmSync(path.join(TEZ, f));
    }
  }

  const tekKapiVeri = fs.mkdtempSync(path.join(os.tmpdir(), 'tekkapi-ekran-'));
  if (path.resolve(tekKapiVeri).startsWith(path.join(TEK_KAPI, 'data'))) throw new Error('Geçici veri klasörü gerçek kasanın içinde olamaz.');
  let tekKapi = null;
  let tarayici = null;
  let veritabaniKuruldu = false;
  let uygulamalarBaslatildi = false;
  try {
    console.log('Çözüm derleniyor ve geçici veritabanı kuruluyor...');
    calistir('dotnet', ['build', 'SelcukSSO.sln', '--nologo', '-v', 'q']);
    // dotnet-ef yalnızca sondaki geçici veritabanı silme adımı için.
    calistir('dotnet', ['tool', 'restore']);
    veritabaniKuruldu = true;
    migrationUygula(ORTAM);

    console.log('Uygulamalar başlatılıyor (run-all.ps1 -TarayiciAcma -ArkaPlan; çıktılar logs/<uygulama>.log)...');
    uygulamalarBaslatildi = true;
    calistir('powershell', ['-NoProfile', '-ExecutionPolicy', 'Bypass', '-File', path.join('scripts', 'run-all.ps1'),
      '-TarayiciAcma', '-ArkaPlan'], ORTAM);

    tekKapi = spawn(process.execPath, ['--use-system-ca', 'src/server.js', '--no-browser'], {
      cwd: TEK_KAPI,
      env: { ...process.env, PORTAL_DATA_DIR: tekKapiVeri, HEADLESS: '1', SSO_ISSUER: KIMLIK + '/', SSO_CLIENT_ID: 'tek-kapi' },
      stdio: ['ignore', 'ignore', 'pipe'],
    });
    let tekKapiHatasi = '';
    tekKapi.stderr.on('data', (d) => { tekKapiHatasi += d; });

    tarayici = await chromium.launch();
    // Kimlik sunucusu açılıştaki seed (test kullanıcıları, istemciler) bitince discovery'yi yanıtlar.
    const deneme = await tarayici.newPage();
    let hazir = false;
    for (let i = 0; i < 180 && !hazir; i++) {
      try { hazir = (await deneme.goto(KIMLIK + '/.well-known/openid-configuration'))?.ok() ?? false; } catch { await bekle(500); }
    }
    for (let i = 0; i < 60 && hazir; i++) {
      try { if ((await fetch(TEK_KAPI_ADRES + '/style.css')).ok) break; } catch { await bekle(500); }
    }
    await deneme.close();
    if (!hazir) throw new Error('Kimlik sunucusu hazır olmadı.');
    // Seed'in istemcileri de kaydetmesi için kısa bir pay.
    await bekle(2000);

    await cekimler(tarayici);
    if (tekKapiHatasi.trim()) sorunlar.push('Tek Kapı hata çıktısı: ' + tekKapiHatasi.trim().split('\n')[0]);
  } finally {
    if (tarayici) await tarayici.close();
    if (tekKapi) tekKapi.kill();
    // Yalnızca bu çalıştırmanın run-all.ps1 -ArkaPlan ile başlattığı süreçler (logs/run-all.pids: PID + başlangıç
    // zamanı ve alt süreçleri). Başlangıçta kayıtta çalışan süreç yoktu; kayıt bu çalıştırmada yeniden yazıldı.
    if (uygulamalarBaslatildi && fs.existsSync(PID_DOSYASI)) {
      const durdur = spawnSync('powershell', ['-NoProfile', '-ExecutionPolicy', 'Bypass', '-File',
        path.join('scripts', 'durdur-hepsi.ps1')], { cwd: KOK, encoding: 'utf8' });
      const satirlar = (durdur.stdout || '').split(/\r?\n/);
      const durdurulan = satirlar.filter((s) => s.includes(': durduruldu.')).length;
      console.log(`Uygulamalar durduruldu (${durdurulan} süreç${durdur.status === 0 ? '' : '; durdur-hepsi.ps1 çıkış kodu ' + durdur.status}).`);
      if (durdur.status !== 0) sorunlar.push('Bazı uygulamalar kapatılamadı: ' + satirlar.filter((s) => s.includes('kapatılamadı')).join(' '));
    }
    await bekle(1500);
    const acikPortlar = [];
    for (const port of PORTLAR) {
      if (await portDoluMu(port, '127.0.0.1') || await portDoluMu(port, '::1')) acikPortlar.push(port);
    }
    console.log(acikPortlar.length ? `Dikkat: şu portlar hâlâ dolu: ${acikPortlar.join(', ')}` : 'Bütün portlar boş.');
    if (acikPortlar.length) sorunlar.push(`Bitişte dolu portlar: ${acikPortlar.join(', ')}`);
    if (veritabaniKuruldu) {
      const silme = spawnSync('dotnet', ['ef', 'database', 'drop', '--force', '--no-build', '--project', 'src/Selcuk.Identity'],
        { cwd: KOK, env: ORTAM, stdio: 'ignore' });
      console.log(silme.status === 0 ? `Geçici veritabanı silindi (${VERITABANI}).` : `Geçici veritabanı silinemedi: ${VERITABANI}`);
    }
    fs.rmSync(tekKapiVeri, { recursive: true, force: true });
  }

  console.log(CIKTI
    ? `\n${cekilenler.length} ekran çekildi: ${CIKTI} (docs/ değişmedi)`
    : `\n${cekilenler.length} ekran çekildi: docs/tasarim/d2/, ${cekilenler.filter((a) => TEZ_SIRASI.includes(a)).length} tez görseli: docs/tez-gorselleri/`);
  if (sorunlar.length) {
    console.log('\nDikkat:');
    for (const s of [...new Set(sorunlar)]) console.log('  - ' + s);
  }
}

main().catch((hata) => {
  console.error('\nHATA: ' + hata.message);
  process.exitCode = 1;
});
