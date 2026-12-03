<#
.SYNOPSIS
Tests that a preview installer (alpha, release candidate, CI build) never replaces a SameieHub installation that is not a preview,
and that finished versions still install and update as before. One of the old installers is compiled from the installer script of
the tag v1.0.0-kodehode, so the real version 1 is what gets protected.

Safety: every installer used here is compiled from a copy of the script with a throwaway identity (its own AppId, name, shortcut and
mutex names) and a made-up program file, and installs into a temporary folder. It cannot see or change a real SameieHub installation,
and it never starts a program or opens a database.

.EXAMPLE
.\scripts\Test-PreviewInstallerGuard.ps1      # needs Inno Setup 6, git and the tag v1.0.0-kodehode
#>
param(
    [string]$V1Tag = 'v1.0.0-kodehode',
    [string]$Iscc = ''
)

$ErrorActionPreference = 'Stop'

$root = Split-Path -Parent $PSScriptRoot
if (-not $Iscc) { $Iscc = $env:ISCC }
if (-not $Iscc) {
    $Iscc = @("$env:LOCALAPPDATA\Programs\Inno Setup 6\ISCC.exe", "$env:ProgramFiles\Inno Setup 6\ISCC.exe", "${env:ProgramFiles(x86)}\Inno Setup 6\ISCC.exe") |
        Where-Object { Test-Path $_ } | Select-Object -First 1
}
if (-not $Iscc -or -not (Test-Path $Iscc)) { throw 'Inno Setup (ISCC.exe) was not found.' }

$realGuid = '8D3F6B2A-5C1E-4B7A-9E64-2F0A7C1D5E93'
$guid = [guid]::NewGuid().ToString().ToUpperInvariant()
$name = "SameieHubGuardTest-$($guid.Substring(0, 8))"
$work = Join-Path ([IO.Path]::GetTempPath()) "$name-$([guid]::NewGuid().ToString('N'))"
$installDir = Join-Path $work 'app'
$uninstallKey = "HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall\{$guid}_is1"
$shortcut = Join-Path ([Environment]::GetFolderPath('Programs')) "$name.lnk"
$failures = New-Object System.Collections.Generic.List[string]
$checks = 0

function Assert-That([bool]$Condition, [string]$Description) {
    $script:checks++
    if ($Condition) { Write-Host "  ok    $Description" }
    else { Write-Host "  FAIL  $Description" -ForegroundColor Red; $script:failures.Add($Description) }
}

# A copy of an installer script that cannot be mistaken for SameieHub by Windows. Every replacement must find its text.
function New-ThrowawayScript([string]$Source, [string]$Target) {
    $text = [IO.File]::ReadAllText($Source)
    $replacements = [ordered]@{
        $realGuid                     = $guid
        'AppName=SameieHub'           = "AppName=$name"
        'UninstallDisplayName=SameieHub' = "UninstallDisplayName=$name"
        '{autoprograms}\SameieHub"'   = "{autoprograms}\$name`""
        '{autodesktop}\SameieHub"'    = "{autodesktop}\$name`""
        'SetupMutex=SameieHubSetup'   = "SetupMutex=${name}Setup"
        "'SameieHub.Running'"         = "'$name.Running'"
    }
    foreach ($old in $replacements.Keys) {
        if (-not $text.Contains($old)) { throw "The text '$old' was not found in $Source." }
        $text = $text.Replace($old, $replacements[$old])
    }
    [IO.File]::WriteAllText($Target, $text, (New-Object System.Text.UTF8Encoding $true))
}

function New-Installer([string]$Version) {
    # The made-up program file holds the version, so a test can see whether the files were replaced.
    $source = Join-Path $work "source-$Version"
    New-Item -ItemType Directory -Force $source | Out-Null
    Set-Content (Join-Path $source 'SameieHub.exe') "Made-up program file of version $Version."
    return & (Join-Path $PSScriptRoot 'Build-Installer.ps1') -Version $Version -SourceDir $source -OutputDir (Join-Path $work 'setups') -Script $currentScript -Iscc $Iscc 6>$null | Select-Object -Last 1
}

