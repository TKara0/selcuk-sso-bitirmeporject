// TekSifre kitinin Node paketiyle (@teksifre/client) yazılmış en küçük örnek istemci (Express, "kendi uçlarınız" yapısı:
// kitin node.md ve kayit.md'sindeki yollar). Elle doğrulama içindir; ana çözümün parçası değildir.
//
// Ayarlar kitin varsayılanlarıdır: issuer TEKSIFRE_ISSUER yoksa http://localhost:5000. İstemci kimliği, sır ve adresler
// teksifre-istemci.json'dan okunur (kur.ps1 üretir); sır hiçbir yere yazdırılmaz. kur.ps1 bu dosyayı deponun dışındaki
// kit klasörüne (%LOCALAPPDATA%\selcuk-sso\teksifre\node) kopyalar; örnek oradan, json ve node_modules'un yanından çalışır.
import { randomBytes } from 'node:crypto';
import { readFileSync } from 'node:fs';
import express from 'express';
import { createTekSifreClient, sealValue, unsealValue, LogoutTokenError, TekSifreError } from '@teksifre/client';

const dosya = JSON.parse(readFileSync(new URL('./teksifre-istemci.json', import.meta.url), 'utf8'));
const istemci = dosya.istemci;
const donusAdresi = new URL(istemci.girisDonusAdresleri[0]);
const port = Number(donusAdresi.port);

const teksifre = createTekSifreClient({
  issuer: process.env.TEKSIFRE_ISSUER ?? 'http://localhost:5000',
  clientId: istemci.clientId,
  clientSecret: istemci.sir,
  redirectUri: donusAdresi.href,
  postLogoutRedirectUri: istemci.cikisDonusAdresleri[0],
  roleMap: { AKADEMISYEN: ['AkademikPersonel'], BASKAN: ['BolumBaskani'] },
});

// Bekleyen giriş (state, nonce, PKCE) mühürlü kısa ömürlü çerezde; oturumlar süreç belleğinde (tek süreç örneği).
const muhurSirri = randomBytes(32).toString('base64url');
const oturumlar = new Map();
const OTURUM_CEREZI = 'ornek-node.oturum';
const GIRIS_CEREZI = 'ornek-node.giris';

function cerezler(req) {
  const sonuc = {};
  for (const parca of (req.headers.cookie ?? '').split(';')) {
    const i = parca.indexOf('=');
    if (i > 0) sonuc[parca.slice(0, i).trim()] = decodeURIComponent(parca.slice(i + 1).trim());
  }
  return sonuc;
}

const cerezAyari = { httpOnly: true, sameSite: 'lax', path: '/' };

async function oturumAl(req) {
  const kimlik = cerezler(req)[OTURUM_CEREZI];
  const oturum = kimlik ? oturumlar.get(kimlik) : undefined;
  if (!oturum) return null;
  if (!(await teksifre.isSessionActive({ sid: oturum.user.sid, sub: oturum.user.sub, loginAt: oturum.loginAt }))) {
    oturumlar.delete(kimlik);
    return null;
  }
  return { kimlik, ...oturum };
}

const app = express();
app.disable('x-powered-by');

app.get('/', (_req, res) => res.type('text').send('TekSifre Node örnek istemcisi. Giriş: /api/auth/login?returnTo=%2Fapi%2Fauth%2Fme'));

app.get('/api/auth/login', async (req, res, next) => {
  try {
    const { url, pending } = await teksifre.beginLogin({ returnTo: req.query.returnTo });
    res.cookie(GIRIS_CEREZI, await sealValue(pending, muhurSirri), { ...cerezAyari, maxAge: 600_000 });
    res.redirect(url);
  } catch (hata) {
    next(hata);
  }
});

app.get(donusAdresi.pathname, async (req, res, next) => {
  try {
    const pending = await unsealValue(cerezler(req)[GIRIS_CEREZI], muhurSirri);
    res.clearCookie(GIRIS_CEREZI, cerezAyari);
    const giris = await teksifre.completeLogin(new URL(req.originalUrl, donusAdresi.origin), pending);
    const kimlik = randomBytes(32).toString('base64url');
    oturumlar.set(kimlik, { user: giris.user, idToken: giris.idToken, loginAt: giris.loginAt });
    res.cookie(OTURUM_CEREZI, kimlik, cerezAyari);
    res.redirect(giris.returnTo);
  } catch (hata) {
    if (hata instanceof TekSifreError) return res.status(400).type('text').send(`Giriş tamamlanamadı: ${hata.code}`);
    next(hata);
  }
});

app.get('/api/auth/me', async (req, res) => {
  const oturum = await oturumAl(req);
  if (!oturum) return res.status(401).json({ error: 'oturum yok' });
  res.set('cache-control', 'no-store').json(oturum.user);
});

// Antiforgery belirteci istemez: oturum çerezi SameSite=Lax olduğu için başka siteden gelen POST onu taşımaz.
app.post('/api/auth/logout', async (req, res, next) => {
  try {
    const oturum = await oturumAl(req);
    res.clearCookie(OTURUM_CEREZI, cerezAyari);
    if (!oturum) return res.redirect('/');
    oturumlar.delete(oturum.kimlik);
    res.redirect(await teksifre.buildLogoutUrl({ idToken: oturum.idToken }));
  } catch (hata) {
    next(hata);
  }
});

// Bu adresi tarayıcı değil TekSifre sunucusu çağırır.
app.post('/api/auth/backchannel-logout', express.urlencoded({ extended: false, limit: '16kb' }), async (req, res, next) => {
  try {
    await teksifre.handleBackChannelLogout(req.body?.logout_token);
    res.set('cache-control', 'no-store').status(200).end();
  } catch (hata) {
    if (hata instanceof LogoutTokenError) {
      console.warn(`logout_token reddedildi: ${hata.message}`);
      return res.status(400).json({ error: 'invalid_request' });
    }
    next(hata);
  }
});

app.listen(port, 'localhost', () => console.log(`TekSifre Node örneği: http://localhost:${port}`));
