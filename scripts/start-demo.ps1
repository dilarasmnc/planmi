<#
.SYNOPSIS
  Yerel demoyu başlatır: SQL Server + Mailpit (Docker), API ve web (ayrı pencerelerde), sonra tarayıcıda tanıtım sayfası.
.PARAMETER Reset
  Demo kliniğini silip bugünün tarihine göre yeniden kurar (seed-demo). Diğer kliniklere dokunmaz.
.EXAMPLE
  powershell -ExecutionPolicy Bypass -File scripts\start-demo.ps1 -Reset
#>
[CmdletBinding()]
param([switch]$Reset)

$ErrorActionPreference = 'Stop'
$ProgressPreference = 'SilentlyContinue'
$root = Split-Path -Parent $PSScriptRoot
$apiUrl = 'http://localhost:5080/health'
$webUrl = 'http://localhost:5173/'
$demoUrl = 'http://localhost:5173/klinik/demo'

function Write-Step([string]$Text) { Write-Host "> $Text" -ForegroundColor Cyan }

function Test-Url([string]$Url) {
    try { return (Invoke-WebRequest -UseBasicParsing -Uri $Url -TimeoutSec 5).StatusCode -eq 200 } catch { return $false }
}

# Portu dinleyen süreç (yoksa $null). Bu projeye ait değilse Ours = $false.
function Get-PortOwner([int]$Port) {
    $c = Get-NetTCPConnection -State Listen -LocalPort $Port -ErrorAction SilentlyContinue | Select-Object -First 1
    if (-not $c) { return $null }
    $p = Get-CimInstance Win32_Process -Filter "ProcessId=$($c.OwningProcess)"
    $text = "$($p.ExecutablePath) $($p.CommandLine)"
    [pscustomobject]@{ Name = $p.Name; Ours = $text.IndexOf("$root\", [StringComparison]::OrdinalIgnoreCase) -ge 0 }
}

# Komutu kendi penceresinde açar. Pencere başlığı stop-demo.ps1'in pencereyi tanıması için kullanılır.
function Start-DemoWindow([string]$Title, [string]$Folder, [string]$Command) {
    $dir = $Folder.Replace("'", "''")
    $inner = "`$Host.UI.RawUI.WindowTitle = '$Title'; Set-Location -LiteralPath '$dir'; $Command"
    Start-Process powershell.exe -ArgumentList "-NoProfile -NoExit -Command `"$inner`""
}

function Wait-Ready([string]$Name, [string]$Url, [int]$Seconds = 120) {
    $until = (Get-Date).AddSeconds($Seconds)
    while ((Get-Date) -lt $until) {
        if (Test-Url $Url) { Write-Host "  $Name hazır." -ForegroundColor Green; return }
        Start-Sleep -Seconds 1
    }
    throw "$Name $Seconds saniyede açılmadı. '$Name' penceresindeki hata mesajına bakın."
}

Push-Location $root
try {
    Write-Step 'Gereksinimler denetleniyor'
    foreach ($tool in 'docker', 'dotnet', 'npm.cmd') {
        if (-not (Get-Command $tool -ErrorAction SilentlyContinue)) {
            throw "'$tool' bulunamadı. Kurulum: README -> 'Lokal kurulum (Windows + VS Code)'. Yeni kurduysanız yeni bir PowerShell penceresi açın."
        }
    }
    # Windows PowerShell 5.1, 'Stop' modunda yerel programların hata çıktısını istisnaya çevirir; yalnızca çıkış koduna bakılır.
    $ErrorActionPreference = 'Continue'
    docker info *> $null
    $dockerOk = $LASTEXITCODE -eq 0
    $ErrorActionPreference = 'Stop'
    if (-not $dockerOk) {
        throw "Docker Desktop çalışmıyor. Başlat menüsünden Docker Desktop'ı açın, 'Engine running' yazısını bekleyin ve betiği yeniden çalıştırın."
    }
    if (-not (Test-Path .env)) {
        throw '.env dosyası yok. Repo kökünde şunu çalıştırın: Copy-Item .env.example .env'
    }

    $api = Get-PortOwner 5080
    $web = Get-PortOwner 5173
    foreach ($x in @{ Port = 5080; Owner = $api }, @{ Port = 5173; Owner = $web }) {
        if ($x.Owner -and -not $x.Owner.Ours) { throw "$($x.Port) portunu başka bir program kullanıyor ($($x.Owner.Name)). Onu kapatıp yeniden deneyin." }
    }
    if ($Reset -and $api) { throw 'API açıkken demo verisi sıfırlanamaz. Önce scripts\stop-demo.ps1 çalıştırın.' }

    Write-Step 'SQL Server ve Mailpit başlatılıyor (ilk seferde birkaç dakika sürebilir)'
    docker compose up -d --wait sqlserver mailpit
    if ($LASTEXITCODE -ne 0) { throw 'SQL Server veya Mailpit başlamadı. Ayrıntı: docker compose logs sqlserver mailpit' }

    if (-not $api) {
        Write-Step 'API derleniyor'
        dotnet build backend/src/PlanMi.Api --nologo -v q
        if ($LASTEXITCODE -ne 0) { throw 'API derlenemedi (yukarıdaki hataya bakın).' }
    }
    if ($Reset) {
        Write-Step 'Demo kliniği sıfırdan kuruluyor'
        dotnet run --no-build --project backend/src/PlanMi.Api -- seed-demo
        if ($LASTEXITCODE -ne 0) { throw 'Demo verisi kurulamadı (yukarıdaki hataya bakın).' }
    }
    if (-not $web -and -not (Test-Path frontend/node_modules)) {
        Write-Step 'Web paketleri kuruluyor (yalnızca ilk sefer)'
        npm.cmd ci --prefix frontend --no-fund
        if ($LASTEXITCODE -ne 0) { throw 'Web paketleri kurulamadı (yukarıdaki hataya bakın).' }
    }

    Write-Step 'API ve web açılıyor'
    if (-not $api) { Start-DemoWindow 'PlanMi Demo API' $root 'dotnet run --no-build --project backend/src/PlanMi.Api' }
    if (-not $web) { Start-DemoWindow 'PlanMi Demo Web' "$root\frontend" 'npm.cmd run dev' }
    Wait-Ready 'PlanMi Demo API' $apiUrl
    Wait-Ready 'PlanMi Demo Web' $webUrl

    if (-not (Test-Url 'http://localhost:5080/api/v1/public/clinics/demo')) {
        Write-Warning 'Demo kliniği bulunamadı. Kurmak için: scripts\stop-demo.ps1, ardından scripts\start-demo.ps1 -Reset'
    }
    Start-Process $demoUrl

    Write-Host ''
    Write-Host 'Demo hazır.' -ForegroundColor Green
    Write-Host "  Tanıtım sayfası : $demoUrl"
    Write-Host '  Panel           : http://localhost:5173/login'
    Write-Host '  E-postalar      : http://localhost:8025'
    Write-Host '  Kapatmak için   : scripts\stop-demo.ps1'
}
catch {
    Write-Host "HATA: $($_.Exception.Message)" -ForegroundColor Red
    exit 1
}
finally { Pop-Location }
