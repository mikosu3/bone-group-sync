# Creates bin\BoneGroupSync-<tag>.zip for a release. Run test-stub.ps1 first.
# Usage: powershell -ExecutionPolicy Bypass -File package.ps1 -Tag v1.0.0
param([Parameter(Mandatory = $true)][string]$Tag)
$ErrorActionPreference = 'Stop'
$dll = Join-Path $PSScriptRoot 'bin\stub\BoneGroupSync.dll'
$version = [Reflection.AssemblyName]::GetAssemblyName($dll).Version.ToString(3)
if ($Tag -cne "v$version") { throw "tag $Tag does not match the plugin version $version (src\Plugin.cs)" }
if (-not (Select-String -Quiet -SimpleMatch "Version { get { return `"$version`"; } }" "$PSScriptRoot\src\Plugin.cs")) { throw 'Version and AssemblyVersion differ in src\Plugin.cs' }

$work = Join-Path $PSScriptRoot 'bin\package'
New-Item -ItemType Directory -Force $work | Out-Null
Copy-Item $dll $work
Copy-Item "$PSScriptRoot\README.md" "$work\README.txt"
Copy-Item "$PSScriptRoot\LICENSE" "$work\LICENSE.txt"
& "$PSScriptRoot\update-link.ps1" -Tag $Tag -Path "$work\README.txt"
$zip = Join-Path $PSScriptRoot "bin\BoneGroupSync-$Tag.zip"
Compress-Archive -Force "$work\BoneGroupSync.dll", "$work\README.txt", "$work\LICENSE.txt" $zip
$zip
