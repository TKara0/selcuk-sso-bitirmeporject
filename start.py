#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""
Tek Şifre Giriş Sistemi: tek komutla başlatma (Windows; yalnızca Python standart kütüphanesi).

    python start.py                    ön kontroller, hepsini başlat, https://localhost:5001'i aç; Ctrl+C ile kapat
    python start.py --durdur           (başka bir oturumdan) başlatılan her şeyi kapat ve kapandığını doğrula
    python start.py --kurulum          yeni bilgisayarda eksik user-secrets değerlerini üretip yaz ve bekleyen
                                       migration'ları uygula (kimlik sunucusunun --migration-uygula seçeneği; dotnet-ef gerekmez)
    python start.py --kurulum --deneme hiçbir şey yazmadan neyin üretileceğini (yalnızca anahtar adları) göster
                                       ve hangi migration'ların uygulanacağını söyle (hiçbir şey değiştirmez)
    python start.py --sadece staj,obis yalnızca seçili uygulamaları başlat (kimlik sunucusu her zaman başlar)
    python start.py --tarayici-acma    tarayıcıyı açma
    python start.py --hesaplar         yalnızca TEST_KULLANICILARI.md'yi üret (gösterim hesapları; git'e girmez)
    python start.py --teksifre <yol>   kimlik sunucusunu TekSifre uyum modunda, yerel TekSifre'nin yerine
                                       http://localhost:5000'de başlat (yalnızca Development; docs/teksifre-uyumu.md).
                                       <yol> bir teksifre-istemci.json dosyası veya bir klasör (kendisi ve bir alt
                                       düzeyindeki teksifre-istemci.json dosyalarının hepsi); tekrarlanabilir. Varsayılan
                                       olarak yalnızca kimlik sunucusu ve Demo OBİS başlar (--sadece ile eklenir); portu
                                       dosyalardaki bir adresle çakışan uygulamamız başlatılmaz.
    python start.py --oz-test          TekSifre klasör, seçim ve port çakışması kurallarının kendi kendine denemesi

