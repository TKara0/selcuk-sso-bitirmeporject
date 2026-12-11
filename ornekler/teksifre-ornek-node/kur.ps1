# Node örnek istemcisi için kit dosyalarını deponun DIŞINA indirir, npm bağımlılıklarını orada kurar ve yerel istemci
# dosyasını üretir.
#
# Kit klasörü: -KitKlasoru, yoksa SELCUK_TEKSIFRE_KIT ortam değişkeni, yoksa %LOCALAPPDATA%\selcuk-sso\teksifre.
# Bu betik <kit>\node altına yazar; depoya hiçbir kit dosyası ve node_modules inmez (ornekler/*/.gitignore satırları
# yalnızca güvenlik ağıdır).
# - TekSifre kitinin Releases sayfasından (v0.3.2) Node paketini (teksifre-client-0.1.0.tgz) ve test aracını indirir;
#   SHA256SUMS.txt ile doğrular. Kitin lisansı gereği depoya KONMAZ.
# - Örneğin kaynağını (sunucu.mjs, package.json) <kit>\node'a kopyalar ve npm bağımlılıklarını (paket, openid-client,
#   jose, express) orada kurar: Node modülleri betiğin bulunduğu klasörden aradığı için örnek oradan çalışır. Depodaki
#   sunucu.mjs'yi değiştirirsen bu betiği yeniden çalıştır.
# - <kit>\node\teksifre-istemci.json yoksa teksifre-istemci.ornek.json'dan üretir; "sir" alanına rastgele bir değer
#   yazar. Sır hiçbir yere yazdırılmaz.
#
# Kullanım:  powershell -ExecutionPolicy Bypass -File ornekler\teksifre-ornek-node\kur.ps1 [-KitKlasoru <klasör>]
param(
    [string] $KitKlasoru
)
$ErrorActionPreference = 'Stop'
$surum = 'v0.3.2'
$taban = "https://github.com/SSO-Projects/teksifre-kit/releases/download/$surum"

if (-not $KitKlasoru) { $KitKlasoru = $env:SELCUK_TEKSIFRE_KIT }
if (-not $KitKlasoru) { $KitKlasoru = Join-Path $env:LOCALAPPDATA 'selcuk-sso\teksifre' }
$KitKlasoru = [System.IO.Path]::GetFullPath($KitKlasoru)
$depo = [System.IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..\..'))
if (($KitKlasoru.TrimEnd('\') + '\').StartsWith($depo.TrimEnd('\') + '\', [StringComparison]::OrdinalIgnoreCase)) {
    throw "Kit klasörü deponun içinde olamaz: $KitKlasoru"
}

$klasor = Join-Path $KitKlasoru 'node'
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

# package.json'daki "file:teksifre-client-0.1.0.tgz" yolu kopyanın yanındaki pakete göredir.
foreach ($ad in @('sunucu.mjs', 'package.json')) {
    Copy-Item -LiteralPath (Join-Path $PSScriptRoot $ad) -Destination (Join-Path $klasor $ad) -Force
}

Push-Location $klasor
try {
    npm install --no-audit --no-fund
    if ($LASTEXITCODE -ne 0) { throw "npm install başarısız (çıkış kodu $LASTEXITCODE)." }
} finally {
    Pop-Location
}

$ornek = Join-Path $PSScriptRoot 'teksifre-istemci.ornek.json'
$yerel = Join-Path $klasor 'teksifre-istemci.json'
if (-not (Test-Path $yerel)) {
    $baytlar = New-Object byte[] 36
    [System.Security.Cryptography.RandomNumberGenerator]::Create().GetBytes($baytlar)
    $sir = [Convert]::ToBase64String($baytlar).Replace('+', '-').Replace('/', '_')
    $icerik = (Get-Content $ornek -Raw -Encoding UTF8) -replace '"sir":\s*"[^"]*"', ('"sir": "' + $sir + '"')
    [System.IO.File]::WriteAllText($yerel, $icerik, (New-Object System.Text.UTF8Encoding($false)))
    Write-Host 'teksifre-istemci.json üretildi (rastgele yerel sır; kit klasöründe).'
} else {
    Write-Host 'teksifre-istemci.json zaten var; dokunulmadı.'
}

Write-Host ''
Write-Host "Kit klasörü: $klasor"
Write-Host 'Sonraki adımlar (belge: docs/teksifre-uyumu.md):'
Write-Host "  1) Kimlik sunucusunu uyum modunda başlat:  python start.py --teksifre `"$yerel`""
Write-Host "  2) Örneği başlat:  node `"$(Join-Path $klasor 'sunucu.mjs')`"   (http://localhost:5403)"
Write-Host "  3) Test aracı (varsayılan argümanlarla):  node `"$(Join-Path $klasor 'teksifre-dogrula.mjs')`" `"$yerel`""
