<#
.SYNOPSIS
    Shared SSH deployment helpers for QQCPA server 152.136.255.177.

.DESCRIPTION
    Dot-source this file from deployment scripts:
        . "$PSScriptRoot/ssh-lib.ps1"

    Credentials are never stored here. Resolution order for the password:
        1. -Password parameter
        2. $env:QQCPA_SSH_PW
        3. interactive Read-Host prompt

    All remote PowerShell is delivered base64-encoded (-EncodedCommand) to
    avoid quote-mangling and GBK decoding problems on the wire.

    Requires: Posh-SSH module (Install-Module Posh-SSH -Scope CurrentUser).
#>

$ErrorActionPreference = 'Stop'

$script:QQCPA_SERVER = '152.136.255.177'
$script:QQCPA_SSH_USER = 'Administrator'

function Get-QQCPACredential {
    param([string]$User = $script:QQCPA_SSH_USER, [string]$Password)

    if ([string]::IsNullOrEmpty($Password)) { $Password = $env:QQCPA_SSH_PW }
    if ([string]::IsNullOrEmpty($Password)) {
        $secure = Read-Host -Prompt "Password for $User@$($script:QQCPA_SERVER)" -AsSecureString
    }
    else {
        $secure = ConvertTo-SecureString $Password -AsPlainText -Force
    }
    New-Object System.Management.Automation.PSCredential($User, $secure)
}

function New-QQCPASession {
    param(
        [string]$ComputerName = $script:QQCPA_SERVER,
        [string]$User = $script:QQCPA_SSH_USER,
        [string]$Password
    )
    if (-not (Get-Module -ListAvailable -Name Posh-SSH)) {
        throw 'Posh-SSH module not installed. Run: Install-Module Posh-SSH -Scope CurrentUser'
    }
    Import-Module Posh-SSH -ErrorAction Stop
    $cred = Get-QQCPACredential -User $User -Password $Password
    $session = New-SSHSession -ComputerName $ComputerName -Credential $cred -AcceptKey -Force
    if (-not $session) { throw "SSH connection to $ComputerName failed" }
    Write-Host "[ssh] connected to $ComputerName"
    return $session
}

function Invoke-RemoteCommand {
    <#
    .SYNOPSIS
        Run a PowerShell script text on the remote host, base64-encoded.
    #>
    param(
        [Parameter(Mandatory)] $Session,
        [Parameter(Mandatory)][string]$Label,
        [Parameter(Mandatory)][string]$Script,
        [int]$TimeoutSeconds = 120,
        [switch]$AllowFailure
    )
    Write-Host "===== $Label =====" -ForegroundColor Cyan
    # Remote scripts run with Stop so a failed cmdlet aborts instead of
    # continuing (the class of bug that once hid a failed Expand-Archive).
    $wrapped = "`$ErrorActionPreference = 'Stop'`r`n" + $Script
    $b64 = [Convert]::ToBase64String([Text.Encoding]::Unicode.GetBytes($wrapped))
    $r = Invoke-SSHCommand -SessionId $Session.SessionId `
        -Command "powershell -NoProfile -ExecutionPolicy Bypass -EncodedCommand $b64" `
        -TimeOut $TimeoutSeconds
    if ($r.Output)  { $r.Output | ForEach-Object { Write-Host $_ } }
    if ($r.Error)   { $r.Error  | ForEach-Object { Write-Warning $_ } }
    if ($r.ExitStatus -ne 0) {
        if ($AllowFailure) { Write-Warning "$Label exited with $($r.ExitStatus)" }
        else { throw "$Label failed with exit code $($r.ExitStatus)" }
    }
    return $r
}

function Send-Directory {
    <#
    .SYNOPSIS
        Upload a local directory to a remote Windows path via zip + SCP.
    .DESCRIPTION
        Compresses the local directory (excluding *.pdb by default), copies the
        archive over SCP, expands it on the server with -Force (merge/overwrite),
        then deletes the remote archive.
    #>
    param(
        [Parameter(Mandatory)] $Session,
        [Parameter(Mandatory)][string]$LocalDir,
        [Parameter(Mandatory)][string]$RemoteDir,
        [string[]]$ExcludeExtensions = @('*.pdb')
    )
    if (-not (Test-Path $LocalDir)) { throw "Local directory not found: $LocalDir" }

    $stamp = Get-Date -Format 'yyyyMMddHHmmss'
    $zipName = "qqcpa-upload-$stamp.zip"
    $localZip = Join-Path $env:TEMP $zipName
    if (Test-Path $localZip) { Remove-Item $localZip -Force }

    Write-Host "[upload] compressing $LocalDir ..."
    if (-not (Get-ChildItem -Path $LocalDir -Recurse -File)) { throw "Nothing to upload from $LocalDir" }

    # Stage with robocopy so excluded files are dropped while every
    # subdirectory (culture satellite folders etc.) keeps its structure.
    $staging = Join-Path $env:TEMP "qqcpa-stage-$stamp"
    if (Test-Path $staging) { Remove-Item $staging -Recurse -Force }
    $xf = @($ExcludeExtensions | ForEach-Object { "/XF"; $_ })
    & robocopy $LocalDir $staging /E @xf /NFL /NDL /NJH /NJS /NP | Out-Null
    if ($LASTEXITCODE -gt 7) { throw "robocopy staging failed with exit code $LASTEXITCODE" }
    Compress-Archive -Path (Join-Path $staging '*') -DestinationPath $localZip -CompressionLevel Optimal
    Remove-Item $staging -Recurse -Force -ErrorAction SilentlyContinue
    $sizeMb = [math]::Round((Get-Item $localZip).Length / 1MB, 1)
    Write-Host "[upload] archive $sizeMb MB -> $RemoteDir"

    # SCP path format is /C/... ; make sure the remote directory exists first.
    $remoteWin = $RemoteDir.TrimEnd('\')
    $remoteWinParent = Split-Path -Parent $remoteWin
    $remoteUnixParent = '/' + $remoteWinParent.Replace('\', '/').TrimStart('/')
    Invoke-RemoteCommand $Session 'mkdir' "New-Item -ItemType Directory -Force -Path '$RemoteDir' | Out-Null; 'ok'" | Out-Null

    $cred = Get-QQCPACredential
    Set-SCPItem -ComputerName $Session.Host -Credential $cred -Path $localZip `
        -Destination $remoteUnixParent -AcceptKey -ErrorAction Stop | Out-Null

    # SCP placed the archive in the parent directory (Destination = parent).
    $remoteZip = Join-Path $remoteWinParent $zipName
    Invoke-RemoteCommand $Session 'expand' @"
New-Item -ItemType Directory -Force -Path '$RemoteDir' | Out-Null
& "$env:SystemRoot\System32\tar.exe" -xf '$remoteZip' -C '$RemoteDir'
if (`$LASTEXITCODE -ne 0) { throw "tar extraction failed with `$LASTEXITCODE" }
Remove-Item '$remoteWinParent\qqcpa-upload-*.zip' -Force -ErrorAction SilentlyContinue
(Get-ChildItem '$RemoteDir' -File | Measure-Object).Count
"@ -TimeoutSeconds 300 | Out-Null

    Remove-Item $localZip -Force -ErrorAction SilentlyContinue
    Write-Host "[upload] done"
}