Uygulama listesi burada yinelenmez: scripts/run-all.ps1'den okunur ve uygulamalar `run-all.ps1 -ArkaPlan` ile
başlatılır (çıktı logs/<ad>.log, PID'ler logs/run-all.pids); kapatma `scripts/durdur-hepsi.ps1` iledir. Tek Kapı
başlatılmaz.

Migration: normal başlatmada ön kontrol kimlik sunucusunun `--migration-durumu` seçeneğini çalıştırır (çıkış kodu 0
güncel, 3 bekleyen migration var, 4 veritabanına bağlanılamadı); bekleyen varsa sistem başlatılmaz ve çözüm söylenir.

Sırlar: bu betik yalnızca user-secrets ANAHTAR ADLARINA bakar ve gösterir. Değerler ekrana, loga veya başka bir dosyaya
yazılmaz; --kurulum yeni değerleri yalnızca `dotnet user-secrets set` ile kullanıcının user-secrets deposuna yazar, var
olan hiçbir değeri değiştirmez. Sertifikayı kendiliğinden güvenilir yapmaz (komutu önerir).

Tek istisna TEST_KULLANICILARI.md'dir (her başlatmada ve --hesaplar ile üretilir): yalnızca altı gösterim hesabının
(GOSTERIM_HESAPLARI; kurgusal, yalnızca yerel Development) şifreleri user-secrets'tan bu yerel dosyaya yazılır; konsola
yazılmaz. Dosya git'te yok sayılmıyorsa (`git check-ignore`) yazılmaz. `--teksifre` ile başlatılınca dosyaya yalnızca
TekSifre demo hesaplarının kullanıcı adlarını sayan bir satır eklenir; parolası user-secrets'tadır (TekSifreUyum:DemoParola)
ve hiçbir yere yazılmaz.

Kurumsal hesapla giriş (Development'ta KurumsalHesap:Mod = TestApi): ön kontrol fakülte test API'sine GET /health
atar (ulaşılamazsa yalnızca uyarır). TEST_KULLANICILARI.md'ye kurumsal örnek hesap satırı yazılır; örnek şifre bu
betikte durmaz, API'nin herkese açık belgesinden (GET /openapi.json) okunup yalnızca o dosyaya yazılır. Hiçbir e-posta
veya şifre API'ye gönderilmez.
"""
from __future__ import annotations

import argparse
import base64
import hashlib
import json
import os
import re
import secrets
import socket
import ssl
import subprocess
import sys
import time
import urllib.error
import urllib.request
import webbrowser
from pathlib import Path

KOK = Path(__file__).resolve().parent
RUN_ALL = KOK / "scripts" / "run-all.ps1"
DURDUR = KOK / "scripts" / "durdur-hepsi.ps1"
LOG_KLASORU = KOK / "logs"
PID_DOSYASI = LOG_KLASORU / "run-all.pids"
HESAP_DOSYASI = KOK / "TEST_KULLANICILARI.md"
KIMLIK_ADRESI = "https://localhost:5001"

# TekSifre uyum modunun yerleşik demo hesapları (src/Selcuk.Identity/TekSifre/TekSifreBaslangici.cs YerlesikKullaniciAdlari ile
# aynı; StartPyTutarlilikTests denetler). Parola yalnızca user-secrets'taki TekSifreUyum:DemoParola değeridir.
TEKSIFRE_DEMO_KULLANICILARI = ("yonetici", "231101001", "231101002", "akademik1", "idari1", "baskan1")
TEKSIFRE_DEMO_PAROLA_ANAHTARI = "TekSifreUyum:DemoParola"
# Uyum modunda kimlik sunucusu yerel TekSifre'nin adresindedir (TekSifreAyarlari.VarsayilanAdres; run-all.ps1 aynı).
TEKSIFRE_ADRESI = "http://localhost:5000"
TEKSIFRE_KIMLIK_PORTU = 5000
# Klasör verildiğinde aranan dosya adı (klasörün kendisi ve bir alt düzeyi; TekSifreAyarlari.IstemciDosyaAdi).
TEKSIFRE_DOSYA_ADI = "teksifre-istemci.json"
# Uyum modunda kimlik sunucusunun yanında her zaman başlayan uygulamalarımız (tek oturum denemesi; run-all.ps1 aynı).
TEKSIFRE_VARSAYILAN_UYGULAMALAR = ("obis",)
IDENTITY_PROJESI = "src/Selcuk.Identity"
KIMLIK_SUNUCUSU_AD = "kimlik"

# Test kullanıcıları (src/Selcuk.Identity/Data/BaslangicVerisi.cs TestKullanicilari ile aynı): user-secrets anahtarı,
# kullanıcı adı, roller. Şifreler gösterilmez.
TEST_KULLANICILARI = [
    ("Ogrenci", "203011001", ["ogrenci"]),
    ("Ogrenci2", "203011002", ["ogrenci"]),
    ("Ogrenci3", "203011003", ["ogrenci"]),
    ("Akademisyen", "hoca.test", ["akademisyen", "danisman"]),
    ("Personel", "personel.test", ["personel"]),
    ("BolumBaskani", "baskan.test", ["akademisyen", "bolum_baskani", "bolum_kurulu_uyesi"]),
    ("BolumSekreteri", "sekreter.test", ["personel", "bolum_sekreteri"]),
    ("FakulteSekreteri", "fakultesekreter.test", ["personel", "fakulte_sekreteri"]),
    ("Komisyon", "komisyon.test", ["akademisyen", "intibak_komisyonu", "staj_komisyonu", "mezuniyet_komisyonu", "bolum_kurulu_uyesi"]),
    ("Mudek", "mudek.test", ["akademisyen", "mudek_komisyonu", "bolum_kurulu_uyesi"]),
    ("Etik", "etik.test", ["akademisyen", "etik_kurul_uyesi"]),
    ("Koordinator", "koordinator.test", ["akademisyen", "cap_yandal_koordinatoru", "danisman"]),
    ("Iskur", "iskur.test", ["personel", "iskur_sorumlusu"]),
]

# TEST_KULLANICILARI.md'ye yazılan gösterim hesapları (yalnızca bunlar; BaslangicVerisi.GosterimHesaplari ile aynı):
# user-secrets anahtarı -> (kategori, görünen ad). Sıra dosyadaki satır sırasıdır; önerilen iki hesap en üsttedir.
GOSTERIM_HESAPLARI = {
    "Ogrenci2": ("Öğrenci", "Test Öğrenci İki"),
    "BolumBaskani": ("Bölüm başkanı", "Test Bölüm Başkanı"),
    "Akademisyen": ("Akademisyen", "Test Akademisyen"),
    "BolumSekreteri": ("Bölüm sekreteri", "Test Bölüm Sekreteri"),
    "FakulteSekreteri": ("Fakülte sekreteri", "Test Fakülte Sekreteri"),
    "Komisyon": ("Komisyon üyesi", "Test Komisyon Üyesi"),
}
ONERILEN_HESAPLAR = ("Ogrenci2", "BolumBaskani")
# Fakülte test API'sinin belgelenmiş tek örnek hesabı (kurgusal). Şifresi burada tutulmaz.
KURUMSAL_ORNEK_EPOSTA = "ekaraca@selcuk.edu.tr"

# Uygulama (run-all.ps1 adı) -> kimlik sunucusundaki istemci anahtarı. Kimlik sunucusunda
# `Istemciler:<anahtar>:ClientSecret`, uygulamada `Kimlik:ClientSecret` aynı değerde olmalıdır.
ISTEMCI_ANAHTARLARI = {
    "obis": "DemoObis",
    "yemekhane": "DemoYemekhane",
    "staj": "StajOtomasyonu",
    "intibak": "IntibakOtomasyonu",
    "mezuniyet": "MezuniyetOtomasyonu",
    "cap-yandal": "CapYandalOtomasyonu",
    "etik-kurul": "EtikKurulOtomasyonu",
    "bolum-kurul": "BolumKurulOtomasyonu",
    "lisans-projeleri": "LisansProjeleriOtomasyonu",
    "danismanlik": "DanismanlikOtomasyonu",
    "iskur": "IskurOtomasyonu",
    "mudek": "MudekOtomasyonu",
    "sinav-analizi": "SinavAnaliziOtomasyonu",
}

# Hangi roller hangi uygulamayı görür (src/Selcuk.Identity/Data/Istemciler.cs izinliRoller). Demo OBİS, Yemekhane ve
# Demo API herkese açıktır (içlerindeki sayfalar rol bazlıdır). Boş liste = herkes.
UYGULAMA_ROLLERI = {
    "obis": [], "yemekhane": [], "demo-api": [],
    "staj": ["ogrenci", "staj_komisyonu", "bolum_sekreteri", "bolum_baskani"],
    "intibak": ["ogrenci", "intibak_komisyonu", "bolum_baskani", "bolum_sekreteri", "fakulte_sekreteri"],
    "mezuniyet": ["ogrenci", "mezuniyet_komisyonu", "bolum_sekreteri", "fakulte_sekreteri"],
    "cap-yandal": ["ogrenci", "cap_yandal_koordinatoru", "bolum_baskani", "bolum_sekreteri"],
    "etik-kurul": ["akademisyen", "etik_kurul_uyesi", "bolum_baskani"],
    "bolum-kurul": ["bolum_baskani", "bolum_kurulu_uyesi", "bolum_sekreteri", "fakulte_sekreteri"],
    "lisans-projeleri": ["ogrenci", "akademisyen", "bolum_baskani"],
    "danismanlik": ["danisman", "ogrenci", "bolum_baskani"],
    "iskur": ["iskur_sorumlusu", "ogrenci"],
    "mudek": ["mudek_komisyonu", "akademisyen", "bolum_baskani", "bolum_sekreteri"],
    "sinav-analizi": ["akademisyen", "bolum_baskani", "mudek_komisyonu"],
}

# Konsolda görünen kısa uygulama adları.
KISA_AD = {
    "obis": "OBİS", "yemekhane": "Yemekhane", "demo-api": "API", "staj": "Staj", "intibak": "İntibak",
    "mezuniyet": "Mezuniyet", "cap-yandal": "ÇAP-Yandal", "etik-kurul": "Etik Kurul", "bolum-kurul": "Bölüm Kurul",
    "lisans-projeleri": "Lisans Projeleri", "danismanlik": "Danışmanlık", "iskur": "İŞKUR", "mudek": "MÜDEK",
    "sinav-analizi": "Sınav Analizi",
}


# ---------------------------------------------------------------------------------------------------------------
# Yardımcılar

def yaz(metin: str = "") -> None:
    print(metin, flush=True)


def tamam(metin: str) -> None:
    yaz(f"  ✓ {metin}")


def eksik(metin: str, ipucu: str | None = None) -> None:
    yaz(f"  ✗ {metin}")
    if ipucu:
        yaz(f"    → {ipucu}")


def uyari(metin: str) -> None:
    yaz(f"  ! {metin}")


def komut_calistir(args: list[str], zaman_asimi: int = 60, girdi: str | None = None,
                   ortam: dict[str, str] | None = None) -> tuple[int, str]:
    """Komutu çalıştırır; çıkış kodu ve (stdout + stderr) döner. Bulunamazsa (127, '')."""
    try:
        sonuc = subprocess.run(args, capture_output=True, text=True, encoding="utf-8", errors="replace",
                               timeout=zaman_asimi, input=girdi, cwd=KOK,
                               env={**os.environ, **ortam} if ortam else None)
    except FileNotFoundError:
        return 127, ""
    except subprocess.TimeoutExpired:
        return 124, ""
    return sonuc.returncode, (sonuc.stdout or "") + (sonuc.stderr or "")


def uygulamalari_oku() -> list[dict]:
    """Uygulama listesini scripts/run-all.ps1'den okur (yeniden yazılmaz)."""
    if not RUN_ALL.exists():
        yaz(f"scripts/run-all.ps1 bulunamadı ({RUN_ALL}).")
        sys.exit(2)
    metin = RUN_ALL.read_text(encoding="utf-8-sig")
    desen = re.compile(r"@\{\s*Ad\s*=\s*'([^']+)';\s*Baslik\s*=\s*'([^']+)';\s*Proje\s*=\s*'([^']+)';\s*Port\s*=\s*(\d+)\s*\}")
    # run-all.ps1'de -TekKapi bloğundaki "tek-kapi" kaydı da aynı biçimde yazılmıştır; Tek Kapı başlatılmaz, listeye girmez.
    uygulamalar = [{"ad": a, "baslik": b, "proje": p, "port": int(port)} for a, b, p, port in desen.findall(metin)
                   if a != "tek-kapi"]
    if not uygulamalar:
        yaz("scripts/run-all.ps1 içinde uygulama listesi okunamadı.")
        sys.exit(2)
    return uygulamalar


def secili_uygulamalar(tum: list[dict], sadece: str | None) -> list[dict]:
    if not sadece:
        return tum
    istenen = [parca.strip().lower() for parca in sadece.split(",") if parca.strip()]
    gecerli = [u["ad"] for u in tum if u["ad"] != KIMLIK_SUNUCUSU_AD]
    gecersiz = [a for a in istenen if a not in gecerli]
    if not istenen or gecersiz:
        yaz(f"Geçersiz uygulama adı: {', '.join(gecersiz) if gecersiz else '(boş)'}")
        yaz(f"Geçerli adlar: {', '.join(gecerli)}")
        sys.exit(2)
    return [u for u in tum if u["ad"] == KIMLIK_SUNUCUSU_AD or u["ad"] in istenen]


# ---------------------------------------------------------------------------------------------------------------
# TekSifre uyum modu: dosya/klasör, başlatma listesi ve port çakışması (saf işlevler; --oz-test dener)

def teksifre_dosyalari(yollar: list[str]) -> list[Path]:
    """Her yol bir dosya veya klasör: klasörün kendisindeki ve bir alt düzeyindeki teksifre-istemci.json dosyaları
    (ad sırasıyla). Bulunamayan yol, dosyasız klasör veya virgül içeren yol ValueError verir."""
    dosyalar: list[Path] = []
    for metin in yollar:
        yol = Path(metin).resolve()
        if "," in str(yol) or '"' in str(yol) or "'" in str(yol):
            raise ValueError(f"TekSifre yolunda virgül veya tırnak olamaz: {yol}")
        if yol.is_file():
            dosyalar.append(yol)
            continue
        if not yol.is_dir():
            raise ValueError(f"TekSifre istemci dosyası veya klasörü bulunamadı: {yol}")
        bulunan = [yol / TEKSIFRE_DOSYA_ADI] if (yol / TEKSIFRE_DOSYA_ADI).is_file() else []
        for alt in sorted((a for a in yol.iterdir() if a.is_dir()), key=lambda a: a.name.lower()):
            if (alt / TEKSIFRE_DOSYA_ADI).is_file():
                bulunan.append(alt / TEKSIFRE_DOSYA_ADI)
        if not bulunan:
            raise ValueError(f"Klasörde {TEKSIFRE_DOSYA_ADI} yok (kendisi ve bir alt düzeyi arandı): {yol}")
        dosyalar.extend(bulunan)
    tekil: list[Path] = []
    for d in dosyalar:
        if d not in tekil:
            tekil.append(d)
    return tekil


def teksifre_portlari(dosyalar: list[Path]) -> dict[int, Path]:
    """Dosyalardaki bütün yerel adreslerin (istemci ve test bölümleri) portları → ilk geçtiği dosya."""
    from urllib.parse import urlsplit

    portlar: dict[int, Path] = {}

    def gez(deger, dosya: Path) -> None:
        if isinstance(deger, dict):
            for v in deger.values():
                gez(v, dosya)
        elif isinstance(deger, list):
            for v in deger:
                gez(v, dosya)
        elif isinstance(deger, str) and deger.startswith(("http://", "https://")):
            try:
                parca = urlsplit(deger)
                port = parca.port or (443 if parca.scheme == "https" else 80)
            except ValueError:
                return
            if parca.hostname in ("localhost", "127.0.0.1", "::1"):
                portlar.setdefault(port, dosya)

    for dosya in dosyalar:
        try:
            gez(json.loads(dosya.read_text(encoding="utf-8-sig")), dosya)
        except (OSError, ValueError) as hata:
            raise ValueError(f"{dosya}: okunamadı ({hata})") from hata
    return portlar


def teksifre_secimi(tum: list[dict], sadece: str | None, portlar: dict[int, Path]) -> tuple[list[dict], list[dict]]:
    """Uyum modunda başlatılacaklar: kimlik sunucusu (port 5000) + Demo OBİS + --sadece ile eklenenler; portu
    dosyalardaki bir adresle çakışan uygulamamız atlanır. (başlatılacaklar, atlananlar) döner."""
    secilen = secili_uygulamalar(tum, sadece) if sadece else [u for u in tum if u["ad"] == KIMLIK_SUNUCUSU_AD]
    adlar = {u["ad"] for u in secilen} | set(TEKSIFRE_VARSAYILAN_UYGULAMALAR)
    liste = [dict(u, port=TEKSIFRE_KIMLIK_PORTU) if u["ad"] == KIMLIK_SUNUCUSU_AD else u
             for u in tum if u["ad"] == KIMLIK_SUNUCUSU_AD or u["ad"] in adlar]
    atlanan = [u for u in liste if u["ad"] != KIMLIK_SUNUCUSU_AD and u["port"] in portlar]
    return [u for u in liste if u not in atlanan], atlanan


def oz_test() -> int:
    """TekSifre klasör, seçim ve çakışma kurallarının kendi kendine denemesi (geçici klasörde; ağ yok)."""
    import tempfile

    tum = [{"ad": "kimlik", "baslik": "", "proje": "", "port": 5001}, {"ad": "obis", "baslik": "", "proje": "", "port": 5101},
           {"ad": "yemekhane", "baslik": "", "proje": "", "port": 5102}, {"ad": "mudek", "baslik": "", "proje": "", "port": 5308},
           {"ad": "intibak", "baslik": "", "proje": "", "port": 5301}]
    with tempfile.TemporaryDirectory() as gecici:
        kok = Path(gecici)
        (kok / "a").mkdir()
        (kok / "b").mkdir()
        (kok / "b" / "derin").mkdir()
        (kok / "a" / TEKSIFRE_DOSYA_ADI).write_text(json.dumps({"istemci": {"girisDonusAdresleri": ["http://localhost:5301/cb"]}}), encoding="utf-8")
        (kok / "b" / "derin" / TEKSIFRE_DOSYA_ADI).write_text("{}", encoding="utf-8")
        (kok / TEKSIFRE_DOSYA_ADI).write_text(json.dumps({"istemci": {"anaSayfa": "http://127.0.0.1:5310"},
                                                          "$schema": "https://ornek.test/sema.json"}), encoding="utf-8")
        dosyalar = teksifre_dosyalari([str(kok)])
        assert dosyalar == [kok.resolve() / TEKSIFRE_DOSYA_ADI, kok.resolve() / "a" / TEKSIFRE_DOSYA_ADI], dosyalar
        assert teksifre_dosyalari([str(kok / "a" / TEKSIFRE_DOSYA_ADI), str(kok / "a")]) == [kok.resolve() / "a" / TEKSIFRE_DOSYA_ADI]
        # b/derin, b'ye göre bir alt düzeydedir (bulunur); kökten iki düzey aşağıdadır (bulunmaz, yukarıda denetlendi).
        assert teksifre_dosyalari([str(kok / "b")]) == [kok.resolve() / "b" / "derin" / TEKSIFRE_DOSYA_ADI]
        (kok / "bos").mkdir()
        for hatali in (str(kok / "bos"), str(kok / "yok")):
            try:
                teksifre_dosyalari([hatali])
                raise AssertionError(f"hata beklenirdi: {hatali}")
            except ValueError:
                pass
        portlar = teksifre_portlari(dosyalar)
        assert set(portlar) == {5301, 5310}, portlar

    varsayilan, atlanan = teksifre_secimi(tum, None, {})
    assert [u["ad"] for u in varsayilan] == ["kimlik", "obis"] and varsayilan[0]["port"] == TEKSIFRE_KIMLIK_PORTU and not atlanan
    secim, atlanan = teksifre_secimi(tum, "mudek,intibak", {5301: Path("x")})
    assert [u["ad"] for u in secim] == ["kimlik", "obis", "mudek"], secim
    assert [u["ad"] for u in atlanan] == ["intibak"], atlanan
    secim, atlanan = teksifre_secimi(tum, None, {5101: Path("x")})
    assert [u["ad"] for u in secim] == ["kimlik"] and [u["ad"] for u in atlanan] == ["obis"]
    yaz("start.py öz testi: TekSifre klasör, seçim ve port çakışması kuralları geçti.")
    return 0


def port_dolu(port: int) -> bool:
    try:
        with socket.create_connection(("localhost", port), timeout=1):
            return True
    except OSError:
        return False


def https_yanit_veriyor(port: int, sema: str = "https") -> bool:
    """https://localhost:<port>/ herhangi bir HTTP durum koduyla cevap veriyor mu (yönlendirme izlenmez, veri gönderilmez).
    Yalnızca localhost'a bağlanıldığı için sertifika doğrulaması bu yoklamada kapalıdır; amaç uygulamanın ayakta olduğunu görmek.
    TekSifre uyum modunda kimlik sunucusu http://localhost:5000'dedir (sema="http")."""
    baglam = ssl.create_default_context()
    baglam.check_hostname = False
    baglam.verify_mode = ssl.CERT_NONE

    class YonlendirmeYok(urllib.request.HTTPRedirectHandler):
        def redirect_request(self, *args, **kwargs):  # noqa: D401
            return None

    acici = urllib.request.build_opener(urllib.request.HTTPSHandler(context=baglam), YonlendirmeYok)
    try:
        acici.open(f"{sema}://localhost:{port}/", timeout=5).close()
        return True
    except urllib.error.HTTPError:
        return True  # 3xx/4xx/5xx de "cevap veriyor" demektir
    except (urllib.error.URLError, OSError, ssl.SSLError):
        return False


def log_sonu(ad: str, satir: int = 12) -> None:
    """logs/<ad>.log'un son satırları. Gizli olabilecek sözcük içeren satırlar gösterilmez."""
    yol = LOG_KLASORU / f"{ad}.log"
    if not yol.exists():
        yaz(f"    (logs/{ad}.log yok)")
        return
    satirlar = yol.read_text(encoding="utf-8", errors="replace").splitlines()[-satir:]
    gizli = re.compile(r"secret|sifre|şifre|password|token|authorization|bearer|cookie|çerez", re.IGNORECASE)
    yaz(f"    --- logs/{ad}.log (son {len(satirlar)} satır) ---")
    for s in satirlar:
        yaz("    " + ("[satır gizlendi]" if gizli.search(s) else s))


# ---------------------------------------------------------------------------------------------------------------
# user-secrets (yalnızca anahtar adları; --kurulum dışında değer okunmaz/saklanmaz)

def secrets_dosyasi(proje: str) -> Path | None:
    for csproj in (KOK / proje).glob("*.csproj"):
        eslesme = re.search(r"<UserSecretsId>([^<]+)</UserSecretsId>", csproj.read_text(encoding="utf-8-sig"))
        if eslesme:
            kok = os.environ.get("APPDATA") or str(Path.home())
            return Path(kok) / "Microsoft" / "UserSecrets" / eslesme.group(1).strip() / "secrets.json"
    return None


def _duzlestir(veri: dict, onek: str = ""):
    for anahtar, deger in veri.items():
        ad = f"{onek}:{anahtar}" if onek else anahtar
        if isinstance(deger, dict):
            yield from _duzlestir(deger, ad)
        else:
            yield ad, deger


def secrets_oku(proje: str) -> dict[str, str]:
    """Projenin user-secrets'ı (anahtar -> değer). Değerler yalnızca bellekte kalır, hiçbir yere yazdırılmaz."""
    yol = secrets_dosyasi(proje)
    if yol is None or not yol.exists():
        return {}
    try:
        return dict(_duzlestir(json.loads(yol.read_text(encoding="utf-8-sig") or "{}")))
    except (OSError, json.JSONDecodeError):
        return {}


def secrets_anahtarlari(proje: str) -> set[str]:
    return set(secrets_oku(proje).keys())


def gerekli_anahtarlar(uygulamalar: list[dict]) -> dict[str, list[str]]:
    """Proje -> gerekli user-secrets anahtar adları. Kimlik sunucusu her açılışta bütün istemcileri ve test
    kullanıcılarını kaydeder, bu yüzden onun anahtarları her zaman gereklidir."""
    gerekli = {IDENTITY_PROJESI: [f"TestKullanicilari:{a}:Sifre" for a, _, _ in TEST_KULLANICILARI]
               + [f"Istemciler:{k}:ClientSecret" for k in ISTEMCI_ANAHTARLARI.values()]}
    for u in uygulamalar:
        if u["ad"] in ISTEMCI_ANAHTARLARI:
            gerekli[u["proje"]] = ["Kimlik:ClientSecret"]
    return gerekli


# ---------------------------------------------------------------------------------------------------------------
# Ön kontroller

def veritabani_kontrol() -> tuple[bool, str]:
    """SelcukSSO veritabanı LocalDB'de var mı (appsettings.json'daki bağlantı dizesinden)."""
    baglanti = os.environ.get("ConnectionStrings__SelcukSSO")  # kimlik sunucusunun da okuduğu geçersiz kılma (geçici veritabanı)
    if not baglanti:
        try:
            ayar = json.loads((KOK / IDENTITY_PROJESI / "appsettings.json").read_text(encoding="utf-8-sig"))
            baglanti = ayar["ConnectionStrings"]["SelcukSSO"]
        except (OSError, KeyError, json.JSONDecodeError):
            return False, "appsettings.json okunamadı"
    ad = (re.search(r"Database=([^;]+)", baglanti, re.IGNORECASE) or [None, "SelcukSSO"])[1]
    master = re.sub(r"Database=[^;]+", "Database=master", baglanti, flags=re.IGNORECASE)
    betik = ("$c = New-Object System.Data.SqlClient.SqlConnection($env:SELCUK_BAGLANTI); $c.Open(); "
             "$k = $c.CreateCommand(); $k.CommandText = 'SELECT DB_ID(@ad)'; "
             "$null = $k.Parameters.AddWithValue('@ad', $env:SELCUK_VERITABANI); "
             "$r = $k.ExecuteScalar(); $c.Close(); if ($null -eq $r -or $r -is [System.DBNull]) { 'YOK' } else { 'VAR' }")
    kod, cikti = komut_calistir(["powershell", "-NoProfile", "-Command", betik], 90,
                                ortam={"SELCUK_BAGLANTI": master, "SELCUK_VERITABANI": ad})
    if kod != 0:
        return False, ad
    return "VAR" in cikti, ad


MIGRASYON_DURUMU = "--migration-durumu"
MIGRASYON_UYGULA = "--migration-uygula"
MIGRASYON_GUNCEL = 0
MIGRASYON_BEKLIYOR = 3
MIGRASYON_BAGLANTI_YOK = 4
MIGRASYON_ZAMAN_ASIMI = 300


def migration_calistir(secenek: str) -> tuple[int, list[str], str, float]:
    """Kimlik sunucusunu migration seçeneğiyle çalıştırır (web sunucusu açılmaz).

    (çıkış kodu, bekleyen/uygulanan migration adları, çıktının son satırları, süre sn). Bağlantı dizesi çıktıda yoktur."""
    baslangic = time.perf_counter()
    kod, cikti = komut_calistir(["dotnet", "run", "--project", IDENTITY_PROJESI, "--", secenek], MIGRASYON_ZAMAN_ASIMI)
    sure = time.perf_counter() - baslangic
    adlar = [satir.strip()[2:] for satir in cikti.splitlines() if satir.startswith("  - ")]
    son = "\n".join(cikti.strip().splitlines()[-4:])
    return kod, adlar, son, sure


def migration_sonucunu_yaz(kod: int, adlar: list[str], son: str, sure: float, uygulandi: bool = False) -> bool:
    """Migration komutunun sonucunu yazar; sorun yoksa True. Çözüm önerisi her durumda söylenir."""
    if kod == MIGRASYON_GUNCEL:
        if uygulandi and adlar:
            tamam(f"{len(adlar)} migration uygulandı ({sure:.1f} sn): {', '.join(adlar)}")
        else:
            tamam(f"Veritabanı şeması güncel: bekleyen migration yok ({sure:.1f} sn)")
        return True
    if kod == MIGRASYON_BEKLIYOR:
        eksik(f"Veritabanında {len(adlar)} migration uygulanmamış", "python start.py --kurulum   (veya: dotnet run --project src/Selcuk.Identity -- --migration-uygula)")
        for ad in adlar:
            yaz(f"      {ad}")
        return False
    if kod == MIGRASYON_BAGLANTI_YOK:
        eksik("LocalDB'ye bağlanılamadı; migration durumu okunamadı",
              "sqllocaldb start MSSQLLocalDB   (çalışıyor mu: sqllocaldb info MSSQLLocalDB); bağlantı dizesi: ConnectionStrings:SelcukSSO")
        return False
    eksik(f"Migration komutu başarısız (çıkış kodu {kod})", "dotnet build SelcukSSO.sln ile derleme hatası var mı bak; son çıktı aşağıda")
    for satir in son.splitlines():
        yaz(f"      {satir}")
    return False


def kurumsal_api_adresi() -> str | None:
    """Development ayarında KurumsalHesap:Mod = TestApi ise API'nin https adresi; değilse None."""
    ayar: dict = {}
    for ad in ("appsettings.json", "appsettings.Development.json"):
        try:
            ayar.update(json.loads((KOK / IDENTITY_PROJESI / ad).read_text(encoding="utf-8-sig")).get("KurumsalHesap") or {})
        except (OSError, json.JSONDecodeError, AttributeError):
            return None
    adres = str(ayar.get("ApiAdresi") or "").rstrip("/")
    return adres if ayar.get("Mod") == "TestApi" and adres.startswith("https://") else None


def kurumsal_getir(adres: str, yol: str) -> dict | None:
    """Fakülte test API'sinden GET (sertifika doğrulanır, yönlendirme izlenmez); alınamazsa None."""

    class YonlendirmeYok(urllib.request.HTTPRedirectHandler):
        def redirect_request(self, *args, **kwargs):  # noqa: D401
            return None

    try:
        with urllib.request.build_opener(YonlendirmeYok).open(f"{adres}/{yol}", timeout=5) as yanit:
            veri = json.load(yanit)
    except (urllib.error.URLError, OSError, ValueError):
        return None
    return veri if isinstance(veri, dict) else None


def kurumsal_ornek_satiri() -> str | None:
    """TEST_KULLANICILARI.md'deki kurumsal örnek hesap satırı; kurumsal giriş kapalıysa None."""
    adres = kurumsal_api_adresi()
    if adres is None:
        return None
    sifre = None
    try:
        ornekler = kurumsal_getir(adres, "openapi.json")["components"]["schemas"]["HesapDogrulamaIstegi"]["examples"]
        sifre = next(str(o["sifre"]) for o in ornekler if o.get("eposta") == KURUMSAL_ORNEK_EPOSTA)
    except (KeyError, TypeError, AttributeError, StopIteration):
        pass
    son = f"şifre: `{sifre}` (API'nin herkese açık örneği)" if sifre else f"şifre API belgesindeki örnekte: {adres}/docs"
    return f"Kurumsal örnek hesap: {KURUMSAL_ORNEK_EPOSTA} (bölüm başkanı, bölüm kurulu üyesi ve mezuniyet komisyonu üyesi rolleri yerel eşlemeden) · {son}"


def on_kontrol(uygulamalar: list[dict], tek_sifre: list[Path] | None = None) -> bool:
    yaz("Ön kontrol")
    hepsi = True

    surum = sys.version_info
    if surum >= (3, 10):
        tamam(f"Python {surum.major}.{surum.minor}.{surum.micro} (3.10+ gerekli)")
    else:
        eksik(f"Python {surum.major}.{surum.minor} çok eski", "Python 3.10 veya daha yenisini kur: https://www.python.org/downloads/")
        hepsi = False

    kod, cikti = komut_calistir(["dotnet", "--list-sdks"], 30)
    sdk = next((s.split()[0] for s in cikti.splitlines() if s.strip().startswith("10.")), None)
    if kod == 0 and sdk:
        tamam(f".NET SDK {sdk}")
    else:
        eksik(".NET 10 SDK bulunamadı", "winget install --id Microsoft.DotNet.SDK.10 --exact")
        hepsi = False

    kod, cikti = komut_calistir(["sqllocaldb", "info"], 30)
    if kod == 0 and "MSSQLLocalDB" in cikti:
        tamam("SQL Server LocalDB (MSSQLLocalDB)")
        var, ad = veritabani_kontrol()
        if var:
            tamam(f"Veritabanı {ad} mevcut")
            if any(port_dolu(u["port"]) for u in uygulamalar):
                # Çalışan uygulama varken derleme dosyaları kilitli olabilir; port satırı zaten uyarır.
                uyari("Migration durumu atlandı (portlar dolu; önce çalışan uygulamaları kapat)")
            else:
                if not migration_sonucunu_yaz(*migration_calistir(MIGRASYON_DURUMU)):
                    hepsi = False
        else:
            eksik(f"Veritabanı {ad} bulunamadı", "python start.py --kurulum   (veritabanını ve tabloları oluşturur)")
            hepsi = False
    else:
        eksik("SQL Server LocalDB bulunamadı", "README.md > Kurulum bölümündeki LocalDB adımlarını uygula")
        hepsi = False

    kod, cikti = komut_calistir(["dotnet", "dev-certs", "https", "--check", "--trust"], 60)
    if kod == 0:
        tamam("HTTPS geliştirme sertifikası güvenilir")
    else:
        eksik("HTTPS geliştirme sertifikası yok veya güvenilir değil",
              "dotnet dev-certs https --trust   (Windows bir onay penceresi açar; betik bunu kendiliğinden çalıştırmaz)")
        hepsi = False

    eksikler: dict[str, list[str]] = {}
    toplam = 0
    for proje, anahtarlar in gerekli_anahtarlar(uygulamalar).items():
        mevcut = secrets_anahtarlari(proje)
        toplam += len(anahtarlar)
        yok = [a for a in anahtarlar if a not in mevcut]
        if yok:
            eksikler[proje] = yok
    if not eksikler:
        tamam(f"user-secrets anahtarları tam ({toplam} anahtar, {len(gerekli_anahtarlar(uygulamalar))} proje)")
    else:
        eksik_sayi = sum(len(v) for v in eksikler.values())
        eksik(f"user-secrets: {eksik_sayi} anahtar eksik", "python start.py --kurulum   (var olan değerlere dokunmaz)")
        for proje, yok in eksikler.items():
            yaz(f"      {proje}: {', '.join(yok[:4])}{' …' if len(yok) > 4 else ''}")
        hepsi = False

    dolu = [u for u in uygulamalar if port_dolu(u["port"])]
    if not dolu:
        tamam(f"Portlar boş ({len(uygulamalar)} uygulama: {', '.join(str(u['port']) for u in uygulamalar)})")
    else:
        eksik("Şu portlar dolu: " + ", ".join(f"{u['port']} ({u['ad']})" for u in dolu),
              "Çalışan uygulamayı sen kapat (start.py başkasının işlemlerini kapatmaz); start.py ile başlattıysan: python start.py --durdur")
        hepsi = False

    if tek_sifre is not None:
        tamam(f"TekSifre uyum modu: {len(tek_sifre)} istemci dosyası, kimlik sunucusu {TEKSIFRE_ADRESI} (yalnızca Development)")
        for dosya in tek_sifre:
            yaz(f"      {dosya}")
        ortam_anahtari = TEKSIFRE_DEMO_PAROLA_ANAHTARI.replace(":", "__")
        if TEKSIFRE_DEMO_PAROLA_ANAHTARI not in secrets_anahtarlari(IDENTITY_PROJESI) and not os.environ.get(ortam_anahtari):
            uyari(f"user-secrets'ta ve ortamda {TEKSIFRE_DEMO_PAROLA_ANAHTARI} yok; TekSifre demo kullanıcıları oluşturulmaz "
                  f"(dotnet user-secrets set \"{TEKSIFRE_DEMO_PAROLA_ANAHTARI}\" <parola> --project {IDENTITY_PROJESI}; "
                  "kitin test aracının varsayılan argümanları için kitin arac/README.md'sindeki demo parolası)")

    # Yalnızca bilgi: API'ye ulaşılamazsa kurumsal giriş çalışmaz ama başlatma durmaz (yerel hesaplar etkilenmez).
    adres = kurumsal_api_adresi()
    if adres is not None:
        if (kurumsal_getir(adres, "health") or {}).get("durum") == "calisiyor":
            tamam(f"Fakülte test API'si ({adres})")
        else:
            uyari(f"Fakülte test API'si yanıt vermiyor ({adres}); kurumsal hesapla giriş çalışmaz, yerel hesaplar çalışır")
    yaz()
    return hepsi


# ---------------------------------------------------------------------------------------------------------------
# TEST_KULLANICILARI.md

def hesap_listesi_metni(sirlar: dict[str, str], kurumsal_satiri: str | None = None, tek_sifre: bool = False) -> str:
    """Dosyanın içeriği. Kullanıcı ve roller TEST_KULLANICILARI'ndan, şifreler kimlik sunucusunun user-secrets'ından."""
    kullanicilar = {anahtar: (ad, roller) for anahtar, ad, roller in TEST_KULLANICILARI}
    satirlar = [
        "# Test hesapları",
        "",
        "> **Bu dosya yalnızca bu bilgisayardadır, git'e girmez. Hesaplar kurgusaldır ve yalnızca yerel geliştirme",
        "> ortamı içindir. Paylaşma.**",
        "",
        "★ gösterim için önerilen iki hesap.",
        "",
        "| Kategori | Kullanıcı adı | Görünen ad | Roller | Uygulamalarım'da gördüğü uygulamalar | Şifre |",
        "|---|---|---|---|---|---|",
    ]
    for anahtar, (kategori, gorunen_ad) in GOSTERIM_HESAPLARI.items():
        kullanici, roller = kullanicilar[anahtar]
        # Demo API'nin Uygulamalarım'da kartı yoktur.
        gorulen = [KISA_AD[ad] for ad, izinli in UYGULAMA_ROLLERI.items()
                   if ad != "demo-api" and (not izinli or set(roller) & set(izinli))]
        deger = sirlar.get(f"TestKullanicilari:{anahtar}:Sifre")
        # Tablo hücresi: "|" kaçışlanır.
        sifre = "`" + str(deger).replace("|", "\\|") + "`" if deger else "yok (`python start.py --kurulum`)"
        isaret = "★ " if anahtar in ONERILEN_HESAPLAR else ""
        satirlar.append(f"| {isaret}{kategori} | `{kullanici}` | {gorunen_ad} | {', '.join(roller)} "
                        f"| {', '.join(gorulen)} | {sifre} |")
    if kurumsal_satiri:
        satirlar += ["", kurumsal_satiri]
    if tek_sifre:
        satirlar += ["", "TekSifre demo hesapları: " + ", ".join(f"`{k}`" for k in TEKSIFRE_DEMO_KULLANICILARI)
                     + f"; parola user-secrets'ta (`{TEKSIFRE_DEMO_PAROLA_ANAHTARI}`)."]
    satirlar += [
        "",
        f"**Giriş adresi:** {KIMLIK_ADRESI} (önce `python start.py`).",
        "",
        "## Kullanım",
        "",
        "- Hesap değiştirmek için çıkış yap (bir uygulamadan çıkınca hepsinden çıkılır) veya ayrı bir gizli pencere kullan.",
        "- 5 hatalı denemede hesap 15 dakika kilitlenir.",
        "- Şifreler bu bilgisayarın user-secrets'ındaki `TestKullanicilari:<Anahtar>:Sifre` değerleridir. Kimlik sunucusu",
        "  Development'ta açılırken bu hesapların veritabanındaki şifresi farklıysa o değere eşitler (uygulamadan değiştirdiğin",
        "  şifre bir sonraki açılışta geri döner).",
        "- Bu dosya her `python start.py` çalıştırmasında yeniden üretilir (`python start.py --hesaplar` yalnızca dosyayı",
        "  üretir); elle yaptığın değişiklikler silinir.",
        "",
    ]
    return "\n".join(satirlar)


def hesaplari_yaz(tek_sifre: bool = False) -> bool:
    """TEST_KULLANICILARI.md'yi üretir. Git'in dosyayı yok saydığı doğrulanamazsa yazmaz. Konsola şifre yazılmaz."""
    kod, _ = komut_calistir(["git", "check-ignore", "--quiet", HESAP_DOSYASI.name], 30)
    if kod != 0:
        uyari(f"{HESAP_DOSYASI.name} yazılmadı: git'te yok sayıldığı doğrulanamadı (git check-ignore). "
              f".gitignore'da '{HESAP_DOSYASI.name}' satırı olmalı ve dosya git'e eklenmemiş olmalı.")
        return False
    try:
        metin = hesap_listesi_metni(secrets_oku(IDENTITY_PROJESI), kurumsal_ornek_satiri(), tek_sifre)
        HESAP_DOSYASI.write_text(metin, encoding="utf-8")
    except OSError as hata:
        uyari(f"{HESAP_DOSYASI.name} yazılamadı ({type(hata).__name__}).")
        return False
    yaz(f"Test hesapları: {HESAP_DOSYASI.name}")
    return True


# ---------------------------------------------------------------------------------------------------------------
# --kurulum

def rastgele_sir() -> str:
    """README 'Sırlar': 32 rastgele bayt, base64."""
    return base64.b64encode(secrets.token_bytes(32)).decode("ascii")


def rastgele_sifre() -> str:
    """Test kullanıcı şifresi: 16 karakter, büyük harf + küçük harf + rakam (Identity ilkesi: en az 10, büyük, küçük,
    rakam); karıştırılan karakterler (0/O, 1/l/I) yok."""
    buyuk, kucuk, rakam = "ABCDEFGHJKLMNPQRSTUVWXYZ", "abcdefghijkmnpqrstuvwxyz", "23456789"
    karakterler = ([secrets.choice(buyuk) for _ in range(4)] + [secrets.choice(kucuk) for _ in range(6)]
                   + [secrets.choice(rakam) for _ in range(4)]
                   + [secrets.choice(buyuk + kucuk + rakam) for _ in range(2)])
    secrets.SystemRandom().shuffle(karakterler)
    return "".join(karakterler)


def secrets_ozeti() -> str:
    """Tüm projelerin secrets.json içeriğinin özeti: 'değişmedi' kanıtı için karşılaştırılır, hiçbir yere yazılmaz."""
    h = hashlib.sha256()
    for u in sorted({u["proje"] for u in uygulamalari_oku()}):
        yol = secrets_dosyasi(u)
        h.update(u.encode())
        if yol is not None and yol.exists():
            h.update(yol.read_bytes())
    return h.hexdigest()


def secrets_yaz(proje: str, degerler: dict[str, str]) -> bool:
    """Yeni anahtarları `dotnet user-secrets set` ile (JSON stdin'den; komut satırında değer yok) yazar."""
    kod, _ = komut_calistir(["dotnet", "user-secrets", "set", "--project", proje], 120, girdi=json.dumps(degerler))
    return kod == 0


def kurulum(uygulamalar: list[dict], deneme: bool) -> int:
    yaz("Kurulum: eksik user-secrets değerleri" + (" (DENEME: hiçbir şey yazılmayacak)" if deneme else ""))
    yaz("  Yalnızca anahtar adları gösterilir; değerler ekrana, loga veya dosyaya yazılmaz; var olan değerler değişmez.")
    yaz()
    onceki_ozet = secrets_ozeti()

    kimlik = secrets_oku(IDENTITY_PROJESI)
    uygulama_sirlari = {u["ad"]: secrets_oku(u["proje"]) for u in uygulamalar if u["ad"] in ISTEMCI_ANAHTARLARI}
    yazilacak: dict[str, dict[str, str]] = {}
    uyusmayan: list[str] = []
    mevcut_sayi = 0

    def ekle(proje: str, anahtar: str, deger: str) -> None:
        yazilacak.setdefault(proje, {})[anahtar] = deger

    for anahtar, _, _ in TEST_KULLANICILARI:
        ad = f"TestKullanicilari:{anahtar}:Sifre"
        if ad in kimlik:
            mevcut_sayi += 1
        else:
            ekle(IDENTITY_PROJESI, ad, rastgele_sifre())

    for u in uygulamalar:
        istemci = ISTEMCI_ANAHTARLARI.get(u["ad"])
        if istemci is None:
            continue
        kimlik_anahtari = f"Istemciler:{istemci}:ClientSecret"
        kimlik_degeri = kimlik.get(kimlik_anahtari)
        uygulama_degeri = uygulama_sirlari[u["ad"]].get("Kimlik:ClientSecret")
        if kimlik_degeri and uygulama_degeri:
            mevcut_sayi += 2
            if kimlik_degeri != uygulama_degeri:
                uyusmayan.append(f"{kimlik_anahtari} ≠ {u['proje']} Kimlik:ClientSecret")
        elif kimlik_degeri or uygulama_degeri:
            # Biri var: var olan değer korunur, eksik tarafa aynı değer yazılır.
            mevcut_sayi += 1
            ortak = kimlik_degeri or uygulama_degeri
            if not kimlik_degeri:
                ekle(IDENTITY_PROJESI, kimlik_anahtari, ortak)
            else:
                ekle(u["proje"], "Kimlik:ClientSecret", ortak)
        else:
            ortak = rastgele_sir()
            ekle(IDENTITY_PROJESI, kimlik_anahtari, ortak)
            ekle(u["proje"], "Kimlik:ClientSecret", ortak)

    # Denetim kaydı anahtarı Development'ta zorunlu değildir; README'deki tarifle yoksa üretilir.
    if "Denetim:KullaniciAdiOzetAnahtari" in kimlik:
        mevcut_sayi += 1
    else:
        ekle(IDENTITY_PROJESI, "Denetim:KullaniciAdiOzetAnahtari", rastgele_sir())

    yeni_sayi = sum(len(v) for v in yazilacak.values())
    yaz(f"  Var olan anahtar (değişmeden kalır): {mevcut_sayi}")
    yaz(f"  Yeni yazılacak anahtar: {yeni_sayi}")
    for proje, degerler in yazilacak.items():
        yaz(f"    {proje}: {', '.join(sorted(degerler))}")
    for s in uyusmayan:
        eksik(f"İstemci sırrı uyuşmuyor, DEĞİŞTİRİLMEDİ: {s}",
              "Hangisinin doğru olduğunu sen belirle; bir tarafı elle `dotnet user-secrets set` ile diğerine eşitle")

    basarili = True
    if yeni_sayi and not deneme:
        for proje, degerler in yazilacak.items():
            if secrets_yaz(proje, degerler):
                tamam(f"{proje}: {len(degerler)} anahtar yazıldı")
            else:
                eksik(f"{proje}: yazılamadı", f"dotnet user-secrets list --project {proje} ile durumu gör")
                basarili = False
    elif yeni_sayi:
        yaz("  (deneme: hiçbir şey yazılmadı)")

    sonraki_ozet = secrets_ozeti()
    if deneme:
        if onceki_ozet == sonraki_ozet:
            tamam("Deneme: user-secrets dosyaları aynen kaldı (hiçbir şey yazılmadı)")
        else:
            eksik("Deneme sırasında user-secrets dosyaları değişmiş görünüyor (beklenmiyordu)")
            basarili = False
    else:
        # Var olan değerlerin değişmediğini doğrula (değerler yalnızca bellekte karşılaştırılır).
        simdi_kimlik = secrets_oku(IDENTITY_PROJESI)
        degisen = [a for a, d in kimlik.items() if simdi_kimlik.get(a) != d]
        for u in uygulamalar:
            if u["ad"] in uygulama_sirlari:
                simdi = secrets_oku(u["proje"])
                degisen += [a for a, d in uygulama_sirlari[u["ad"]].items() if simdi.get(a) != d]
        if degisen:
            eksik(f"Var olan {len(degisen)} anahtarın değeri değişmiş görünüyor (beklenmiyordu)")
            basarili = False
        else:
            tamam("Var olan hiçbir değer değişmedi")

    yaz()
    yaz("Veritabanı migration'ları" + (" (DENEME: hiçbir şey uygulanmayacak)" if deneme else ""))
    if deneme:
        kod, adlar, son, sure = migration_calistir(MIGRASYON_DURUMU)
        if kod == MIGRASYON_BEKLIYOR:
            yaz(f"  Şu {len(adlar)} migration uygulanacak (deneme: uygulanmadı):")
            for ad in adlar:
                yaz(f"      {ad}")
        elif not migration_sonucunu_yaz(kod, adlar, son, sure):
            basarili = False
    else:
        kod, adlar, son, sure = migration_calistir(MIGRASYON_UYGULA)
        if not migration_sonucunu_yaz(kod, adlar, son, sure, uygulandi=True):
            basarili = False

    kod, _ = komut_calistir(["dotnet", "dev-certs", "https", "--check", "--trust"], 60)
    if kod != 0:
        yaz()
        uyari("HTTPS geliştirme sertifikası güvenilir değil. Şunu kendin çalıştır (Windows bir onay penceresi açar):")
        yaz("      dotnet dev-certs https --trust")
    yaz()
    if basarili and not uyusmayan:
        if deneme:
            yaz("Deneme tamam: hiçbir şey yazılmadı veya uygulanmadı. Uygulamak için: python start.py --kurulum")
        else:
            yaz("Kurulum tamam. Şifreleri görmek için: dotnet user-secrets list --project src/Selcuk.Identity")
        return 0
    return 1


# ---------------------------------------------------------------------------------------------------------------
# Başlatma ve kapatma

def durdur_calistir() -> int:
    kod = subprocess.run(["powershell", "-NoProfile", "-ExecutionPolicy", "Bypass", "-File", str(DURDUR)], cwd=KOK).returncode
    return kod


def kapat_ve_dogrula(uygulamalar: list[dict]) -> bool:
    yaz()
    yaz("Kapatılıyor (scripts/durdur-hepsi.ps1)...")
    kod = durdur_calistir()
    bitis = time.time() + 15
    dinleyen = [u for u in uygulamalar if port_dolu(u["port"])]
    while dinleyen and time.time() < bitis:
        time.sleep(0.5)
        dinleyen = [u for u in dinleyen if port_dolu(u["port"])]
    if not dinleyen and kod == 0:
        tamam(f"Doğrulandı: {len(uygulamalar)} uygulamanın portunda dinleyen işlem kalmadı")
        return True
    if dinleyen:
        eksik("Hâlâ dinleyen port var: " + ", ".join(f"{u['port']} ({u['ad']})" for u in dinleyen),
              "Bu işlemler start.py'nin başlattıkları değilse senin başlattığın uygulamalardır; elle kapat")
    return False


def sema(u: dict) -> str:
    """Uyum modunda kimlik sunucusu http (port 5000); diğer her uygulama https."""
    return "http" if u["ad"] == KIMLIK_SUNUCUSU_AD and u["port"] == TEKSIFRE_KIMLIK_PORTU else "https"


def tablo_yaz(uygulamalar: list[dict], durumlar: dict[str, bool]) -> None:
    yaz(f"  {'Uygulama':<18}{'Adres':<28}Durum")
    for u in uygulamalar:
        adres = f"{sema(u)}://localhost:{u['port']}"
        yaz(f"  {u['ad']:<18}{adres:<28}{'✓ çalışıyor' if durumlar.get(u['ad']) else '✗ yanıt yok'}")


def kullanicilari_yaz(uygulamalar: list[dict]) -> None:
    secilen = {u["ad"] for u in uygulamalar}
    yaz("Test kullanıcıları (şifreleri görmek için: dotnet user-secrets list --project src/Selcuk.Identity)")
    for _, kullanici, roller in TEST_KULLANICILARI:
        gorulen = [KISA_AD[ad] for ad, izinli in UYGULAMA_ROLLERI.items()
                   if ad in secilen and (not izinli or set(roller) & set(izinli))]
        yaz(f"  {kullanici:<22}{', '.join(roller)}")
        yaz(f"  {'':<22}→ {', '.join(gorulen)}")
    yaz()


def baslat(uygulamalar: list[dict], sadece: str | None, tarayici_acma: bool, zaman_asimi: int,
           tek_sifre: list[Path] | None = None) -> int:
    hazir = on_kontrol(uygulamalar, tek_sifre)
    giris_adresi = TEKSIFRE_ADRESI if tek_sifre is not None else KIMLIK_ADRESI
    hesaplari_yaz(tek_sifre is not None)
    yaz()
    if not hazir:
        yaz("Ön kontrol başarısız; hiçbir uygulama başlatılmadı. Yukarıdaki ✗ satırlarındaki komutlarla düzelt, sonra yeniden çalıştır.")
        return 1

    yaz("Başlatılıyor: scripts/run-all.ps1 -ArkaPlan (önce çözüm derlenir, birkaç dakika sürebilir)...")
    komut = ["powershell", "-NoProfile", "-ExecutionPolicy", "Bypass", "-File", str(RUN_ALL), "-ArkaPlan", "-TarayiciAcma"]
    if sadece:
        komut += ["-Sadece", sadece]
    if tek_sifre is not None:
        # run-all.ps1 virgülle ayrılmış listeyi böler (yollarda virgül yok: teksifre_dosyalari reddeder).
        komut += ["-TekSifreIstemci", ",".join(str(d) for d in tek_sifre)]
    try:
        kod = subprocess.run(komut, cwd=KOK).returncode
    except KeyboardInterrupt:
        yaz("\nKesildi.")
        kapat_ve_dogrula(uygulamalar)
        return 130
    if kod != 0:
        yaz(f"run-all.ps1 {kod} koduyla bitti; uygulamalar başlatılmadı veya eksik.")
        kapat_ve_dogrula(uygulamalar)
        return kod or 1

    yaz()
    yaz("Uygulamaların https üzerinden cevap vermesi bekleniyor...")
    durumlar: dict[str, bool] = {}
    bitis = time.time() + zaman_asimi
    try:
        while time.time() < bitis and len(durumlar) < len(uygulamalar):
            for u in uygulamalar:
                if u["ad"] not in durumlar and https_yanit_veriyor(u["port"], sema(u)):
                    durumlar[u["ad"]] = True
            if len(durumlar) < len(uygulamalar):
                time.sleep(1)
    except KeyboardInterrupt:
        yaz("\nKesildi.")
        kapat_ve_dogrula(uygulamalar)
        return 130

    yaz()
    tablo_yaz(uygulamalar, durumlar)
    yaz()
    cevapsiz = [u for u in uygulamalar if not durumlar.get(u["ad"])]
    if cevapsiz:
        for u in cevapsiz:
            eksik(f"{u['ad']} ({sema(u)}://localhost:{u['port']}) {zaman_asimi} sn içinde cevap vermedi")
            log_sonu(u["ad"])
        yaz()
        yaz("Başlatma başarısız; kalan uygulamalar kapatılıyor (loglar logs/ altında kalır).")
        kapat_ve_dogrula(uygulamalar)
        return 1

    kullanicilari_yaz(uygulamalar)
    yaz(f"Hazır: {giris_adresi}  (Uygulamalarım)")
    if tek_sifre is not None:
        yaz("TekSifre uyum modu: grupların uygulamaları kendi portlarında, hiçbir ayarları değiştirilmeden bu sunucuya bağlanır.")
    if tarayici_acma:
        yaz("Tarayıcı açılmadı (--tarayici-acma).")
    else:
        webbrowser.open(giris_adresi)
    yaz("Kapatmak için Ctrl+C (veya başka bir oturumdan: python start.py --durdur).")

    try:
        while True:
            time.sleep(2)
            if not PID_DOSYASI.exists():
                yaz("\nUygulamalar dışarıdan durdurulmuş (logs/run-all.pids yok).")
                dinleyen = [u for u in uygulamalar if port_dolu(u["port"])]
                if dinleyen:
                    eksik("Hâlâ dinleyen port var: " + ", ".join(str(u["port"]) for u in dinleyen))
                    return 1
                tamam("Hiçbir uygulama portunda dinleyen işlem kalmadı")
                return 0
    except KeyboardInterrupt:
        return 0 if kapat_ve_dogrula(uygulamalar) else 1


def durdur(uygulamalar: list[dict]) -> int:
    return 0 if kapat_ve_dogrula(uygulamalar) else 1


def main() -> int:
    if hasattr(sys.stdout, "reconfigure"):
        sys.stdout.reconfigure(encoding="utf-8", errors="replace")
        sys.stderr.reconfigure(encoding="utf-8", errors="replace")
    ayrisici = argparse.ArgumentParser(description="Tek Şifre Giriş Sistemi: tek komutla başlatma (bkz. dosya başı).")
    ayrisici.add_argument("--kurulum", action="store_true", help="eksik user-secrets değerlerini üretip yaz (var olana dokunmaz)")
    ayrisici.add_argument("--deneme", action="store_true", help="--kurulum ile: hiçbir şey yazma, yalnızca anahtar adlarını göster")
    ayrisici.add_argument("--durdur", action="store_true", help="başlatılan her şeyi kapat ve kapandığını doğrula")
    ayrisici.add_argument("--sadece", metavar="AD,AD", help="yalnızca seçili uygulamalar (run-all.ps1 -Sadece ile aynı adlar)")
    ayrisici.add_argument("--tarayici-acma", action="store_true", help="tarayıcıyı açma")
    ayrisici.add_argument("--zaman-asimi", type=int, default=120, metavar="SN", help="uygulama başına cevap bekleme süresi (varsayılan 120)")
    ayrisici.add_argument("--hesaplar", action="store_true", help="yalnızca TEST_KULLANICILARI.md'yi üret (git'e girmez)")
    ayrisici.add_argument("--teksifre", metavar="YOL", action="append",
                          help="kimlik sunucusunu TekSifre uyum modunda http://localhost:5000'de başlat (teksifre-istemci.json "
                               "dosyası veya klasörü; tekrarlanabilir; yalnızca Development)")
    ayrisici.add_argument("--oz-test", action="store_true", help="TekSifre klasör, seçim ve port çakışması kurallarını dene")
    arguman = ayrisici.parse_args()
    if arguman.deneme and not arguman.kurulum:
        ayrisici.error("--deneme yalnızca --kurulum ile kullanılır")
    if arguman.oz_test:
        return oz_test()

    if sys.platform != "win32":
        yaz("Bu betik Windows içindir (LocalDB ve PowerShell betikleri).")
        return 2
    tum = uygulamalari_oku()
    if arguman.durdur:
        return durdur(tum + [{"ad": KIMLIK_SUNUCUSU_AD, "baslik": "", "proje": "", "port": TEKSIFRE_KIMLIK_PORTU}])
    if arguman.kurulum:
        return kurulum(tum, arguman.deneme)
    tek_sifre: list[Path] | None = None
    if arguman.teksifre:
        try:
            tek_sifre = teksifre_dosyalari(arguman.teksifre)
            portlar = teksifre_portlari(tek_sifre)
        except ValueError as hata:
            yaz(str(hata))
            yaz("Hiçbir uygulama başlatılmadı.")
            return 2
        if TEKSIFRE_KIMLIK_PORTU in portlar:
            yaz(f"TekSifre istemci dosyası kimlik sunucusunun portunu ({TEKSIFRE_KIMLIK_PORTU}) kullanıyor: {portlar[TEKSIFRE_KIMLIK_PORTU]}")
            return 2
        uygulamalar, atlanan = teksifre_secimi(tum, arguman.sadece, portlar)
        for u in atlanan:
            uyari(f"{u['ad']} (:{u['port']}) başlatılmayacak: port bir TekSifre istemci dosyasında geçiyor ({portlar[u['port']]})")
    else:
        uygulamalar = secili_uygulamalar(tum, arguman.sadece)
    if arguman.hesaplar:
        return 0 if hesaplari_yaz(tek_sifre is not None) else 1
    return baslat(uygulamalar, arguman.sadece, arguman.tarayici_acma, arguman.zaman_asimi, tek_sifre)


if __name__ == "__main__":
    sys.exit(main())
