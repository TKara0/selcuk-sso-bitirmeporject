# Örnek istemci için kit dosyalarını indirir ve yerel istemci dosyasını (rastgele sırla) üretir.
#
# - TekSifre kitinin Releases sayfasından (v0.3.2) .NET paketini ve test aracını indirir; SHA256SUMS.txt ile doğrular.
#   Bu dosyalar kitin lisansı gereği depoya KONMAZ: yalnızca git dışı "indirilenler/" klasörüne iner.
# - teksifre-istemci.json yoksa teksifre-istemci.ornek.json'dan üretir; "sir" alanına rastgele bir değer yazar
#   (dosya git dışıdır) ve aynı değeri bu projenin user-secrets'ına (TekSifre:ClientSecret) koyar.
# Sır hiçbir yere yazdırılmaz.
#
# Kullanım:  powershell -ExecutionPolicy Bypass -File ornekler\teksifre-ornek-istemci\indir.ps1
$ErrorActionPreference = 'Stop'
$surum = 'v0.3.2'
$taban = "https://github.com/SSO-Projects/teksifre-kit/releases/download/$surum"
$klasor = Join-Path $PSScriptRoot 'indirilenler'
$paketKlasoru = Join-Path $klasor 'paketler'
New-Item -ItemType Directory -Force $paketKlasoru | Out-Null

$toplamlar = Join-Path $klasor 'SHA256SUMS.txt'
Invoke-WebRequest "$taban/SHA256SUMS.txt" -OutFile $toplamlar -UseBasicParsing
$beklenen = @{}
foreach ($satir in Get-Content $toplamlar) {
    if ($satir -match '^([0-9a-f]{64})\s+(\S+)$') { $beklenen[$Matches[2]] = $Matches[1] }
}

$dosyalar = @(
    @{ Ad = 'TekSifre.Client.AspNetCore.0.2.1.nupkg'; Hedef = $paketKlasoru },
    @{ Ad = 'teksifre-dogrula.mjs'; Hedef = $klasor }
)
foreach ($d in $dosyalar) {
    $yol = Join-Path $d.Hedef $d.Ad
    Invoke-WebRequest "$taban/$($d.Ad)" -OutFile $yol -UseBasicParsing
    $ozet = (Get-FileHash $yol -Algorithm SHA256).Hash.ToLowerInvariant()
    if (-not $beklenen.ContainsKey($d.Ad) -or $beklenen[$d.Ad] -ne $ozet) {
        Remove-Item $yol -Force
        throw "$($d.Ad) özeti SHA256SUMS.txt ile uyuşmuyor; dosya silindi."
    }
    Write-Host "İndirildi ve doğrulandı: $($d.Ad)"
}

$ornek = Join-Path $PSScriptRoot 'teksifre-istemci.ornek.json'
$yerel = Join-Path $PSScriptRoot 'teksifre-istemci.json'
if (-not (Test-Path $yerel)) {
    $baytlar = New-Object byte[] 36
    [System.Security.Cryptography.RandomNumberGenerator]::Create().GetBytes($baytlar)
    $sir = [Convert]::ToBase64String($baytlar).Replace('+', '-').Replace('/', '_')
    $icerik = (Get-Content $ornek -Raw -Encoding UTF8) -replace '"sir":\s*"[^"]*"', ('"sir": "' + $sir + '"')
    [System.IO.File]::WriteAllText($yerel, $icerik, (New-Object System.Text.UTF8Encoding($false)))
    dotnet user-secrets set "TekSifre:ClientSecret" $sir --project $PSScriptRoot | Out-Null
    Write-Host 'teksifre-istemci.json üretildi (rastgele yerel sır; git dışı) ve user-secrets güncellendi.'
} else {
    Write-Host 'teksifre-istemci.json zaten var; dokunulmadı.'
}

Write-Host ''
Write-Host 'Sonraki adımlar:'
Write-Host '  1) Kimlik sunucusunu uyum modunda başlat (TekSifreUyum:DemoParola user-secrets''ta olmalı):'
Write-Host '     dotnet run --project src/Selcuk.Identity -- --istemci ornekler/teksifre-ornek-istemci/teksifre-istemci.json'
Write-Host '  2) Örnek uygulamayı başlat:  dotnet run --project ornekler/teksifre-ornek-istemci   (http://localhost:5401)'
Write-Host '  3) Test aracı (kimlik sunucusunun geliştirme sertifikasına güvenmesi için sistem sertifika deposu):'
Write-Host '     node --use-system-ca ornekler/teksifre-ornek-istemci/indirilenler/teksifre-dogrula.mjs ornekler/teksifre-ornek-istemci/teksifre-istemci.json --teksifre https://localhost:5001 --parola <TekSifreUyum:DemoParola>'
