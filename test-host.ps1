# Runs the plugin inside a temporary copy of PMXEditor. Run build.ps1 first.
param(
    [string]$PmxEditor = (Join-Path $PSScriptRoot '..\PmxEditor_0273'),
    [string]$Plugin = (Join-Path $PSScriptRoot 'bin\BoneGroupSync.dll'),
    [string]$Work = (Join-Path ([IO.Path]::GetTempPath()) ('bgs-' + [guid]::NewGuid()))
)
$ErrorActionPreference = 'Stop'
$csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$copy = Join-Path $Work 'editor'
New-Item -ItemType Directory -Force $Work | Out-Null
Copy-Item -Recurse $PmxEditor $copy
$user = Join-Path $copy '_plugin\User'
New-Item -ItemType Directory -Force $user | Out-Null
Copy-Item $Plugin $user
& $csc /nologo /utf8output /codepage:65001 /target:library "/out:$user\HostTest.dll" "/reference:$copy\Lib\PEPlugin\PEPlugin.dll" "/reference:$copy\Lib\SlimDX\x64\SlimDX.dll" "/reference:$user\BoneGroupSync.dll" "$PSScriptRoot\test\HostTest.cs"
if ($LASTEXITCODE) { throw 'host test build failed' }

$env:BGS_DIR = $Work
$env:BGS_LOG = Join-Path $Work 'log.txt'
$env:BGS_BASE = Join-Path $copy '_data\img\vax.pmx'
$process = Start-Process "$copy\PmxEditor_x64.exe" -WorkingDirectory $copy -PassThru
try {
    $limit = (Get-Date).AddSeconds(45)
    while (-not (Test-Path $env:BGS_LOG) -and -not $process.HasExited -and (Get-Date) -lt $limit) { Start-Sleep -Milliseconds 300 }
    Start-Sleep -Milliseconds 300
} finally {
    if (-not $process.HasExited) { Stop-Process -Id $process.Id -Force }
}
"work: $Work"
if (-not (Test-Path $env:BGS_LOG)) { throw 'no result from PMXEditor' }
$log = Get-Content $env:BGS_LOG -Encoding UTF8
$log
if (($log -match '^FAIL') -or ($log -notcontains 'DONE')) { throw 'host tests failed' }