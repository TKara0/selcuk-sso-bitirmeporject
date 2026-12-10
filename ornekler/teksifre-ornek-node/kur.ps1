# Node örnek istemcisi için kit dosyalarını indirir, npm bağımlılıklarını kurar ve yerel istemci dosyasını üretir.
#
# - TekSifre kitinin Releases sayfasından (v0.3.2) Node paketini (teksifre-client-0.1.0.tgz) ve test aracını indirir;
#   SHA256SUMS.txt ile doğrular. Bu dosyalar kitin lisansı gereği depoya KONMAZ: yalnızca git dışı "indirilenler/"
#   klasörüne iner. npm bağımlılıkları (paket, openid-client, jose, express) yalnızca bu klasörün node_modules/'ündedir.
# - teksifre-istemci.json yoksa teksifre-istemci.ornek.json'dan üretir; "sir" alanına rastgele bir değer yazar
#   (dosya git dışıdır). Sır hiçbir yere yazdırılmaz.
#
# Kullanım:  powershell -ExecutionPolicy Bypass -File ornekler\teksifre-ornek-node\kur.ps1
$ErrorActionPreference = 'Stop'
$surum = 'v0.3.2'
$taban = "https://github.com/SSO-Projects/teksifre-kit/releases/download/$surum"
$klasor = Join-Path $PSScriptRoot 'indirilenler'
New-Item -ItemType Directory -Force $klasor | Out-Null

$toplamlar = Join-Path $klasor 'SHA256SUMS.txt'
Invoke-WebRequest "$taban/SHA256SUMS.txt" -OutFile $toplamlar -UseBasicParsing
$beklenen = @{}
foreach ($satir in Get-Content $toplamlar) {
    if ($satir -match '^([0-9a-f]{64})\s+(\S+)$') { $beklenen[$Matches[2]] = $Matches[1] }
}

foreach ($ad in @('teksifre-client-0.1.0.tgz', 'teksifre-dogrula.mjs')) {
    $yol = Join-Path $klasor $ad
    Invoke-WebRequest "$taban/$ad" -OutFile $yol -UseBasicParsing
    $ozet = (Get-FileHash $yol -Algorithm SHA256).Hash.ToLowerInvariant()
    if (-not $beklenen.ContainsKey($ad) -or $beklenen[$ad] -ne $ozet) {
        Remove-Item $yol -Force
        throw "$ad özeti SHA256SUMS.txt ile uyuşmuyor; dosya silindi."
    }
    Write-Host "İndirildi ve doğrulandı: $ad"
}

Push-Location $PSScriptRoot
try {
    npm install --no-audit --no-fund
    if ($LASTEXITCODE -ne 0) { throw "npm install başarısız (çıkış kodu $LASTEXITCODE)." }
} finally {
    Pop-Location
}

$ornek = Join-Path $PSScriptRoot 'teksifre-istemci.ornek.json'
$yerel = Join-Path $PSScriptRoot 'teksifre-istemci.json'
if (-not (Test-Path $yerel)) {
    $baytlar = New-Object byte[] 36
    [System.Security.Cryptography.RandomNumberGenerator]::Create().GetBytes($baytlar)
    $sir = [Convert]::ToBase64String($baytlar).Replace('+', '-').Replace('/', '_')
    $icerik = (Get-Content $ornek -Raw -Encoding UTF8) -replace '"sir":\s*"[^"]*"', ('"sir": "' + $sir + '"')
    [System.IO.File]::WriteAllText($yerel, $icerik, (New-Object System.Text.UTF8Encoding($false)))
    Write-Host 'teksifre-istemci.json üretildi (rastgele yerel sır; git dışı).'
} else {
    Write-Host 'teksifre-istemci.json zaten var; dokunulmadı.'
}

Write-Host ''
Write-Host 'Sonraki adımlar (belge: docs/teksifre-uyumu.md):'
Write-Host '  1) Kimlik sunucusunu uyum modunda başlat:  python start.py --teksifre ornekler/teksifre-ornek-node/teksifre-istemci.json'
Write-Host '  2) Örneği başlat:  node ornekler/teksifre-ornek-node/sunucu.mjs   (http://localhost:5403)'
Write-Host '  3) Test aracı (varsayılan argümanlarla):  node ornekler/teksifre-ornek-node/indirilenler/teksifre-dogrula.mjs ornekler/teksifre-ornek-node/teksifre-istemci.json'
