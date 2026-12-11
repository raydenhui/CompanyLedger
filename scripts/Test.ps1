<#
.SYNOPSIS
    Runs the CompanyLedger unit tests.

.PARAMETER Configuration
    Build configuration. Defaults to Release so linked devPlugins Debug output is untouched.

.PARAMETER Filter
    Optional xUnit filter, for example "FullyQualifiedName~LocalLedgerStore".

.EXAMPLE
    pwsh -File scripts/Test.ps1
#>
[CmdletBinding()]
param(
    [ValidateSet('Debug', 'Release')]
    [string]$Configuration = 'Release',

    [string]$Filter = ''
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

$repoRoot = Split-Path -Parent $PSScriptRoot
$solution = Join-Path $repoRoot 'CompanyLedger.sln'

if (-not (Test-Path -LiteralPath $solution)) {
    throw "Solution not found at $solution"
}

if ($Filter) {
    Write-Host "Running tests matching: $Filter"
}
else {
    Write-Host 'Running all tests.'
}

$arguments = @('test', $solution, '-c', $Configuration)
if ($Filter) {
    $arguments += @('--filter', $Filter)
}

& dotnet @arguments
if ($LASTEXITCODE -ne 0) {
    throw "Tests failed with exit code $LASTEXITCODE."
}

Write-Host ''
Write-Host 'All tests passed.'
