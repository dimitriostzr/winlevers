<#
.SYNOPSIS
    Builds WinLevers and starts it.

.DESCRIPTION
    Builds WinLevers.App for this machine's processor, ARM64 or x64, and starts
    it, the same as pressing F5 in Visual Studio but without opening it. Needs
    the .NET 10 SDK.

    Refuses to build while WinLevers is already running from this folder: the
    build cannot replace an exe that is in use, and closing the app for you
    could interrupt a batch half way.

.EXAMPLE
    ./run.ps1
    ./run.ps1 -NoBuild
    ./run.ps1 -Configuration Debug
#>
[CmdletBinding()]
param(
    # Start the last build without building again.
    [switch] $NoBuild,

    # Release by default: a Debug build carries XAML diagnostics and
    # unoptimised code into every layout pass, which makes resizing the
    # window noticeably slower. Pass -Configuration Debug to debug.
    [ValidateSet('Debug', 'Release')]
    [string] $Configuration = 'Release'
)

$ErrorActionPreference = 'Stop'
$root = $PSScriptRoot
$app = Join-Path $root 'src\WinLevers.App'

# The OS architecture, not the process's: an x64 PowerShell running under
# emulation on an Arm machine would otherwise build an x64 app for it.
if ([System.Runtime.InteropServices.RuntimeInformation]::OSArchitecture -eq 'Arm64') {
    $platform = 'ARM64'
    $rid = 'win-arm64'
}
else {
    $platform = 'x64'
    $rid = 'win-x64'
}

$binRoot = Join-Path $app "bin\$Configuration"

function Find-Exe {
    if (-not (Test-Path $binRoot)) {
        return $null
    }

    Get-ChildItem $binRoot -Recurse -Filter 'WinLevers.App.exe' |
        Where-Object { $_.Directory.Name -eq $rid } |
        Sort-Object LastWriteTime -Descending |
        Select-Object -First 1
}

if (-not $NoBuild) {
    $running = Get-Process 'WinLevers.App' -ErrorAction SilentlyContinue |
        Where-Object { $_.Path -and $_.Path.StartsWith($binRoot, [System.StringComparison]::OrdinalIgnoreCase) }

    if ($running) {
        throw 'WinLevers is already running from this folder. Close it, then run this script again.'
    }

    Write-Host "Building WinLevers ($Configuration, $platform)..."
    dotnet build (Join-Path $app 'WinLevers.App.csproj') -c $Configuration -p:Platform=$platform -v quiet -nologo

    if ($LASTEXITCODE -ne 0) {
        throw "The build failed (exit code $LASTEXITCODE). The errors are listed above."
    }
}

$exe = Find-Exe

if (-not $exe) {
    throw "No $Configuration build for $platform yet. Run this script without -NoBuild."
}

Write-Host "Starting $($exe.FullName)"
Start-Process $exe.FullName
