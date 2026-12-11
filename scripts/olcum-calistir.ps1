# Otomatik SSO ölçümü: çözümü derler, uygulamaları (kimlik sunucusu, Demo OBİS, Demo Yemekhane, Demo API)
# run-all.ps1 -TarayiciAcma -ArkaPlan ile ölçüm modunda başlatır (önce kimlik sunucusunun --migration-uygula
# seçeneğiyle bekleyen migration'ları uygular), tools/Selcuk.Olcum'u çalıştırır ve sonunda (hata olsa da) yalnızca bu
# betiğin başlattığı süreçleri logs\run-all.pids kaydından kapatır, portların boşaldığını denetler.
# Sonuçlar docs/olcumler/sso-olcumler-<tarih>.csv/.json/.md.
# Kullanım (proje kökünden):
#   powershell -ExecutionPolicy Bypass -File scripts\olcum-calistir.ps1
#   powershell -ExecutionPolicy Bypass -File scripts\olcum-calistir.ps1 -Tekrar 20 -Eszamanlilik "1,10"
#   powershell -ExecutionPolicy Bypass -File scripts\olcum-calistir.ps1 -Yapilandirma Release   (yayın derlemesi)
# -Yapilandirma: uygulamalar ve ölçüm aracı aynı derleme türüyle (Debug varsayılan, Release) derlenip çalıştırılır.
# Önkoşul (bir kez): kimlik sunucusunun user-secrets'ında OlcumKullanicilari:Sifre ve Istemciler:DemoObis:ClientSecret
# (README > Ölçüm ve değerlendirme). Ölçüm modu: Olcum:HizSiniriGevset=true yalnızca bu betiğin başlattığı süreçlere
# ortam değişkeniyle verilir; giriş sayfasının istek sınırı yalnızca Development'ta ve olcum.kullanici.* için gevşer.

param(
    [int] $Tekrar = 100,
    [int] $Isinma = 5,
    # Virgüllü metin: -File ile verilen "1,10" bir dizi değil tek bir metin olarak gelir.
    [string] $Eszamanlilik = '1,10,25,50',
    [int] $KullaniciSayisi = 50,
    [ValidateSet('Debug', 'Release')] [string] $Yapilandirma = 'Debug'
)

$ErrorActionPreference = 'Stop'
$kok = Split-Path -Parent $PSScriptRoot
$Eszamanlilik = ($Eszamanlilik -split '[,\s]+' | Where-Object { $_ }) -join ','
$portlar = 5001, 5101, 5102, 5201, 5301, 5302, 5303, 5304, 5305, 5306, 5307, 5308, 5309, 5310, 5311

# Kullanıcının çalışan uygulamalarına dokunulmaz: portlardan biri doluysa ölçüm başlamaz.
$dolu = Get-NetTCPConnection -State Listen -ErrorAction SilentlyContinue | Where-Object { $_.LocalPort -in $portlar }
if ($dolu) {
    $liste = ($dolu | Select-Object -ExpandProperty LocalPort -Unique) -join ', '
    Write-Host "Port(lar) kullanımda: $liste. Çalışan uygulamaları kapatıp tekrar deneyin; bu betik onları kapatmaz." -ForegroundColor Red
    exit 1
}

# run-all.ps1 -ArkaPlan'ın PID kaydında hâlâ çalışan süreç varsa (kullanıcının kendi çalıştırması) ölçüm başlamaz.
$pidDosyasi = Join-Path $kok 'logs\run-all.pids'
if (Test-Path -LiteralPath $pidDosyasi) {
    $calisan = @(Get-Content -LiteralPath $pidDosyasi | Where-Object { $_ -match '^\d+\t' } | Where-Object {
        Get-Process -Id ([int]($_ -split "`t")[0]) -ErrorAction SilentlyContinue })
    if ($calisan.Count -gt 0) {
        Write-Host 'logs\run-all.pids içindeki uygulamalar hâlâ çalışıyor. Önce onları kapat (scripts\durdur-hepsi.ps1 veya python start.py --durdur); bu betik onları kapatmaz.' -ForegroundColor Red
        exit 1
    }
}

Write-Host "Çözüm derleniyor (dotnet build SelcukSSO.sln -c $Yapilandirma)..."
& dotnet build (Join-Path $kok 'SelcukSSO.sln') -c $Yapilandirma --nologo
if ($LASTEXITCODE -ne 0) {
    Write-Host "Derleme başarısız (çıkış kodu $LASTEXITCODE). Ölçüm başlatılmadı." -ForegroundColor Red
    exit $LASTEXITCODE
}

