<#
.SYNOPSIS
    Publish QQCPA.Server and deploy it to 152.136.255.177 as Windows service QQCPAServer.

.DESCRIPTION
    Self-contained net10 publish -> copy appsettings.local.json with
    App:PublicBaseUrl rewritten to the public H5 entry -> zip upload ->
    sc create/update auto-start service -> verify login page on :5002.

    Requires $env:QQCPA_SSH_PW (or interactive prompt).
#>
$ErrorActionPreference = 'Stop'
. "$PSScriptRoot/ssh-lib.ps1"

$root       = Split-Path -Parent $PSScriptRoot
$project    = Join-Path $root 'QQCPA.Server'
$publishDir = Join-Path $root 'artifacts\server'
$remoteDir  = 'C:\QQCPA\Server'
$serviceName = 'QQCPAServer'
$publicBase = 'http://152.136.255.177:5002'

if (Get-Process QQCPA.Server -ErrorAction SilentlyContinue) {
    throw 'QQCPA.Server is running locally; stop it first (locks the exe).'
}

Write-Host '[build] dotnet publish QQCPA.Server (self-contained win-x64)' -ForegroundColor Cyan
& dotnet publish $project -c Release -r win-x64 --self-contained -o $publishDir
if ($LASTEXITCODE -ne 0) { throw 'dotnet publish failed' }

# Secrets: keep everything, only rewrite the public base URL for this deployment.
$localJson = Join-Path $project 'appsettings.local.json'
if (-not (Test-Path $localJson)) { throw "missing $localJson (DingTalk secrets)" }
$cfg = Get-Content $localJson -Raw | ConvertFrom-Json
if (-not $cfg.App) { $cfg | Add-Member -NotePropertyName App -NotePropertyValue ([pscustomobject]@{}) }
$cfg.App | Add-Member -NotePropertyName PublicBaseUrl -NotePropertyValue $publicBase -Force
$cfg | ConvertTo-Json -Depth 8 | Set-Content (Join-Path $publishDir 'appsettings.local.json') -Encoding UTF8
Write-Host "[config] App:PublicBaseUrl -> $publicBase"

if (-not (Test-Path (Join-Path $publishDir 'QQCPA.Server.exe'))) {
    throw 'publish output missing QQCPA.Server.exe'
}

$session = New-QQCPASession
try {
    Send-Directory $session $publishDir $remoteDir

    Invoke-RemoteCommand $session 'SERVICE INSTALL' @"
`$svc = Get-Service -Name '$serviceName' -ErrorAction SilentlyContinue
if (`$svc) {
    Stop-Service -Name '$serviceName' -Force -ErrorAction SilentlyContinue
    & sc.exe delete '$serviceName' | Out-Null
    Start-Sleep -Seconds 3
}
& sc.exe create '$serviceName' binPath= '$remoteDir\QQCPA.Server.exe' start= auto displayname= 'QQCPA Server' | Out-Null
& sc.exe failure '$serviceName' reset= 86400 actions= restart/60000/restart/60000/restart/60000 | Out-Null
Start-Service -Name '$serviceName'
Start-Sleep -Seconds 12
(Get-Service -Name '$serviceName') | Select-Object Name, Status | Format-Table -AutoSize | Out-String
"@

    Invoke-RemoteCommand $session 'REMOTE PAGE' @'
$r = Invoke-WebRequest -Uri 'http://localhost:5002/login' -UseBasicParsing -TimeoutSec 15
"login status: " + $r.StatusCode
'@
}
finally {
    Remove-SSHSession -SessionId $session.SessionId | Out-Null
}

Start-Sleep -Seconds 2
Write-Host '===== EXTERNAL PAGES =====' -ForegroundColor Cyan
Write-Host ("root: " + (curl.exe -s -o NUL -w "%{http_code}" -m 10 http://152.136.255.177:5002/))
Write-Host ("login: " + (curl.exe -s -o NUL -w "%{http_code}" -m 10 http://152.136.255.177:5002/login))
