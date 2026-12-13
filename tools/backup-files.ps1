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

# 与 StorageSettings.Load 的默认值保持一致；Knowledge 未覆盖时跟随 FTP 根。
$ftp = if ($cfg.FtpServer.RootPath) { $cfg.FtpServer.RootPath } else { 'C:\QQCPA_Files' }
$knowledge = if ($cfg.Knowledge.RootPath) { $cfg.Knowledge.RootPath } else { $ftp }
$project = if ($cfg.ProjectFiles.RootPath) { $cfg.ProjectFiles.RootPath } else { 'C:\QQCPA_ProjectFiles' }
$chat = if ($cfg.Chat.RootPath) { $cfg.Chat.RootPath } else { 'C:\QQCPA_ChatFiles' }
$legacy = if ($cfg.Storage.LegacyRoot) { $cfg.Storage.LegacyRoot } else { 'C:\QQCPA_LegacyFiles' }

$roots = @($ftp, $knowledge, $project, $chat, $legacy) |
    Where-Object { $_ } | Select-Object -Unique
if (@($roots).Count -eq 0) {
    throw 'storage.json 未提供任何数据根，拒绝空备份'
}

New-Item -ItemType Directory -Force $Target | Out-Null
$log = Join-Path $Target 'backup.log'
$bad = $false

foreach ($root in $roots) {
    if (-not (Test-Path $root)) {
        Write-Warning "根不存在，备份不完整: $root"
        $bad = $true
        continue
    }
    $dest = Join-Path $Target (Split-Path $root -Leaf)
    & robocopy $root $dest /E /R:1 /W:1 /NP /LOG+:$log
    if ($LASTEXITCODE -ge 8) { $bad = $true }
}

if ($bad) { exit 1 }
exit 0
