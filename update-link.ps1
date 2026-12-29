# Points the download link in README.md at the zip of the given release. Used by package.ps1 and GitHub Actions.
param([Parameter(Mandatory = $true)][string]$Tag, [string]$Path)
$ErrorActionPreference = 'Stop'
# Windows PowerShell 5.1 leaves $PSScriptRoot empty in the param block here
if (-not $Path) { $Path = Join-Path $PSScriptRoot 'README.md' }
if ($Tag -cnotmatch '^v\d+\.\d+\.\d+$') { throw "unexpected tag: $Tag" }
$text = [IO.File]::ReadAllText($Path)
$link = [regex]'\[[^\]]*\]\((https://github\.com/[^/]+/[^/]+/releases)/[^)]*\.zip\)'
if ($link.Matches($text).Count -ne 1) { throw "expected exactly one zip link in $Path" }
$text = $link.Replace($text, "[BoneGroupSync-$Tag.zip](`$1/download/$Tag/BoneGroupSync-$Tag.zip)")
[IO.File]::WriteAllText($Path, $text)