# The installer of version 1, compiled from its own script as it is in the tag.
function New-V1Installer {
    $folder = Join-Path $work 'v1'
    $source = Join-Path $folder 'source'
    New-Item -ItemType Directory -Force $source | Out-Null
    Set-Content (Join-Path $source 'SameieHub.exe') 'Made-up program file of version 1.0.0-kodehode.'
    $original = Join-Path $folder 'original.iss'
    $git = Start-Process git -ArgumentList '-C', "`"$root`"", 'cat-file', 'blob', "${V1Tag}:installer/SameieHub.iss" -RedirectStandardOutput $original -NoNewWindow -Wait -PassThru
    if ($git.ExitCode -ne 0) { throw "The installer script of $V1Tag was not found. Fetch the tag first: git fetch origin tag $V1Tag" }
    $copy = Join-Path $folder 'SameieHub.iss'
    New-ThrowawayScript $original $copy
    & $Iscc '/DVersion=1.0.0-kodehode' '/DNumericVersion=1.0.0.0' "/DSourceDir=$source" "/DOutputDir=$folder" /Q $copy | Out-Host
    if ($LASTEXITCODE -ne 0) { throw 'Inno Setup failed on the version 1 script.' }
    return Join-Path $folder 'SameieHub-1.0.0-kodehode-win-x64-Setup.exe'
}

function Invoke-Setup([string]$File, [string]$Directory = $installDir) {
    $script:log = Join-Path $work "setup-$([guid]::NewGuid().ToString('N').Substring(0, 6)).log"
    $process = Start-Process $File -ArgumentList '/VERYSILENT', '/SUPPRESSMSGBOXES', '/NORESTART', '/SP-', "/DIR=`"$Directory`"", "/LOG=`"$script:log`"" -Wait -PassThru
    return $process.ExitCode
}

function Invoke-Uninstall {
    $uninstaller = Join-Path $installDir 'unins000.exe'
    Start-Process $uninstaller -ArgumentList '/VERYSILENT', '/SUPPRESSMSGBOXES', '/NORESTART' -Wait | Out-Null
    $deadline = (Get-Date).AddSeconds(120)
    while (((Test-Path $uninstallKey) -or (Test-Path $uninstaller)) -and (Get-Date) -lt $deadline) { Start-Sleep -Milliseconds 300 }
    return -not (Test-Path $uninstallKey) -and -not (Test-Path $uninstaller)
}

# Everything an installation consists of: its files with their content, and its entry under Installed apps.
function Get-State {
    $files = @(Get-ChildItem $installDir -Recurse -Force -File -ErrorAction SilentlyContinue | Sort-Object FullName |
        ForEach-Object { "$($_.FullName.Substring($installDir.Length))|$((Get-FileHash $_.FullName).Hash)|$($_.LastWriteTimeUtc.Ticks)" })
    $entry = if (Test-Path $uninstallKey) { Get-ItemProperty $uninstallKey | Select-Object * -ExcludeProperty PS* | ConvertTo-Json -Compress } else { 'no entry' }
    return ($files + $entry) -join "`n"
}

function Get-InstalledVersion { return (Get-ItemProperty $uninstallKey -ErrorAction SilentlyContinue).DisplayVersion }
function Get-ProgramText { return Get-Content (Join-Path $installDir 'SameieHub.exe') -Raw -ErrorAction SilentlyContinue }

function Assert-Refused([string]$File, [string]$What) {
    $before = Get-State
    $exit = Invoke-Setup $File
    Assert-That ($exit -ne 0) "$What is refused (exit code $exit)"
    Assert-That ((Get-State) -eq $before) 'and no file and nothing under Installed apps is changed'
    Assert-That ([bool](Select-String -Path $script:log -Pattern 'preview version is refused' -Quiet)) 'and the log says why'
}

