<#
.SYNOPSIS
  Publish Styria and build its Windows installer (.msi).

.DESCRIPTION
  Requires the WiX Toolset v5 on PATH, with its UI extension:
    dotnet tool install --global wix --version 5.0.2
    wix extension add -g WixToolset.UI.wixext/5.0.2
  Output: dist\publish (the published program, which the portable zip is made from) and
  dist\installer\Styria-<version>-x64.msi

.PARAMETER Manufacturer
  Publisher name shown in Windows' installed-apps list.
#>
param([string]$Manufacturer = "CodeGator")

$ErrorActionPreference = "Stop"
$root = Split-Path -Parent $PSScriptRoot
Set-Location $root

$project = "src/Styria.App/Styria.App.csproj"
$publish = Join-Path $root "dist\publish"
if (Test-Path $publish) { Remove-Item -Recurse -Force $publish }

Write-Host "Publishing Styria..."
dotnet publish $project --configuration Release --runtime win-x64 --self-contained --output $publish
if ($LASTEXITCODE -ne 0) { throw "dotnet publish failed" }

# The version is the one in Directory.Build.props (MSI versions are major.minor.patch).
$version = (dotnet msbuild $project -getProperty:Version).Trim()
$version = ($version -split "[-+]")[0]

$out = Join-Path $root "dist\installer"
New-Item -ItemType Directory -Force $out | Out-Null
$msi = Join-Path $out "Styria-$version-x64.msi"

# The installer shows the license as rich text.
$license = Join-Path $out "license.rtf"
$body = (Get-Content -LiteralPath LICENSE -Raw) -replace '([\\{}])', '\$1' -replace '\r?\n\r?\n', '\par\par ' -replace '\r?\n', ' '
Set-Content -LiteralPath $license -Encoding ascii -Value "{\rtf1\ansi{\fonttbl{\f0 Segoe UI;}}\f0\fs18 $body}"

Write-Host "Building installer $msi ..."
wix build installer\styria.wxs -arch x64 -ext WixToolset.UI.wixext `
    -d "Version=$version" `
    -d "Manufacturer=$Manufacturer" `
    -d "BinDir=$publish" `
    -d "IconFile=$(Join-Path $root 'src\Styria.App\Assets\styria.ico')" `
    -d "License=$license" `
    -o $msi
if ($LASTEXITCODE -ne 0) { throw "wix build failed" }
Write-Host "Done: $msi"
