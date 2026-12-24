# Audion Dev Manager - builds the program from Source\ into App\.
#
# Self-contained for win-x64: App\ carries its own .NET runtime, so the project runs on a machine with nothing
# installed. The previous App\ is replaced only after the new build succeeded. The version comes from
# config\version.json - the single source of truth - and is written into the executable.

param([string]$Root = "")

$ErrorActionPreference = "Stop"
if ([string]::IsNullOrWhiteSpace($Root)) { $Root = (Resolve-Path (Join-Path $PSScriptRoot "..")).Path }

$dotnet = $null
foreach ($candidate in @("$env:ProgramFiles\dotnet\dotnet.exe", (Get-Command dotnet -ErrorAction SilentlyContinue).Source)) {
    if ($candidate -and (Test-Path -LiteralPath $candidate)) { $dotnet = $candidate; break }
}
if (-not $dotnet) { throw ".NET SDK was not found. Install the .NET 10 SDK: https://dotnet.microsoft.com/download" }

$project = Join-Path $Root "Source\AudionSystemManager.csproj"
if (-not (Test-Path -LiteralPath $project)) { throw "Missing: $project" }

$versionFile = Join-Path $Root "config\version.json"
$version = (Get-Content -LiteralPath $versionFile -Raw | ConvertFrom-Json).version
if ($version -notmatch '^\d+\.\d+\.\d+$') { throw "config\version.json: '$version' is not MAJOR.MINOR.PATCH." }

# Checks first: a program that installs software for the whole machine is not built on red checks.
& powershell -NoProfile -ExecutionPolicy Bypass -File (Join-Path $PSScriptRoot "Run-Tests.ps1") -Root $Root
if ($LASTEXITCODE -ne 0) { throw "Checks failed - App\ was not rebuilt. See the report in ._runtime\tests\." }

$stage = Join-Path $Root "._runtime\app_stage"
if (Test-Path -LiteralPath $stage) { Remove-Item -LiteralPath $stage -Recurse -Force }

& $dotnet publish $project -c Release -r win-x64 --self-contained true -p:PublishSingleFile=false -p:DebugType=None -p:Version=$version -o $stage --nologo
if ($LASTEXITCODE -ne 0) { throw "dotnet publish failed with exit code $LASTEXITCODE." }
if (-not (Test-Path -LiteralPath (Join-Path $stage "AudionSystemManager.exe"))) { throw "AudionSystemManager.exe is missing in the build." }

# Native packages (SkiaSharp, HarfBuzz) bring their debug symbols along: about 100 MB nobody running the program needs.
Get-ChildItem -LiteralPath $stage -Recurse -Filter *.pdb -File | Remove-Item -Force

# The previous App\ is set aside, not deleted, until the new one is in place: a failed move gives the old one back.
$app = Join-Path $Root "App"
$old = Join-Path $Root "._runtime\app_old"
if (Test-Path -LiteralPath $old) { Remove-Item -LiteralPath $old -Recurse -Force }
if (Test-Path -LiteralPath $app) { Move-Item -LiteralPath $app -Destination $old }
try { Move-Item -LiteralPath $stage -Destination $app }
catch {
    if (Test-Path -LiteralPath $old) { Move-Item -LiteralPath $old -Destination $app }
    throw "App\ was not replaced (is the program running?): $($_.Exception.Message)"
}
if (Test-Path -LiteralPath $old) { Remove-Item -LiteralPath $old -Recurse -Force -ErrorAction SilentlyContinue }

$built = (Get-Item (Join-Path $app "AudionSystemManager.exe")).VersionInfo.ProductVersion
Write-Host "[OK] App\AudionSystemManager.exe $built"
if (-not $built.StartsWith($version)) { throw "The built version '$built' does not match config\version.json '$version'." }
