# Builds the plugin and runs the ordering tests without PMXEditor, using a hand-written stand-in for its API.
# Used by GitHub Actions. build.ps1 does the same against the real PMXEditor.
$ErrorActionPreference = 'Stop'
$csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$out = Join-Path $PSScriptRoot 'bin\stub'
New-Item -ItemType Directory -Force $out | Out-Null

& $csc /nologo /utf8output /codepage:65001 /warnaserror /target:library "/out:$out\PEPlugin.dll" "$PSScriptRoot\test\PluginApiStub.cs"
if ($LASTEXITCODE) { throw 'stub build failed' }
& $csc /nologo /utf8output /codepage:65001 /warnaserror /optimize /platform:anycpu /target:library "/out:$out\BoneGroupSync.dll" "/reference:$out\PEPlugin.dll" "$PSScriptRoot\src\*.cs"
if ($LASTEXITCODE) { throw 'plugin build failed' }
& $csc /nologo /utf8output /codepage:65001 /warnaserror /define:STUB /target:exe "/out:$out\Tests.exe" "/reference:$out\PEPlugin.dll" "/reference:$out\BoneGroupSync.dll" "$PSScriptRoot\test\Tests.cs"
if ($LASTEXITCODE) { throw 'test build failed' }
& "$out\Tests.exe"
if ($LASTEXITCODE) { throw 'tests failed' }
