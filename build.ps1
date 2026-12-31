# One-click build using the C# compiler that ships with Windows (.NET Framework 4.x).
# Usage (from the touchpad-switch folder): powershell -NoProfile -ExecutionPolicy Bypass -File .\build.ps1
# Note: keep this file ASCII-only so Windows PowerShell 5.1 reads it correctly without a BOM.
$ErrorActionPreference = 'Stop'

$root = $PSScriptRoot
$csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if (-not (Test-Path $csc)) {
    $csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework\v4.0.30319\csc.exe'
}
if (-not (Test-Path $csc)) { throw 'Cannot find the .NET Framework 4.x C# compiler (csc.exe).' }

$dist = Join-Path $root 'dist'
New-Item -ItemType Directory -Path $dist -Force | Out-Null
$sources = @(Get-ChildItem (Join-Path $root 'src') -Filter *.cs | ForEach-Object { $_.FullName })

$compilerArgs = @(
    '/nologo',
    '/target:winexe',
    '/codepage:65001',
    '/optimize+',
    '/nowarn:4014',
    ("/out:" + (Join-Path $dist 'TouchpadSwitch.exe')),
    ("/win32manifest:" + (Join-Path $root 'src\app.manifest')),
    ("/win32icon:" + (Join-Path $root 'assets\app.ico')),
    '/r:System.dll',
    '/r:System.Core.dll',
    '/r:System.Drawing.dll',
    '/r:System.Windows.Forms.dll'
) + $sources

& $csc @compilerArgs
if ($LASTEXITCODE -ne 0) { throw "Build failed with exit code $LASTEXITCODE" }
Get-Item (Join-Path $dist 'TouchpadSwitch.exe') | Select-Object FullName, Length, LastWriteTime | Format-List
