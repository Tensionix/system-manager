# Audion Dev Manager - the doctor: is everything a release needs in its place?

param([string]$Root = "")

$ErrorActionPreference = "Stop"
if ([string]::IsNullOrWhiteSpace($Root)) { $Root = (Resolve-Path (Join-Path $PSScriptRoot "..")).Path }

$problems = 0
function Check([string]$what, [bool]$ok, [string]$detail = "") {
    if ($ok) { Write-Host "[OK]   $what" } else { Write-Host "[MISS] $what $detail"; $script:problems++ }
}

foreach ($path in @("Start.exe", "App\AudionSystemManager.exe", "App\config\i18n.json", "App\config\glimmer.json", "App\config\inkling.json", "App\config\qwen4.json", "App\config\basalt-inkling.json", "App\config\basalt-qwen4.json", "config\version.json", "Source\LocalAI\mcp_server.py", "Source\LocalAI\codex_local.py",
        "SKILL.md", "Skill\scenarios.html", "Skill\render_scenarios.py", "Docs\SCENARIOS_RU.md", "Docs\LOCAL_AI_COMPARISON_RU.md", "Docs\LOCAL_AI_TESTS_RU.md",
        "Docs\README_RU.md", "Docs\README_EN.md", "Docs\USER_GUIDE_RU.md", "Docs\USER_GUIDE_EN.md", "README.md", "LICENSE", "NOTICE", "CHANGELOG.md",
        "Assets\app.ico", "Assets\app.svg", "Source\AudionSystemManager.csproj", "Engine\Launcher\Start.cs",
        "App\PythonNuke\Invoke-PythonNuke.ps1", "App\AgentTransfer\transfer.py", "App\AgentTransfer\system_core\services\ai_recovery.py",
        "App\AgentTransfer\system_core\services\ai_transfer.py", "App\AgentTransfer\system_core\services\ai_catalog.py",
        "App\AgentTransfer\system_core\services\ai_native.py", "App\LocalAI\glimmer_strata.py","App\LocalAI\codex_local.py", "App\LocalAI\mcp_server.py", "App\LocalAI\chat.html", "Docs\CODEX_LOCAL_RU.md",
        "Presets\Terminal\settings.json", "Presets\VSCode\settings.json", "Presets\VSCode\extensions.txt",
        "Presets\VSCode\extensions-ai.txt", "Presets\VSCode\extensions-optional.txt", "Presets\Git\gitconfig",
        "Presets\PowerShell\Microsoft.PowerShell_profile.ps1")) {
    Check $path (Test-Path -LiteralPath (Join-Path $Root $path))
}

# One version everywhere.
$version = (Get-Content -LiteralPath (Join-Path $Root "config\version.json") -Raw | ConvertFrom-Json).version
Write-Host "[INFO] config\version.json: $version"
$launcher = Join-Path $Root "Start.exe"
if (Test-Path -LiteralPath $launcher) {
    $info = (Get-Item -LiteralPath $launcher).VersionInfo
    Check "Start.exe is Audion Dev Manager $version" (($info.ProductName -eq "Audion Dev Manager") -and ($info.ProductVersion -eq $version)) "(it is $($info.ProductName) $($info.ProductVersion))"
}
$exe = Join-Path $Root "App\AudionSystemManager.exe"
if (Test-Path -LiteralPath $exe) {
    $built = (Get-Item $exe).VersionInfo.ProductVersion
    Check "App\AudionSystemManager.exe is $version" ((($built -eq $version) -or $built.StartsWith("$version+"))) "(it is $built)"
}
$projectPath = Join-Path $Root "Source\AudionSystemManager.csproj"
$csproj = & dotnet msbuild $projectPath -nologo -getProperty:Version
Check "Source csproj Version is $version" (($LASTEXITCODE -eq 0) -and ($csproj -eq $version)) "(it is $csproj)"

# The settings the program carries over: a broken file would give a terminal or an editor its defaults and no clue why.
foreach ($json in @("Presets\Terminal\settings.json", "Presets\VSCode\settings.json")) {
    $file = Join-Path $Root $json
    if (-not (Test-Path -LiteralPath $file)) { continue }
    try { $null = Get-Content -LiteralPath $file -Raw -Encoding UTF8 | ConvertFrom-Json; Check "$json is valid JSON" $true }
    catch { Check "$json is valid JSON" $false $_.Exception.Message }
}

# The translation table: valid JSON, and every entry has an English text.
$table = Join-Path $Root "Source\config\i18n.json"
if (Test-Path -LiteralPath $table) {
    try {
        Add-Type -AssemblyName System.Web.Extensions
        $serializer = New-Object System.Web.Script.Serialization.JavaScriptSerializer
        $serializer.MaxJsonLength = [int]::MaxValue
        $entries = $serializer.DeserializeObject((Get-Content -LiteralPath $table -Raw -Encoding UTF8))
        Write-Host "[INFO] i18n.json: $($entries.Count) texts"
        Check "i18n.json is not empty" ($entries.Count -gt 100)
        $empty = @($entries.Keys | Where-Object { [string]::IsNullOrWhiteSpace([string]$entries[$_]) })
        Check "every text of i18n.json has an English text" ($empty.Count -eq 0) "($($empty.Count) empty)"
    } catch { Check "i18n.json is valid JSON" $false $_.Exception.Message }
}

# The manifest of the program asks for nothing (asInvoker): installs for the whole machine ask UAC for their installer. A manifest that is
# not valid XML (a double hyphen inside its comment, for one) makes Windows refuse to start the exe at all, so the exe is asked something
# harmless: an unknown option answers 2 and changes nothing.
if (Test-Path -LiteralPath $exe) {
    $text = [Text.Encoding]::ASCII.GetString([IO.File]::ReadAllBytes($exe))
    Check "App\AudionSystemManager.exe asks nothing by its manifest (asInvoker)" ($text.Contains("asInvoker") -and -not $text.Contains("requireAdministrator"))
    try {
        $probe = Start-Process -FilePath $exe -ArgumentList "--no-such-option" -Wait -PassThru -ErrorAction Stop
        Check "App\AudionSystemManager.exe starts (an unknown option answers 2)" ($probe.ExitCode -eq 2) ("exit code " + $probe.ExitCode)
    } catch { Check "App\AudionSystemManager.exe starts" $false $_.Exception.Message }
}

if (Test-Path -LiteralPath (Join-Path $Root "Start.exe")) {
    $self = Start-Process -FilePath (Join-Path $Root "Start.exe") -ArgumentList "--self-test" -Wait -PassThru
    Check "Start.exe self-test" ($self.ExitCode -eq 0) "(exit code $($self.ExitCode))"
}

# Line endings of the command files: cmd reads a file with bare LF wrongly (labels and goto break).
foreach ($cmd in Get-ChildItem -LiteralPath $Root -Filter *.cmd -File) {
    $bytes = [IO.File]::ReadAllBytes($cmd.FullName)
    $lf = ($bytes | Where-Object { $_ -eq 10 }).Count; $cr = ($bytes | Where-Object { $_ -eq 13 }).Count
    Check "$($cmd.Name) has CRLF line endings" ($lf -eq $cr) "(CR $cr, LF $lf)"
}

if ($problems -gt 0) { Write-Host "[ERROR] $problems problem(s)."; exit 1 }
Write-Host "[OK] Everything is in place."
