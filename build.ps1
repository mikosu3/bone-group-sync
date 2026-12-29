# Usage: powershell -ExecutionPolicy Bypass -File build.ps1 [-PmxEditor <dir>] [-Install]
param(
    [string]$PmxEditor = (Join-Path $PSScriptRoot '..\PmxEditor_0273'),
    [switch]$Install
)
$ErrorActionPreference = 'Stop'
$csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$out = Join-Path $PSScriptRoot 'bin'
$api = Join-Path $PmxEditor 'Lib\PEPlugin\PEPlugin.dll'
$src = Join-Path $PSScriptRoot 'src'
New-Item -ItemType Directory -Force $out | Out-Null

& $csc /nologo /utf8output /codepage:65001 /warnaserror /optimize /platform:anycpu /target:library "/out:$out\BoneGroupSync.dll" "/reference:$api" "$src\*.cs"
if ($LASTEXITCODE) { throw 'plugin build failed' }
& $csc /nologo /utf8output /codepage:65001 /platform:anycpu /target:exe "/out:$out\Tests.exe" "/reference:$api" "/reference:$out\BoneGroupSync.dll" "$PSScriptRoot\test\Tests.cs"
if ($LASTEXITCODE) { throw 'test build failed' }
& "$out\Tests.exe" $PmxEditor
if ($LASTEXITCODE) { throw 'tests failed' }

if ($Install) {
    $dir = Join-Path $PmxEditor '_plugin\User'
    New-Item -ItemType Directory -Force $dir | Out-Null
    Copy-Item "$out\BoneGroupSync.dll" $dir
    "installed: $dir\BoneGroupSync.dll"
}
