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
# H5 browser download links must target the public FileServer (design section 6.2).
$fileServerPublic = 'http://152.136.255.177:5000'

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
if (-not $cfg.FileServer) { $cfg | Add-Member -NotePropertyName FileServer -NotePropertyValue ([pscustomobject]@{}) }
$cfg.FileServer | Add-Member -NotePropertyName PublicBaseUrl -NotePropertyValue $fileServerPublic -Force
$cfg | ConvertTo-Json -Depth 8 | Set-Content (Join-Path $publishDir 'appsettings.local.json') -Encoding UTF8
Write-Host "[config] App:PublicBaseUrl -> $publicBase"
Write-Host "[config] FileServer:PublicBaseUrl -> $fileServerPublic"

if (-not (Test-Path (Join-Path $publishDir 'QQCPA.Server.exe'))) {
    throw 'publish output missing QQCPA.Server.exe'
}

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
& sc.exe create '$serviceName' binPath= '$remoteDir\QQCPA.Server.exe' start= auto displayname= 'QQCPA Server' | Out-Null
& sc.exe failure '$serviceName' reset= 86400 actions= restart/60000/restart/60000/restart/60000 | Out-Null
Start-Service -Name '$serviceName'
Start-Sleep -Seconds 12
`$svc = Get-Service -Name '$serviceName'
if (`$svc.Status -ne 'Running') { throw "service did not start: `$(`$svc.Status)" }
`$svc | Select-Object Name, Status | Format-Table -AutoSize | Out-String
"@

    Invoke-RemoteCommand $session 'REMOTE PAGE' @'
$r = Invoke-WebRequest -Uri 'http://localhost:5002/login' -UseBasicParsing -TimeoutSec 15
if ($r.StatusCode -ne 200) { throw "login page returned $($r.StatusCode)" }
"login status: " + $r.StatusCode
'@

    # C1 guard: the deployed config must carry the public FileServer URL,
    # otherwise H5 download links point at the end user's own localhost.
    Invoke-RemoteCommand $session 'VERIFY PUBLIC BASES' @"
`$deployed = Get-Content '$remoteDir\appsettings.local.json' -Raw | ConvertFrom-Json
"App:PublicBaseUrl = " + `$deployed.App.PublicBaseUrl
"FileServer:PublicBaseUrl = " + `$deployed.FileServer.PublicBaseUrl
if (`$deployed.App.PublicBaseUrl -ne '$publicBase') { throw 'App:PublicBaseUrl mismatch on server' }
if (`$deployed.FileServer.PublicBaseUrl -ne '$fileServerPublic') { throw 'FileServer:PublicBaseUrl missing/wrong on server' }
"@
}
finally {
    Remove-SSHSession -SessionId $session.SessionId | Out-Null
}

Start-Sleep -Seconds 2
Write-Host '===== EXTERNAL PAGES =====' -ForegroundColor Cyan
$rootCode  = curl.exe -s -o NUL -w "%{http_code}" -m 10 http://152.136.255.177:5002/
$loginCode = curl.exe -s -o NUL -w "%{http_code}" -m 10 http://152.136.255.177:5002/login
Write-Host "root: $rootCode"
Write-Host "login: $loginCode"
if ($loginCode -ne '200') { throw "external login page returned HTTP $loginCode" }
