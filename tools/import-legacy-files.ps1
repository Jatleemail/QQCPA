<#
.SYNOPSIS
    把老服务器 Upload 目录导入 FileServer 当前存储后端（Cos 或 Local）。

.DESCRIPTION
    开关与根由 FileServer 目录的 storage.json 决定；本脚本只负责调用
    QQCPA.CosMigrator import，并原样透传退出码。
    部署机上先把 migrator 发布到 C:\QQCPA\Tools：
      dotnet publish QQCPA.CosMigrator -c Release -o C:\QQCPA\Tools

.EXAMPLE
    .\import-legacy-files.ps1 -SourceRoot D:\LegacyUpload -Conn "Server=localhost;Database=sagelightdb;..." -DryRun
#>
param(
    [Parameter(Mandatory = $true)][string]$SourceRoot,
    [Parameter(Mandatory = $true)][string]$Conn,
    [string]$MigratorExe = 'C:\QQCPA\Tools\QQCPA.CosMigrator.exe',
    [string]$FileServerDir = 'C:\QQCPA\FileServer',
    [string]$Report = 'file-migration-report.csv',
    [switch]$Move,
    [switch]$DryRun,
    [switch]$IncludeRoot,
    [switch]$NoIncludeRoot
)
$ErrorActionPreference = 'Stop'

$storagePath = Join-Path $FileServerDir 'storage.json'
$mode = 'Cos'
if (Test-Path $storagePath) {
    $cfg = Get-Content $storagePath -Raw | ConvertFrom-Json
    if ($cfg.Storage -and $cfg.Storage.Mode) { $mode = [string]$cfg.Storage.Mode }
}
Write-Host "存储模式: $mode（以 FileServer 的 storage.json 为准）"

$migratorArgs = @(
    'import',
    '--fileserver-dir', $FileServerDir,
    '--source-root', $SourceRoot,
    '--dest', 'auto',
    '--conn', $Conn,
    '--report', $Report
)
if ($Move) { $migratorArgs += '--move' }
if ($DryRun) { $migratorArgs += '--dry-run' }
# 导入器默认 includeRoot=true；-NoIncludeRoot 显式关闭，-IncludeRoot 保留为兼容写法。
if ($NoIncludeRoot) { $migratorArgs += '--no-include-root' }
elseif ($IncludeRoot) { $migratorArgs += '--include-root' }

& $MigratorExe @migratorArgs
exit $LASTEXITCODE
