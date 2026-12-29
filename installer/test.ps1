# Installs, updates and uninstalls the installer in dist\ for real, checking each step.
# Meant for a clean PC such as a GitHub build machine: it stops if Alt Gr Accents is already in use here.

$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot
$setup = "$root\dist\AltGrAccents-Setup.exe"
$built = "$root\dist\app\AltGrAccents.exe"

$program = "$env:LOCALAPPDATA\Programs\Alt Gr Accents\AltGrAccents.exe"
$shortcut = "$env:APPDATA\Microsoft\Windows\Start Menu\Programs\Alt Gr Accents.lnk"
$settings = "$env:APPDATA\AltGrAccents\AltGrAccents.txt"
$runKey = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Run'
$old = Join-Path ([IO.Path]::GetTempPath()) 'AltGrAccents-old'

$script:failed = 0
function Check($name, $passed) {
    if ($passed) { "ok    $name" } else { "FAIL  $name"; $script:failed++ }
}
function StartupEntry { (Get-ItemProperty $runKey -ErrorAction SilentlyContinue).AltGrAccents }
function RunSilently($exe, $log) {
    $p = Start-Process $exe -ArgumentList '/VERYSILENT', '/SUPPRESSMSGBOXES', "/LOG=`"$root\dist\$log`"" -PassThru
    $null = $p.Handle # Without this, PowerShell can't read the exit code.
    if (-not $p.WaitForExit(60000)) { $p.Kill($true); throw "$exe did not finish." }
    $p.ExitCode
}
function StartProgram {
    $p = Start-Process $program -PassThru
    Start-Sleep 3
    $p
}

if ((Get-Process AltGrAccents -ErrorAction SilentlyContinue) -or (StartupEntry) -or
    (Test-Path (Split-Path $settings)) -or (Test-Path (Split-Path $program))) {
    throw 'Alt Gr Accents is already installed, running or set up on this PC, so this test would disturb it.'
}

try {
    # A version 1.0 copy: not installed, settings beside it, starting with Windows.
    New-Item -ItemType Directory -Force $old | Out-Null
    Set-Content "$old\AltGrAccents.exe" 'stand-in'
    Set-Content "$old\AltGrAccents.txt" 'HoldMilliseconds = 555'
    if (-not (Test-Path $runKey)) { New-Item $runKey -Force | Out-Null }
    Set-ItemProperty $runKey AltGrAccents "`"$old\AltGrAccents.exe`""

    Check 'installs' ((RunSilently $setup 'install.log') -eq 0)
    Check 'installed program is the one just built' ((Test-Path $program) -and (Get-FileHash $program).Hash -eq (Get-FileHash $built).Hash)
    Check 'Start menu shortcut added' (Test-Path $shortcut)
    Check 'settings copied from the old copy' ((Test-Path $settings) -and (Get-Content $settings -Raw) -match '555')
    Check 'start-up entry points to the installed copy' ((StartupEntry) -eq "`"$program`"")

    $running = StartProgram
    Check 'installed program runs' (-not $running.HasExited)
    Check 'updates while the program is running' ((RunSilently $setup 'update.log') -eq 0)
    Check 'the running program was closed' $running.HasExited
    Check 'settings survive an update' ((Get-Content $settings -Raw) -match '555')
    Check 'still starts with Windows after an update' ((StartupEntry) -eq "`"$program`"")

    $running = StartProgram
    Check 'installed program runs again' (-not $running.HasExited)
    Check 'uninstalls while the program is running' ((RunSilently "$(Split-Path $program)\unins000.exe" 'uninstall.log') -eq 0)
    Start-Sleep 3 # The uninstaller finishes removing itself just after it exits.
    Check 'the running program was closed' $running.HasExited
    Check 'program folder removed' (-not (Test-Path (Split-Path $program)))
    Check 'shortcut removed' (-not (Test-Path $shortcut))
    Check 'start-up entry removed' (-not (StartupEntry))
    Check 'settings kept' (Test-Path $settings)
}
finally {
    Get-Process AltGrAccents -ErrorAction SilentlyContinue | Where-Object Path -eq $program | Stop-Process -Force
    Remove-ItemProperty $runKey AltGrAccents -ErrorAction SilentlyContinue
    Remove-Item $old, (Split-Path $settings) -Recurse -Force -ErrorAction SilentlyContinue
}

if ($script:failed) { throw "$script:failed check(s) failed." }
'All installer checks passed.'
