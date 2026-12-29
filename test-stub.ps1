# Runs the ordering tests without PMXEditor, using a hand-written stand-in for its API.
# Used by GitHub Actions. build.ps1 runs the same tests against the real PMXEditor.
$ErrorActionPreference = 'Stop'
$csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$out = Join-Path $PSScriptRoot 'bin'
New-Item -ItemType Directory -Force $out | Out-Null

& $csc /nologo /utf8output /codepage:65001 /warnaserror /define:STUB /target:exe "/out:$out\StubTests.exe" "$PSScriptRoot\src\FrameSync.cs" "$PSScriptRoot\test\PluginApiStub.cs" "$PSScriptRoot\test\Tests.cs"
if ($LASTEXITCODE) { throw 'test build failed' }
& "$out\StubTests.exe"
if ($LASTEXITCODE) { throw 'tests failed' }
