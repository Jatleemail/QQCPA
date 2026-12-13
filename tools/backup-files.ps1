<#
.SYNOPSIS
    把 FileServer 的四个本地根备份到外置盘/NAS。

.DESCRIPTION
    Local 模式没有 COS 灾备副本，服务器本地盘是唯一副本；验收前应配置每日备份。
    根从 FileServer 目录的 storage.json 读取；robocopy 退出码 >= 8 视为失败。
#>
param(
    [Parameter(Mandatory = $true)][string]$Target,
    [string]$FileServerDir = 'C:\QQCPA\FileServer'
)
$ErrorActionPreference = 'Stop'

$storagePath = Join-Path $FileServerDir 'storage.json'
if (-not (Test-Path $storagePath)) { throw "缺少 $storagePath" }

$cfg = Get-Content $storagePath -Raw | ConvertFrom-Json
$roots = @(
    $cfg.FtpServer.RootPath,
    $cfg.ProjectFiles.RootPath,
    $cfg.Chat.RootPath,
    $cfg.Storage.LegacyRoot
) | Where-Object { $_ }

New-Item -ItemType Directory -Force $Target | Out-Null
$log = Join-Path $Target 'backup.log'
$bad = $false

foreach ($root in $roots) {
    if (-not (Test-Path $root)) {
        Write-Warning "跳过不存在的根: $root"
        continue
    }
    $dest = Join-Path $Target (Split-Path $root -Leaf)
    & robocopy $root $dest /E /R:1 /W:1 /NP /LOG+:$log
    if ($LASTEXITCODE -ge 8) { $bad = $true }
}

if ($bad) { exit 1 }
exit 0
