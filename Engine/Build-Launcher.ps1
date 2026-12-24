# Audion Dev Manager - compiles Start.exe from Engine\Launcher\Start.cs.
#
# csc.exe of .NET Framework 4 ships with every Windows 10/11, so the launcher needs no SDK; the icon of the
# program is embedded into it.

param([string]$Root = "")

$ErrorActionPreference = "Stop"
if ([string]::IsNullOrWhiteSpace($Root)) { $Root = (Resolve-Path (Join-Path $PSScriptRoot "..")).Path }

$csc = @(
    "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe",
    "$env:WINDIR\Microsoft.NET\Framework\v4.0.30319\csc.exe"
) | Where-Object { Test-Path -LiteralPath $_ } | Select-Object -First 1
if (-not $csc) { throw "csc.exe of .NET Framework 4 was not found." }

$source = Join-Path $Root "Engine\Launcher\Start.cs"
$icon = Join-Path $Root "Assets\app.ico"
$output = Join-Path $Root "Start.exe"
foreach ($path in @($source, $icon)) {
    if (-not (Test-Path -LiteralPath $path)) { throw "Missing: $path" }
}

$version = (Get-Content -LiteralPath (Join-Path $Root "config\version.json") -Raw | ConvertFrom-Json).version
if ($version -notmatch '\A[0-9]+\.[0-9]+\.[0-9]+\z') { throw "Invalid product version." }
$metadata = Join-Path $Root "._runtime\launcher\Version.cs"
[void][System.IO.Directory]::CreateDirectory((Split-Path -Parent $metadata))
@"
using System.Reflection;
[assembly: AssemblyTitle("Audion Dev Manager")]
[assembly: AssemblyProduct("Audion Dev Manager")]
[assembly: AssemblyFileVersion("$version.0")]
[assembly: AssemblyInformationalVersion("$version")]
"@ | Set-Content -LiteralPath $metadata -Encoding UTF8

$arguments = @(
    "/nologo",
    "/target:winexe",
    "/optimize+",
    "/platform:anycpu",
    "/codepage:65001",
    "/reference:System.dll",
    "/reference:System.Core.dll",
    "/reference:System.Windows.Forms.dll",
    "/win32icon:$icon",
    "/out:$output",
    $metadata,
    $source
)
& $csc @arguments
if ($LASTEXITCODE -ne 0 -or -not (Test-Path -LiteralPath $output)) { throw "csc.exe failed with exit code $LASTEXITCODE." }
Write-Host "[OK] $output"
