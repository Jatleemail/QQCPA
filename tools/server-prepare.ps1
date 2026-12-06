<#
.SYNOPSIS
    One-time preparation of the QQCPA server 152.136.255.177:
      1. enable SQL Server TCP/IP on port 1433 (registry + service restart)
      2. add Windows Firewall inbound rules for TCP 1433, 5000, 5002
      3. create the IIS release-feed directory /qqcpa-releases with MIME types

.NOTES
    Idempotent where practical; safe to re-run.
    Requires $env:QQCPA_SSH_PW (or interactive prompt).
#>
$ErrorActionPreference = 'Stop'
. "$PSScriptRoot/ssh-lib.ps1"

$session = New-QQCPASession
try {
    # ---- 1. SQL Server TCP/IP ----
    Invoke-RemoteCommand $session 'SQL TCP ENABLE' @'
$tcp = "HKLM:\SOFTWARE\Microsoft\Microsoft SQL Server\MSSQL17.MSSQLSERVER\MSSQLServer\SuperSocketNetLib\Tcp"
Set-ItemProperty -Path $tcp -Name Enabled -Value 1 -Type DWord
$ipAll = Join-Path $tcp "IPAll"
Set-ItemProperty -Path $ipAll -Name TcpPort -Value "1433" -Type String
Set-ItemProperty -Path $ipAll -Name TcpDynamicPorts -Value "" -Type String
Write-Output "registry: Enabled=$((Get-ItemProperty $tcp).Enabled) IPAll.TcpPort=$((Get-ItemProperty $ipAll).TcpPort)"
Restart-Service MSSQLSERVER -Force
Start-Sleep -Seconds 5
(Get-Service MSSQLSERVER).Status
'@

    # ---- 2. Windows Firewall ----
    Invoke-RemoteCommand $session 'FIREWALL RULES' @'
foreach ($p in 1433, 5000, 5002) {
    $name = "QQCPA TCP $p"
    $existing = netsh advfirewall firewall show rule name="$name" 2>$null
    if ($LASTEXITCODE -ne 0) {
        netsh advfirewall firewall add rule name="$name" dir=in action=allow protocol=TCP localport=$p | Out-Null
        Write-Output "added rule: $name"
    } else {
        Write-Output "rule exists: $name"
    }
}
netsh advfirewall firewall show rule name="QQCPA TCP 1433" | Select-String "Enabled|Direction|Action|LocalPort"
'@

    # ---- 3. IIS release feed ----
    Invoke-RemoteCommand $session 'IIS FEED DIR' @'
$dir = "C:\inetpub\qqcpa-releases"
New-Item -ItemType Directory -Force -Path $dir | Out-Null
$appcmd = "C:\Windows\System32\inetsrv\appcmd.exe"
$vdirs = & $appcmd list vdir
if (-not ($vdirs -match "qqcpa-releases")) {
    # add vdir takes /app.name (not /site.name - that fails with APP.NAME error)
    & $appcmd add vdir /app.name:"Default Web Site/" /path:/qqcpa-releases /physicalPath:$dir
    Write-Output "vdir added"
} else {
    Write-Output "vdir exists"
}
foreach ($ext in @(".nupkg", ".json")) {
    $mime = if ($ext -eq ".json") { "application/json" } else { "application/octet-stream" }
    & $appcmd set config "Default Web Site" /section:staticContent /+"[fileExtension='$ext',mimeType='$mime']" 2>$null | Out-Null
    Write-Output "mime ensured: $ext = $mime"
}
& $appcmd list vdir | Select-String "qqcpa-releases"
'@

    # ---- 4. Verify 1433 listening ----
    Invoke-RemoteCommand $session 'VERIFY 1433' @'
$line = netstat -ano | Select-String ":1433\s" | Select-Object -First 1
if ($line) { Write-Output $line.ToString() } else { Write-Output "1433 NOT LISTENING"; exit 1 }
'@
}
finally {
    Remove-SSHSession -SessionId $session.SessionId | Out-Null
}

# ---- 5. External verification from this machine ----
Write-Host '===== EXTERNAL 1433 CHECK =====' -ForegroundColor Cyan
$t = Test-NetConnection -ComputerName $script:QQCPA_SERVER -Port 1433 -WarningAction SilentlyContinue
Write-Host "1433 reachable: $($t.TcpTestSucceeded)"
