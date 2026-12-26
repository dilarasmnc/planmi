<#
.SYNOPSIS
  Yerel demoyu kapatır: API, web ve Docker konteynerleri (SQL Server, Mailpit). Veritabanı verisi silinmez.
.EXAMPLE
  powershell -ExecutionPolicy Bypass -File scripts\stop-demo.ps1
#>
[CmdletBinding()]
param()

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot

function Write-Step([string]$Text) { Write-Host "> $Text" -ForegroundColor Cyan }

# Portu dinleyen ve bu projeye ait olan süreç (yoksa veya başka bir programsa $null).
function Get-OurListener([int]$Port) {
    $c = Get-NetTCPConnection -State Listen -LocalPort $Port -ErrorAction SilentlyContinue | Select-Object -First 1
    if (-not $c) { return $null }
    $p = Get-CimInstance Win32_Process -Filter "ProcessId=$($c.OwningProcess)"
    $text = "$($p.ExecutablePath) $($p.CommandLine)"
    if ($text.IndexOf("$root\", [StringComparison]::OrdinalIgnoreCase) -ge 0) { return $p }
    Write-Warning "$Port portunu başka bir program kullanıyor ($($p.Name)); ona dokunulmadı."
    return $null
}

# start-demo.ps1'in bu klasör için açtığı pencere.
function Get-DemoWindow([string]$Title) {
    $dir = $root.Replace("'", "''")
    Get-CimInstance Win32_Process -Filter "Name='powershell.exe'" | Where-Object {
        $_.ProcessId -ne $PID -and $_.CommandLine -like '*-NoProfile -NoExit -Command*' -and
        $_.CommandLine.Contains("WindowTitle = '$Title'; Set-Location -LiteralPath '$dir")
    }
}

# Pencereye Ctrl+C gönderir. Kendi konsolumuzdan ayrılmamak için ayrı, gizli bir süreçte yapılır.
function Send-CtrlC([int]$ProcessId) {
    $code = @"
Add-Type -Namespace PlanMi -Name Con -MemberDefinition '
[DllImport("kernel32.dll")] public static extern bool FreeConsole();
[DllImport("kernel32.dll")] public static extern bool AttachConsole(uint id);
[DllImport("kernel32.dll")] public static extern bool SetConsoleCtrlHandler(IntPtr h, bool add);
[DllImport("kernel32.dll")] public static extern bool GenerateConsoleCtrlEvent(uint e, uint group);'
[void][PlanMi.Con]::FreeConsole()
if (-not [PlanMi.Con]::AttachConsole($ProcessId)) { exit 1 }
[void][PlanMi.Con]::SetConsoleCtrlHandler([IntPtr]::Zero, `$true)
[void][PlanMi.Con]::GenerateConsoleCtrlEvent(0, 0)
Start-Sleep -Milliseconds 500
"@
    $encoded = [Convert]::ToBase64String([Text.Encoding]::Unicode.GetBytes($code))
    Start-Process powershell.exe -WindowStyle Hidden -Wait -ArgumentList "-NoProfile -EncodedCommand $encoded"
}

function Stop-DemoPart([string]$Name, [int]$Port, [string]$Title) {
    $windows = @(Get-DemoWindow $Title)
    $listener = Get-OurListener $Port
    if (-not $windows -and -not $listener) { Write-Host "  $Name zaten kapalı."; return }

    # Önce Ctrl+C ile düzgün kapanış; en fazla 10 saniye beklenir.
    foreach ($w in $windows) { Send-CtrlC $w.ProcessId }
    if ($windows -and $listener) {
        for ($i = 0; $i -lt 20 -and (Get-Process -Id $listener.ProcessId -ErrorAction SilentlyContinue); $i++) { Start-Sleep -Milliseconds 500 }
    }
    # Pencereyi ve kalan alt süreçlerini kapat.
    foreach ($w in $windows) { & "$env:SystemRoot\System32\taskkill.exe" /PID $w.ProcessId /T /F | Out-Null }
    # Elle (pencere dışında) başlatılmışsa yalnızca bu projeye ait süreç kapatılır.
    $listener = Get-OurListener $Port
    if ($listener) { Stop-Process -Id $listener.ProcessId -Force -ErrorAction SilentlyContinue }
    Write-Host "  $Name kapatıldı." -ForegroundColor Green
}

Push-Location $root
try {
    Write-Step 'API ve web kapatılıyor'
    Stop-DemoPart 'API' 5080 'PlanMi Demo API'
    Stop-DemoPart 'Web' 5173 'PlanMi Demo Web'

    Write-Step 'SQL Server ve Mailpit durduruluyor (veriler korunur)'
    $dockerOk = $false
    if (Get-Command docker -ErrorAction SilentlyContinue) {
        $ErrorActionPreference = 'Continue'   # 5.1: yerel programın hata çıktısı istisna olmasın
        docker info *> $null
        $dockerOk = $LASTEXITCODE -eq 0
        $ErrorActionPreference = 'Stop'
    }
    if ($dockerOk) {
        # İmajın başlatma betiği Docker'ın kapanma sinyalini SQL Server'a iletmez (sonunda zorla sonlandırılır). Bu yüzden sinyal
        # doğrudan SQL Server'a gönderilir ve düzgün kapanması en fazla 30 saniye beklenir.
        if (docker compose ps -q --status running sqlserver) {
            docker compose exec -T sqlserver pkill -TERM -x sqlservr
            for ($i = 0; $i -lt 30 -and (docker compose ps -q --status running sqlserver); $i++) { Start-Sleep -Seconds 1 }
        }
        # Bilerek 'stop': 'down -v' veritabanını silerdi.
        docker compose stop sqlserver mailpit
        if ($LASTEXITCODE -ne 0) { throw 'Konteynerler durdurulamadı (yukarıdaki hataya bakın).' }
    }
    else { Write-Host '  Docker Desktop kapalı; konteynerler zaten çalışmıyor.' }

    Write-Host ''
    Write-Host 'Demo kapatıldı. Veritabanı verisi duruyor; yeniden açmak için: scripts\start-demo.ps1' -ForegroundColor Green
}
catch {
    Write-Host "HATA: $($_.Exception.Message)" -ForegroundColor Red
    exit 1
}
finally { Pop-Location }