try {
    New-Item -ItemType Directory -Force $work | Out-Null
    $currentScript = Join-Path $work 'SameieHub.iss'
    New-ThrowawayScript (Join-Path $root 'installer\SameieHub.iss') $currentScript

    $v1 = New-V1Installer
    $alpha1 = New-Installer '2.0.0-alpha.1'
    $alpha2 = New-Installer '2.0.0-alpha.2'
    $candidate = New-Installer '2.0.0-rc.1'
    $stable = New-Installer '2.0.0'
    $stableNext = New-Installer '2.0.1'

    Write-Host '1. Version 1 is installed, and preview installers are run over it'
    Assert-That ((Invoke-Setup $v1) -eq 0) 'the installer of version 1 installs'
    Assert-That ((Get-InstalledVersion) -eq '1.0.0-kodehode') 'version 1.0.0-kodehode is listed'
    Assert-Refused $alpha1 'an alpha'
    Assert-Refused $candidate 'a release candidate'
    $other = Join-Path $work 'other'
    Assert-That ((Invoke-Setup $alpha1 $other) -ne 0) 'an alpha is refused also when another folder is chosen'
    Assert-That (-not (Test-Path $other)) 'and nothing is put in that folder'

    Write-Host '2. A finished version still updates version 1, and previews are refused afterwards too'
    Assert-That ((Invoke-Setup $stable) -eq 0) '2.0.0 installs over version 1'
    Assert-That ((Get-InstalledVersion) -eq '2.0.0') '2.0.0 is listed'
    Assert-That ((Get-ProgramText) -match 'version 2\.0\.0\.') 'the program file was replaced'
    Assert-Refused $alpha1 'an alpha over a finished version'
    Assert-That ((Invoke-Setup $stableNext) -eq 0) '2.0.1 installs over 2.0.0'
    Assert-That ((Get-InstalledVersion) -eq '2.0.1') '2.0.1 is listed'
    Assert-That (Invoke-Uninstall) 'the uninstall works'

    Write-Host '3. On a machine without SameieHub, previews install and update each other'
    Assert-That ((Invoke-Setup $alpha1) -eq 0) 'an alpha installs'
    Assert-That ((Invoke-Setup $alpha2) -eq 0) 'a newer alpha installs over it'
    Assert-That ((Get-InstalledVersion) -eq '2.0.0-alpha.2') 'the newer alpha is listed'
    Assert-That ((Invoke-Setup $stable) -eq 0) 'a finished version installs over a preview'
    Assert-Refused $alpha2 'the same alpha afterwards'
    Assert-That (Invoke-Uninstall) 'the uninstall works'

    Write-Host '4. Version 1 installed over a preview is protected as well'
    Assert-That ((Invoke-Setup $alpha1) -eq 0) 'an alpha installs'
    Assert-That ((Invoke-Setup $v1) -eq 0) 'version 1 installs over it'
    Assert-Refused $alpha2 'a newer alpha'
    Assert-That (Invoke-Uninstall) 'the uninstall works'

    Write-Host '5. A program folder without an entry under Installed apps (an unpacked zip package)'
    New-Item -ItemType Directory -Force $installDir | Out-Null
    Set-Content (Join-Path $installDir 'SameieHub.exe') 'Made-up program file from a zip package.'
    Assert-Refused $alpha1 'an alpha'
}
catch {
    Write-Host "ERROR: $($_.Exception.Message)" -ForegroundColor Red
    $failures.Add($_.Exception.Message)
}
finally {
    if ((Test-Path (Join-Path $installDir 'unins000.exe')) -and (Test-Path $uninstallKey)) { Invoke-Uninstall | Out-Null }
    # Only the throwaway identity of this run is removed.
    if ($guid -ne $realGuid -and (Test-Path $uninstallKey)) { Remove-Item $uninstallKey -Recurse -Force }
    if (Test-Path $shortcut) { Remove-Item -LiteralPath $shortcut -Force }
    Start-Sleep -Milliseconds 500
    Remove-Item -LiteralPath $work -Recurse -Force -ErrorAction SilentlyContinue
}

Write-Host ''
if ($failures.Count -gt 0) { Write-Host "$($failures.Count) of $checks checks failed." -ForegroundColor Red; exit 1 }
Write-Host "All $checks checks passed."
exit 0
