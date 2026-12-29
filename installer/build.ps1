# Builds the program and its installer into dist\. Needs the .NET 10 SDK and Inno Setup 6.6 or later.
param([string]$Iscc)

$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot

if (-not $Iscc) {
    $Iscc = @(
        (Get-Command iscc -ErrorAction SilentlyContinue).Source
        "${env:ProgramFiles(x86)}\Inno Setup 6\ISCC.exe"
        "$env:ProgramFiles\Inno Setup 6\ISCC.exe"
        "$env:LOCALAPPDATA\Programs\Inno Setup 6\ISCC.exe"
    ) | Where-Object { $_ -and (Test-Path $_) } | Select-Object -First 1
    if (-not $Iscc) { throw 'Inno Setup was not found. Install it from https://jrsoftware.org/isinfo.php or pass -Iscc <path to ISCC.exe>.' }
}

# No debug information, because it would put this computer's folder names in the public exe.
dotnet publish "$root\src" -c Release -o "$root\dist\app" -p:DebugType=none -nologo -v quiet
if ($LASTEXITCODE -ne 0) { throw 'The program did not build.' }

& $Iscc /Qp "$PSScriptRoot\AltGrAccents.iss"
if ($LASTEXITCODE -ne 0) { throw 'The installer did not build.' }

Get-Item "$root\dist\AltGrAccents-Setup.exe", "$root\dist\app\AltGrAccents.exe" | Get-FileHash | Format-List Path, Hash