# Bekleyen migration varsa kimlik sunucusu açılmaz: önce kimlik sunucusunun --migration-uygula seçeneği (dotnet-ef
# gerekmez; yapılandırılmış veritabanına, python start.py --kurulum ile aynı adım). Bağlantı dizesi yazdırılmaz.
Write-Host 'Veritabanı migration''ları denetleniyor (--migration-uygula)...'
Push-Location $kok
try {
    & dotnet run --no-build -c $Yapilandirma --project 'src/Selcuk.Identity' -- --migration-uygula
    $migrationKodu = $LASTEXITCODE
} finally {
    Pop-Location
}
switch ($migrationKodu) {
    0 { }
    4 {
        Write-Host 'Migration uygulanamadı: LocalDB''ye bağlanılamadı (çıkış kodu 4). sqllocaldb info MSSQLLocalDB ile denetle (sqllocaldb start MSSQLLocalDB). Ölçüm başlatılmadı.' -ForegroundColor Red
        exit 4
    }
    5 {
        Write-Host 'Migration uygulanamadı: veritabanı şemaya geçirilemedi (çıkış kodu 5; ayrıntı yukarıda). Ölçüm başlatılmadı.' -ForegroundColor Red
        exit 5
    }
    default {
        Write-Host "Migration komutu beklenmeyen biçimde bitti (çıkış kodu $migrationKodu). Ölçüm başlatılmadı." -ForegroundColor Red
        exit 1
    }
}

$baslangic = Get-Date
$cikisKodu = 1
$uygulamalarBaslatildi = $false
try {
    # Bu betiğin başlattığı süreçler ortam değişkenlerini devralır.
    $env:Olcum__HizSiniriGevset = 'true'
    # -ArkaPlan: PID'ler (başlangıç zamanıyla) logs\run-all.pids'e yazılır; kapatma yalnızca o kayıttan yapılır.
    $uygulamalarBaslatildi = $true
    & (Join-Path $PSScriptRoot 'run-all.ps1') -TarayiciAcma -ArkaPlan -Yapilandirma $Yapilandirma

    # Port açık olsa da açılıştaki seed (ölçüm kullanıcıları) bitmeden discovery yanıt vermeyebilir.
    $hazir = $false
    $bitis = (Get-Date).AddSeconds(90)
    while (-not $hazir -and (Get-Date) -lt $bitis) {
        try {
            $yanit = Invoke-WebRequest -UseBasicParsing -TimeoutSec 5 'https://localhost:5001/.well-known/openid-configuration'
            $hazir = $yanit.StatusCode -eq 200
        } catch {
            Start-Sleep -Milliseconds 500
        }
    }
    if (-not $hazir) {
        throw 'Kimlik sunucusu 90 saniye içinde hazır olmadı.'
    }

    Write-Host "Ölçüm başlıyor: derleme $Yapilandirma, tekrar $Tekrar, ısınma $Isinma, eşzamanlılık $Eszamanlilik, kullanıcı $KullaniciSayisi"
    Push-Location $kok
    try {
        & dotnet run --no-build -c $Yapilandirma --project 'tools/Selcuk.Olcum' -- `
            --tekrar $Tekrar --isinma $Isinma --eszamanlilik $Eszamanlilik --kullanici-sayisi $KullaniciSayisi
        $cikisKodu = $LASTEXITCODE
    } finally {
        Pop-Location
    }
} finally {
    Remove-Item Env:\Olcum__HizSiniriGevset -ErrorAction SilentlyContinue

    # Yalnızca bu çalıştırmanın başlattığı süreçler: logs\run-all.pids (PID + başlangıç zamanı ve alt süreçleri).
    # Eskiden pencereler komut satırı eşleştirmesiyle bulunuyordu (ekran-goruntuleri.mjs'te kendi powershell'ini de
    # eşleştirip öldürüyordu); PID kaydı yalnızca kendi süreçlerimizi kapatır.
    if ($uygulamalarBaslatildi -and (Test-Path -LiteralPath $pidDosyasi)) {
        & powershell -NoProfile -ExecutionPolicy Bypass -File (Join-Path $PSScriptRoot 'durdur-hepsi.ps1')
        if ($LASTEXITCODE -ne 0) {
            Write-Host 'Bazı uygulamalar kapatılamadı (yukarıya bak).' -ForegroundColor Red
        }
    }
    Start-Sleep -Milliseconds 1500
    $kalan = @(Get-NetTCPConnection -State Listen -ErrorAction SilentlyContinue | Where-Object { $_.LocalPort -in $portlar } |
        Select-Object -ExpandProperty LocalPort -Unique)
    if ($kalan.Count -gt 0) {
        Write-Host "Dikkat: şu portlar hâlâ dolu: $($kalan -join ', ')" -ForegroundColor Yellow
    } else {
        Write-Host 'Bütün portlar boş.'
    }
    Write-Host "Süre: $([int]((Get-Date) - $baslangic).TotalMinutes) dk."
}

exit $cikisKodu
