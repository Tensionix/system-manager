# Audion Dev Manager - the checks of Engine\Tests.
#
# They run the core (Source\Core) and the sections (Source\Kits) on throwaway folders: the project root of the run is a scratch folder
# with a copy of Presets\, so nothing of the real project is written, and nothing installs anything or changes the machine.
# -Live asks the sources of the versions too (GitHub, python.org, Microsoft): the network.

param(
    [string]$Root = "",
    [switch]$Live,
    # Only the checks whose group holds one of these words (versions, settings, powershell, python, vscode, terminal, zip, deploy, downloads, presets, update, live).
    [string[]]$Only = @()
)

$ErrorActionPreference = "Stop"
if ([string]::IsNullOrWhiteSpace($Root)) { $Root = (Resolve-Path (Join-Path $PSScriptRoot "..")).Path }

$dotnet = $null
foreach ($candidate in @("$env:ProgramFiles\dotnet\dotnet.exe", (Get-Command dotnet -ErrorAction SilentlyContinue).Source)) {
    if ($candidate -and (Test-Path -LiteralPath $candidate)) { $dotnet = $candidate; break }
}
if (-not $dotnet) { throw ".NET SDK was not found." }

$project = Join-Path $Root "Engine\Tests\SystemTests.csproj"
$report = Join-Path $Root "._runtime\tests"
New-Item -ItemType Directory -Force -Path $report | Out-Null
$log = Join-Path $report "report.txt"

$arguments = @("run", "-c", "Release", "--project", $project, "--nologo", "--")
if ($Live) { $arguments += "--live" }
foreach ($word in ($Only | ForEach-Object { $_ -split "," } | ForEach-Object { $_.Trim() } | Where-Object { $_ })) { $arguments += @("--only", $word) }
& $dotnet @arguments 2>&1 | Tee-Object -FilePath $log
$code = $LASTEXITCODE
if ($code -ne 0) {
    Write-Host "[FAIL] checks - report: $log"
    exit 1
}
Write-Host "[OK] checks - report: $log"
