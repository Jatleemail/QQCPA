<#
.SYNOPSIS
    Upload Velopack release artifacts to the IIS feed on 152.136.255.177.

.DESCRIPTION
    Uploads artifacts/releases/* (merged/overwrite) to C:\inetpub\qqcpa-releases,
    then keeps only the newest 3 package versions (nupkg/delta) on the server.
    releases.win.json and Setup.exe are never pruned.

    Requires $env:QQCPA_SSH_PW (or interactive prompt).
#>
$ErrorActionPreference = 'Stop'
. "$PSScriptRoot/ssh-lib.ps1"

$root       = Split-Path -Parent $PSScriptRoot
$releaseDir = Join-Path $root 'artifacts\releases'
$remoteDir  = 'C:\inetpub\qqcpa-releases'
$keepVersions = 3

if (-not (Test-Path $releaseDir)) { throw "missing $releaseDir - run tools/pack-client.ps1 first" }
if (-not (Test-Path (Join-Path $releaseDir 'releases.win.json'))) {
    throw 'releases.win.json missing in artifacts - pack did not complete'
}

$session = New-QQCPASession
try {
    Send-Directory $session $releaseDir $remoteDir

    # Keep only the newest N versions of package files (version embedded in name).
    Invoke-RemoteCommand $session 'PRUNE OLD PACKAGES' @"
`$files = Get-ChildItem '$remoteDir' -File | Where-Object { `$_.Name -match '^QQCPA-(\d+(\.\d+)*)-.*\.(nupkg|delta\.nupkg)$' }
`$versions = `$files | ForEach-Object { `$_.Name -replace '^QQCPA-(\d+(\.\d+)*)-.*$', '`$1' } |
    Sort-Object { [version]`$_ } -Unique -Descending
`$stale = `$versions | Select-Object -Skip $keepVersions
foreach (`$v in `$stale) {
    Get-ChildItem '$remoteDir' -File | Where-Object { `$_.Name -like "QQCPA-`$v-*" } | Remove-Item -Force
    Write-Output "pruned version `$v"
}
Write-Output ("kept versions: " + ((`$versions | Select-Object -First $keepVersions) -join ', '))
"@
}
finally {
    Remove-SSHSession -SessionId $session.SessionId | Out-Null
}

Write-Host '===== FEED CHECK =====' -ForegroundColor Cyan
$code = curl.exe -s -o NUL -w "%{http_code}" -m 15 http://152.136.255.177/qqcpa-releases/releases.win.json
Write-Host "releases.win.json: $code"
if ($code -ne '200') { throw "feed not served: HTTP $code" }
$json = curl.exe -s -m 15 http://152.136.255.177/qqcpa-releases/releases.win.json
Write-Host $json
