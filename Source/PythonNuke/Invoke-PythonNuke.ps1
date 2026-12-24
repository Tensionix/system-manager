# Windows PowerShell 5.1. Audit and DryRun never call an uninstaller or write to the registry.
[CmdletBinding()]
param(
    [ValidateSet('Audit','DryRun','Nuke')][string]$Mode = 'Audit',
    [switch]$KeepWinget,
    [string]$PlanHash,
    [string]$Confirmation
)
$ErrorActionPreference = 'Stop'
$env:PSModulePath = Join-Path $PSHOME 'Modules'
[Console]::OutputEncoding = New-Object Text.UTF8Encoding($false)
$identity = [Security.Principal.WindowsIdentity]::GetCurrent()
$admin = (New-Object Security.Principal.WindowsPrincipal($identity)).IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)
if ($Mode -eq 'Nuke' -and (!$admin -or $Confirmation -cne 'NUKE' -or $PlanHash -notmatch '^[a-f0-9]{64}$')) {
    Write-Output 'Refused: run DryRun first, then confirm the same plan as administrator.'
    exit 10
}

$homeDir = [Environment]::GetFolderPath('UserProfile')
$local = [Environment]::GetFolderPath('LocalApplicationData')
$roaming = [Environment]::GetFolderPath('ApplicationData')
$system = [Environment]::GetFolderPath('Windows')
$drive = [IO.Path]::GetPathRoot($system)
$data = [Environment]::GetFolderPath('CommonApplicationData')
$programRoots = @($drive,[Environment]::GetFolderPath('ProgramFiles'),[Environment]::GetFolderPath('ProgramFilesX86'),"$local\Programs\Python")
$envUser = 'HKCU:\Environment'
$envMachine = 'HKLM:\SYSTEM\CurrentControlSet\Control\Session Manager\Environment'
$envNames = @('PY_PYTHON','PY_PYTHON3','PYTHONPATH','PYTHONHOME','PYTHONUSERBASE','PYTHONSTARTUP','PYTHONDONTWRITEBYTECODE','PYTHONIOENCODING','PYTHONUTF8','PIP_CONFIG_FILE','PIP_INDEX_URL','PIP_REQUIRE_VIRTUALENV','VIRTUAL_ENV','CONDA_PREFIX','CONDA_DEFAULT_ENV','CONDA_PYTHON_EXE','CONDA_EXE','CONDA_SHLVL','_CE_M','_CE_CONDA','UV_CACHE_DIR','UV_PYTHON','PIPX_HOME','PIPX_BIN_DIR')
$storePattern = '^PythonSoftwareFoundation\.Python(?:\.\d+\.\d+|Manager)$'
$pythonDir = '^Python(?:2[7]|3\d{1,2})(?:-32|-64|-arm64)?$'

