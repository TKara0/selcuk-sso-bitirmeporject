# Örnek istemci için kit dosyalarını deponun DIŞINA indirir ve yerel istemci dosyasını (rastgele sırla) üretir.
#
# Kit klasörü: -KitKlasoru, yoksa SELCUK_TEKSIFRE_KIT ortam değişkeni, yoksa %LOCALAPPDATA%\selcuk-sso\teksifre.
# Bu betik <kit>\dotnet altına yazar; depoya hiçbir kit dosyası inmez (ornekler/*/.gitignore satırları yalnızca
# güvenlik ağıdır).
# - TekSifre kitinin Releases sayfasından (v0.3.2) .NET paketini (<kit>\dotnet\paketler) ve test aracını
#   (<kit>\dotnet\teksifre-dogrula.mjs) indirir; SHA256SUMS.txt ile doğrular. Kitin lisansı gereği depoya KONMAZ.
# - <kit>\dotnet\teksifre-istemci.json yoksa teksifre-istemci.ornek.json'dan üretir; "sir" alanına rastgele bir değer
#   yazar ve aynı değeri bu projenin user-secrets'ına (TekSifre:ClientSecret) koyar. Sır hiçbir yere yazdırılmaz.
# - Paketi kit klasöründen geri yükler (dotnet restore); derleme çıktısı <kit>\dotnet\artifacts'e yazılır
#   (Directory.Build.props). Varsayılan dışında bir klasör seçtiysen sonraki dotnet run'larda da SELCUK_TEKSIFRE_KIT ver.
#
# Kullanım:  powershell -ExecutionPolicy Bypass -File ornekler\teksifre-ornek-istemci\indir.ps1 [-KitKlasoru <klasör>]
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
# Directory.Build.props aynı klasörü okusun (yalnızca bu betiğin süreci).
$env:SELCUK_TEKSIFRE_KIT = $KitKlasoru

$klasor = Join-Path $KitKlasoru 'dotnet'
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
$yerel = Join-Path $klasor 'teksifre-istemci.json'
if (-not (Test-Path $yerel)) {
    $baytlar = New-Object byte[] 36
    [System.Security.Cryptography.RandomNumberGenerator]::Create().GetBytes($baytlar)
    $sir = [Convert]::ToBase64String($baytlar).Replace('+', '-').Replace('/', '_')
    $icerik = (Get-Content $ornek -Raw -Encoding UTF8) -replace '"sir":\s*"[^"]*"', ('"sir": "' + $sir + '"')
    [System.IO.File]::WriteAllText($yerel, $icerik, (New-Object System.Text.UTF8Encoding($false)))
    dotnet user-secrets set "TekSifre:ClientSecret" $sir --project $PSScriptRoot | Out-Null
    Write-Host 'teksifre-istemci.json üretildi (rastgele yerel sır; kit klasöründe) ve user-secrets güncellendi.'
} else {
    Write-Host 'teksifre-istemci.json zaten var; dokunulmadı.'
}

dotnet restore $PSScriptRoot
if ($LASTEXITCODE -ne 0) { throw "dotnet restore başarısız (çıkış kodu $LASTEXITCODE)." }

Write-Host ''
Write-Host "Kit klasörü: $klasor"
Write-Host 'Sonraki adımlar (belge: docs/teksifre-uyumu.md):'
Write-Host '  1) Kimlik sunucusunu uyum modunda başlat (http://localhost:5000):'
Write-Host "     python start.py --teksifre `"$yerel`""
Write-Host '  2) Örnek uygulamayı başlat:  dotnet run --project ornekler/teksifre-ornek-istemci   (http://localhost:5401)'
Write-Host '  3) Test aracı (varsayılan argümanlarla):'
Write-Host "     node `"$(Join-Path $klasor 'teksifre-dogrula.mjs')`" `"$yerel`""
