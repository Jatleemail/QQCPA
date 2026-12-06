<#
.SYNOPSIS
    Publish QQCPA.FileServer and deploy it to 152.136.255.177 as Windows service QQCPAFileServer.

.DESCRIPTION
    Steps: stop local process (locks exe) -> self-contained publish -> copy
    appsettings.local.json (COS/DingTalk secrets, gitignored) -> zip upload ->
    sc create/update auto-start service with crash restart -> verify health.

    Re-run after a code change = overwrite files and restart the service.
    Requires $env:QQCPA_SSH_PW (or interactive prompt).
#>
$ErrorActionPreference = 'Stop'
. "$PSScriptRoot/ssh-lib.ps1"

$root      = Split-Path -Parent $PSScriptRoot
$project   = Join-Path $root 'QQCPA.FileServer'
$publishDir = Join-Path $root 'artifacts\fileserver'
$remoteDir  = 'C:\QQCPA\FileServer'
$serviceName = 'QQCPAFileServer'

# ---- 1. Local process must be stopped (runtime locks the exe) ----
if (Get-Process QQCPA.FileServer -ErrorAction SilentlyContinue) {
    throw 'QQCPA.FileServer is running locally; stop it first (locks the exe).'
}

# ---- 2. Publish ----
Write-Host '[build] dotnet publish QQCPA.FileServer (self-contained win-x64)' -ForegroundColor Cyan
& dotnet publish $project -c Release -r win-x64 --self-contained -o $publishDir
if ($LASTEXITCODE -ne 0) { throw 'dotnet publish failed' }

# ---- 3. Secrets ----
$localJson = Join-Path $project 'appsettings.local.json'
if (-not (Test-Path $localJson)) { throw "missing $localJson (COS/DingTalk secrets)" }
Copy-Item $localJson (Join-Path $publishDir 'appsettings.local.json') -Force

$exe = Join-Path $publishDir 'QQCPA.FileServer.exe'
if (-not (Test-Path $exe)) { throw "publish output missing QQCPA.FileServer.exe" }

# ---- 4. Stop service, upload, install, start ----
$session = New-QQCPASession
try {
    # The running service locks its DLLs: stop and remove it BEFORE overwriting files.
    Invoke-RemoteCommand $session 'STOP SERVICE' @"
`$svc = Get-Service -Name '$serviceName' -ErrorAction SilentlyContinue
if (`$svc) {
    Stop-Service -Name '$serviceName' -Force
    & sc.exe delete '$serviceName' | Out-Null
    Start-Sleep -Seconds 3
}
'service stopped/removed'
"@

    Send-Directory $session $publishDir $remoteDir

    Invoke-RemoteCommand $session 'SERVICE INSTALL' @"
& sc.exe create '$serviceName' binPath= '$remoteDir\QQCPA.FileServer.exe' start= auto displayname= 'QQCPA FileServer' | Out-Null
& sc.exe failure '$serviceName' reset= 86400 actions= restart/60000/restart/60000/restart/60000 | Out-Null
Start-Service -Name '$serviceName'
Start-Sleep -Seconds 5
`$svc = Get-Service -Name '$serviceName'
if (`$svc.Status -ne 'Running') { throw "service did not start: `$(`$svc.Status)" }
`$svc | Select-Object Name, Status | Format-Table -AutoSize | Out-String
"@

    Invoke-RemoteCommand $session 'REMOTE HEALTH' @'
$resp = Invoke-RestMethod -Uri 'http://localhost:5000/healthz' -TimeoutSec 10
$resp | ConvertTo-Json -Compress
'@
}
finally {
    Remove-SSHSession -SessionId $session.SessionId | Out-Null
}

# ---- 5. External health from this machine ----
Start-Sleep -Seconds 2
$health = curl.exe -s -m 10 http://152.136.255.177:5000/healthz
Write-Host "===== EXTERNAL HEALTH =====" -ForegroundColor Cyan
Write-Host $health
if ($health -notmatch 'ok') { throw 'external health check failed' }