function Assert-SafePath([string]$path) {
    $full = [IO.Path]::GetFullPath($path)
    if ($full -ne $path -or $full -notmatch '^[A-Za-z]:\\[^\\]' -or
        $PSScriptRoot.StartsWith("$full\",[StringComparison]::OrdinalIgnoreCase) -or $PSScriptRoot -eq $full) {
        throw 'Unexpected path or manager directory'
    }
    for ($p=$full; $p; $p=[IO.Path]::GetDirectoryName($p)) {
        if ([IO.File]::GetAttributes($p) -band [IO.FileAttributes]::ReparsePoint) { throw 'Linked path' }
    }
    if ([IO.Directory]::Exists($full)) {
        $pending = New-Object 'Collections.Generic.Stack[string]'
        $pending.Push($full)
        while ($pending.Count) {
            $dir = $pending.Pop()
            if ([IO.File]::Exists("$dir\AudionSystemManager.exe") -or [IO.File]::Exists("$dir\AudionDevOpsTools.exe")) { throw 'Manager runtime' }
            foreach ($child in [IO.Directory]::EnumerateFileSystemEntries($dir)) {
                $attr = [IO.File]::GetAttributes($child)
                if ($attr -band [IO.FileAttributes]::ReparsePoint) { throw 'Nested link' }
                if ([IO.Path]::GetFileName($child) -in @('pyvenv.cfg','.git','.venv')) { throw 'Project or virtual environment' }
                if ($attr -band [IO.FileAttributes]::Directory) { $pending.Push($child) }
            }
        }
    }
}
function Add-Step($kind,$target,$name='') {
    $steps.Add([pscustomobject]@{Kind=$kind;Target=$target;Name=$name})
}
function Add-ItemStep([string]$path) {
    if (!(Test-Path -LiteralPath $path)) { return }
    try { Assert-SafePath $path }
    catch { Add-Step 'Protected' $path; return }
    Add-Step 'Recycle' $path
}
function Path-Parts($key) {
    $raw = $key.GetValue('Path','',[Microsoft.Win32.RegistryValueOptions]::DoNotExpandEnvironmentNames)
    return $raw.Split(';')
}
function Get-Plan {
    $steps = New-Object 'Collections.Generic.List[object]'
    $known = @()
    $uninstall = 'Microsoft\Windows\CurrentVersion\Uninstall'
    $ids = @()
    foreach ($base in 'HKCU:\Software','HKLM:\Software','HKLM:\Software\WOW6432Node') {
        if (Test-Path -LiteralPath "$base\$uninstall") {
            foreach ($key in Get-ChildItem -LiteralPath "$base\$uninstall") {
                $display = $key.GetValue('DisplayName','')
                if ($display -match '^Python (3\.\d+)\.\d+(?: \((?:32-bit|64-bit|ARM64)\))?$') { $ids += "Python.Python.$($Matches[1])" }
                elseif ($display -eq 'Python Launcher') { $ids += 'Python.Launcher' }
                elseif ($display -match '^Anaconda3(?: |$)') { $ids += 'Anaconda.Anaconda3' }
                elseif ($display -match '^Miniconda3(?: |$)') { $ids += 'Anaconda.Miniconda3' }
                elseif ($display -match '^(Astral\.uv|uv)(?: \d+(\.\d+)+)?$') { $ids += 'Astral.uv' }
            }
        }
    }
    if (!$KeepWinget) {
        foreach ($id in $ids | Sort-Object -Unique) { Add-Step 'WinGet' $id }
    }
    foreach ($pkg in Get-AppxPackage -Name 'PythonSoftwareFoundation.Python*') {
        if ($pkg.Name -match $storePattern -and $pkg.PublisherId -eq 'qbz5n2kfra8p0') { Add-Step 'Store' $pkg.PackageFullName }
    }
    foreach ($root in $programRoots) {
        if (!$root -or !(Test-Path -LiteralPath $root -PathType Container)) { continue }
        foreach ($dir in Get-ChildItem -LiteralPath $root -Directory -Filter 'Python*') {
            if ($dir.Name -notmatch $pythonDir -or !(Test-Path -LiteralPath "$($dir.FullName)\python.exe" -PathType Leaf)) { continue }
            Add-ItemStep $dir.FullName
            if ($steps.Count -and $steps[-1].Kind -eq 'Recycle') { $known += $dir.FullName }
        }
    }
    foreach ($root in $homeDir,$data,$drive) {
        foreach ($name in 'Miniconda3','Anaconda3','miniforge3','mambaforge') {
            $dir = Join-Path $root $name
            if (Test-Path -LiteralPath "$dir\conda-meta" -PathType Container) {
                Add-ItemStep $dir
                if ($steps.Count -and $steps[-1].Kind -eq 'Recycle') { $known += $dir }
            }
        }
    }
    foreach ($name in 'py.exe','pyw.exe','py-launcher.msi.bak') {
        $file = Join-Path $system $name
        if (Test-Path -LiteralPath $file -PathType Leaf) { Add-ItemStep $file }
    }
    $launcher = "$local\Programs\Python\Launcher"
    if (Test-Path -LiteralPath "$launcher\py.exe" -PathType Leaf) {
        Add-ItemStep $launcher
        if ($steps.Count -and $steps[-1].Kind -eq 'Recycle') { $known += $launcher }
    }
    foreach ($dir in "$roaming\Python","$local\pip","$roaming\pip","$local\pypoetry","$roaming\pypoetry",
            "$local\pdm","$local\virtualenv","$roaming\virtualenv","$local\pipx","$homeDir\.pipx",
            "$local\uv","$roaming\uv","$homeDir\.cache\uv","$homeDir\.conda","$homeDir\.condarc",
            "$homeDir\.condarc.bak","$homeDir\.ipython","$homeDir\.jupyter") { Add-ItemStep $dir }

    $paths = @()
    foreach ($dir in $known) { $paths += @($dir,"$dir\Scripts","$dir\Library\bin","$dir\condabin") }
    foreach ($scope in $envUser,$envMachine) {
        if (!(Test-Path -LiteralPath $scope)) { continue }
        $key = Get-Item -LiteralPath $scope
        foreach ($name in $key.GetValueNames()) {
            if ($name -in $envNames) { Add-Step 'Variable' $scope $name }
        }
        foreach ($entry in Path-Parts $key) {
            $absolute = [Environment]::ExpandEnvironmentVariables($entry.Trim().Trim('"')).TrimEnd('\')
            if ($absolute -in $paths -and $entry -notmatch '[\r\n]') { Add-Step 'Path' $scope $entry }
        }
    }
    foreach ($base in 'HKCU:\Software','HKLM:\Software','HKLM:\Software\WOW6432Node') {
        $core = "$base\Python\PythonCore"
        if (!(Test-Path -LiteralPath $core)) { continue }
        foreach ($key in Get-ChildItem -LiteralPath $core) {
            if ($key.PSChildName -notmatch '^\d+\.\d+(-32|-64|-arm64)?$') { continue }
            $install = Get-Item -LiteralPath "$core\$($key.PSChildName)\InstallPath" -ErrorAction SilentlyContinue
            if ($install -and ([string]$install.GetValue('','')).TrimEnd('\') -in $known) {
                Add-Step 'PythonCore' "$core\$($key.PSChildName)"
            }
        }
    }
    foreach ($menu in 'Programs','CommonPrograms') {
        $folder = [Environment]::GetFolderPath($menu)
        if (!$folder -or !(Test-Path -LiteralPath $folder)) { continue }
        foreach ($group in Get-ChildItem -LiteralPath $folder -Filter 'Python *' -Directory) {
            if ($group.Name -notmatch '^Python 3\.\d+( \((32-bit|64-bit|ARM64)\))?$' -or ($group.Attributes -band [IO.FileAttributes]::ReparsePoint)) { continue }
            foreach ($file in Get-ChildItem -LiteralPath $group.FullName -File -Filter '*.lnk') {
                $shell = New-Object -ComObject WScript.Shell
                $target = $shell.CreateShortcut($file.FullName).TargetPath
                if ($target -and [IO.Path]::GetDirectoryName($target) -in $known) { Add-ItemStep $file.FullName }
            }
        }
    }
    return $steps | Sort-Object Kind,Target,Name -Unique
}

function Invoke-Cleanup($steps) {
    Add-Type -AssemblyName Microsoft.VisualBasic
    if (Get-Process -Name python,pythonw,py,pyw,python3 -ErrorAction SilentlyContinue) { exit 12 }
    if ($steps.Kind -contains 'Protected' -and $steps.Kind -contains 'WinGet') { exit 13 }
    if ($steps.Kind -contains 'WinGet') {
        $app = Get-AppxPackage -Name Microsoft.DesktopAppInstaller | Where-Object PublisherId -eq '8wekyb3d8bbwe' | Select-Object -First 1
        if (!$app -or !$app.InstallLocation) { exit 14 }
        $winget = Join-Path $app.InstallLocation 'winget.exe'
        if (!(Test-Path -LiteralPath $winget -PathType Leaf)) { exit 14 }
    }
    foreach ($step in $steps) {
        if ($step.Kind -eq 'WinGet') {
            & $winget uninstall --id $step.Target --exact --silent --disable-interactivity *> $null
            if ($LASTEXITCODE -ne 0) { exit 15 }
        }
        if ($step.Kind -eq 'Store') {
            Remove-AppxPackage -Package $step.Target
        }
    }
    # File operations follow a successful package pass. No fallback to taking ownership or permanent deletion.
    foreach ($step in $steps) {
        $p = $step.Target
        if ($step.Kind -ne 'Recycle' -or !(Test-Path -LiteralPath $p)) { continue }
        Assert-SafePath $p
        if ([IO.Directory]::Exists($p)) {
            [Microsoft.VisualBasic.FileIO.FileSystem]::DeleteDirectory($p,'OnlyErrorDialogs','SendToRecycleBin','ThrowException')
        } else {
            [Microsoft.VisualBasic.FileIO.FileSystem]::DeleteFile($p,'OnlyErrorDialogs','SendToRecycleBin','ThrowException')
        }
    }
    foreach ($scope in $envUser,$envMachine) {
        $remove = @($steps | Where-Object { $_.Kind -eq 'Path' -and $_.Target -eq $scope } | ForEach-Object Name)
        if ($remove.Count) {
            $key = Get-Item -LiteralPath $scope
            $raw = @(Path-Parts $key)
            $rest = @($raw | Where-Object { $_ -notin $remove })
            if ($raw.Count -ne $rest.Count) {
                $hive = if ($scope -eq $envUser) { [Microsoft.Win32.Registry]::CurrentUser } else { [Microsoft.Win32.Registry]::LocalMachine }
                $writable = $hive.OpenSubKey($scope.Substring(6),$true)
                try {
                    if ((@(Path-Parts $writable) -join ';') -cne ($raw -join ';')) { throw 'PATH changed' }
                    $writable.SetValue('Path',($rest -join ';'),$key.GetValueKind('Path'))
                } finally { $writable.Dispose() }
            }
        }
    }
    foreach ($step in $steps) {
        if ($step.Kind -eq 'Variable') {
            $scope = if ($step.Target -eq $envUser) { 'User' } else { 'Machine' }
            [Environment]::SetEnvironmentVariable($step.Name,$null,$scope)
        }
        if ($step.Kind -eq 'PythonCore' -and (Test-Path -LiteralPath $step.Target)) {
            Remove-Item -LiteralPath $step.Target -Recurse -Force
        }
    }
    if (@(Get-Plan).Count) { exit 16 }
}

try {
    $steps = @(Get-Plan)
    $prefix = if ($Mode -eq 'Audit') { 'Found' } else { 'Plan' }
    foreach ($step in $steps) {
        Write-Output ("[$prefix] {0}  {1} {2}" -f $step.Kind,$step.Target,$step.Name)
    }
    $text = $identity.User.Value + '|' + [bool]$KeepWinget + '|' + (ConvertTo-Json -InputObject $steps -Compress)
    $hash = [BitConverter]::ToString([Security.Cryptography.SHA256]::Create().ComputeHash([Text.Encoding]::UTF8.GetBytes($text))).Replace('-','')
    Write-Output "Count=$($steps.Count)"
    if ($Mode -eq 'DryRun') { Write-Output "PlanHash=$hash" }
    if ($Mode -eq 'Nuke') {
        if ($PlanHash -ne $hash) { exit 11 }
        Invoke-Cleanup $steps
    }
    exit 0
} catch {
    Write-Output ("Cleanup check failed at line {0}: {1}" -f $_.InvocationInfo.ScriptLineNumber,$_.Exception.GetType().Name)
    exit 17
}
