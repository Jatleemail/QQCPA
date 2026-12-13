# Smoke test for tools/ssh-lib.ps1: connect, run one remote command, disconnect.
# Requires $env:QQCPA_SSH_PW (or interactive prompt).
$ErrorActionPreference = 'Stop'
. "$PSScriptRoot/ssh-lib.ps1"

$s = New-QQCPASession
try {
    $r = Invoke-RemoteCommand $s 'SMOKE' 'hostname'
    if ($r.ExitStatus -ne 0 -or -not $r.Output) { throw 'smoke: remote command failed' }
    Write-Host 'smoke: OK'
}
finally {
    Remove-SSHSession -SessionId $s.SessionId | Out-Null
}
