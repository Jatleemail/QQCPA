<#
.SYNOPSIS
    Publish QQCPA WPF client and build a Velopack release (Setup.exe + nupkg + feed json).

.DESCRIPTION
    Version comes from <Version> in QQCPA/QQCPA.csproj (single source of truth).
    Production config App.Release.config overwrites the published runtime config
    QQCPA.dll.config (NOT App.config - dotnet publish emits <AssemblyName>.dll.config).

    Output:
      artifacts/client-publish/    intermediate publish output
      artifacts/releases/          Setup.exe, QQCPA-<ver>-win-*.nupkg, releases.win.json
#>
$ErrorActionPreference = 'Stop'

$root       = Split-Path -Parent $PSScriptRoot
$csproj     = Join-Path $root 'QQCPA\QQCPA.csproj'
$publishDir = Join-Path $root 'artifacts\client-publish'
$releaseDir = Join-Path $root 'artifacts\releases'
$releaseCfg = Join-Path $root 'QQCPA\App.Release.config'

if (Get-Process QQCPA -ErrorAction SilentlyContinue) {
    throw 'QQCPA.exe is running; close it first (locks the exe).'
}

# ---- version from csproj ----
$m = Select-String -Path $csproj -Pattern '<Version>([^<]+)</Version>'
if (-not $m) { throw '<Version> not found in QQCPA.csproj' }
$version = $m.Matches[0].Groups[1].Value.Trim()
Write-Host "[pack] version $version" -ForegroundColor Cyan

# ---- publish ----
& dotnet publish (Join-Path $root 'QQCPA') -c Release -r win-x64 --self-contained -o $publishDir
if ($LASTEXITCODE -ne 0) { throw 'dotnet publish failed' }

# ---- production config overwrite (QQCPA.dll.config) ----
$targetCfg = Join-Path $publishDir 'QQCPA.dll.config'
if (-not (Test-Path $targetCfg)) { throw "published runtime config not found: $targetCfg" }
Copy-Item $releaseCfg $targetCfg -Force
if (-not (Select-String -Path $targetCfg -Pattern '152\.136\.255\.177' -Quiet)) {
    throw 'production config overwrite failed: server address missing in QQCPA.dll.config'
}
Write-Host '[pack] production config applied to QQCPA.dll.config'

# ---- Velopack pack ----
& vpk pack --packId QQCPA --packVersion $version --packDir $publishDir `
    --mainExe QQCPA.exe --packTitle 'QQCPA' --packAuthors '北京全企会计师事务所' `
    --outputDir $releaseDir --channel win
if ($LASTEXITCODE -ne 0) { throw 'vpk pack failed' }

Write-Host '===== RELEASE ARTIFACTS =====' -ForegroundColor Cyan
Get-ChildItem $releaseDir | Select-Object Name, @{n='MB';e={[math]::Round($_.Length/1MB,1)}} | Format-Table -AutoSize
