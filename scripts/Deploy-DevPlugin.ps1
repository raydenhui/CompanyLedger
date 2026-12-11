<#
.SYNOPSIS
    Builds CompanyLedger and links it into a Dalamud devPlugins folder.

.PARAMETER DevPluginPath
    Dalamud devPlugins directory configured under Experimental -> Dev Plugin Locations.

.PARAMETER Configuration
    Build configuration. Defaults to Debug.

.PARAMETER NoBuild
    Skip building and link the existing build output.

.EXAMPLE
    pwsh -File scripts/Deploy-DevPlugin.ps1 -DevPluginPath "$env:APPDATA\XIVLauncher\devPlugins"
#>
[CmdletBinding(SupportsShouldProcess)]
param(
    [Parameter(Mandatory)]
    [string]$DevPluginPath,

    [ValidateSet('Debug', 'Release')]
    [string]$Configuration = 'Debug',

    [switch]$NoBuild
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

$repoRoot = Split-Path -Parent $PSScriptRoot
$pluginDir = Join-Path $repoRoot 'src/CompanyLedger'
$linkPath = Join-Path $DevPluginPath 'CompanyLedger'

if (-not (Test-Path -LiteralPath $DevPluginPath -PathType Container)) {
    throw "Dev plugin folder not found: $DevPluginPath. Add it under Experimental -> Dev Plugin Locations first."
}

$build = -not $NoBuild
if ($build -and -not $PSCmdlet.ShouldProcess($repoRoot, "Build CompanyLedger ($Configuration)")) {
    $build = $false
}

if ($build) {
    try {
        & (Join-Path $PSScriptRoot 'Build.ps1') -Configuration $Configuration
    }
    catch {
        $running = Get-Process -Name 'ffxiv_dx11', 'ffxiv' -ErrorAction SilentlyContinue
        if ($running) {
            Write-Warning 'FFXIV is running. Close the game or unload CompanyLedger if a DLL is locked, then re-run or pass -NoBuild.'
        }
        throw
    }
}

$binDir = Join-Path $pluginDir "bin/$Configuration"
$dll = Get-ChildItem -LiteralPath $binDir -Recurse -Filter 'CompanyLedger.dll' -ErrorAction SilentlyContinue |
    Sort-Object LastWriteTime -Descending |
    Select-Object -First 1

if (-not $dll) {
    if ($WhatIfPreference) {
        Write-Host "What if: link $linkPath to the CompanyLedger build output"
        return
    }
    throw "CompanyLedger.dll was not found under $binDir. Build first or check -Configuration."
}

$target = $dll.Directory.FullName
Write-Host "Plugin output: $target"

$existing = Get-Item -LiteralPath $linkPath -Force -ErrorAction SilentlyContinue
if ($null -ne $existing) {
    if ($existing.LinkType -ne 'Junction') {
        throw "$linkPath already exists and is not a junction. Move or remove it, then re-run."
    }
    $existingTarget = @($existing.Target)[0]
    if ($existingTarget -ne $target) {
        throw "$linkPath points to $existingTarget, not $target. Remove it with: cmd /c rmdir `"$linkPath`""
    }
    Write-Host "Dev plugin already linked to $target"
}
elseif ($PSCmdlet.ShouldProcess($linkPath, "Create junction to $target")) {
    New-Item -ItemType Junction -Path $linkPath -Target $target | Out-Null
    Write-Host "Linked $linkPath -> $target"
}

Write-Host ''
Write-Host 'Reload the plugin in Dalamud, then run /cledger.'
