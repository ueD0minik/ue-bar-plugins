# SPDX-License-Identifier: GPL-3.0-or-later
# Copyright (C) 2026 Dominik Poschinger
# Packs one plugin for a release into dist/:
#   ueBar-plugin-<id>-<version>.zip      the plugin - "Settings -> Plugins -> Add plugin ..." in ue Bar
#   ueBar-portable-<id>-<version>.zip    with -Portable: the portable ue Bar exe and the plugin next to it (plugins\<id>\),
#                                         unzip anywhere (a stick, a school share) and start - nothing to install
# Call:  powershell -File build/pack.ps1 -Plugin claude [-Portable]
param([Parameter(Mandatory)][string]$Plugin, [switch]$Portable)
$ErrorActionPreference = "Stop"
$root = Split-Path -Parent $PSScriptRoot
$src = Join-Path $root "$Plugin/src"
$manifest = Get-Content (Join-Path $src "plugin.json") -Raw | ConvertFrom-Json
$id = $manifest.id
$version = $manifest.version
$dist = Join-Path $root "dist"
New-Item -ItemType Directory -Force $dist | Out-Null
$project = Get-ChildItem $src -Filter *.csproj | Select-Object -First 1
dotnet build $project.FullName -c Release -t:PackPlugin --nologo -v q
if ($LASTEXITCODE -ne 0) { throw "PackPlugin failed" }
$zip = Join-Path $dist "ueBar-plugin-$id-$version.zip"
Copy-Item (Join-Path $src "bin/Release/plugin/$id-$version.zip") $zip -Force
Write-Host "Plugin:   $zip"

if ($Portable) {
    $exe = Get-ChildItem (Join-Path $root "packages") -Filter "ueBar-*-portable.exe" | Select-Object -First 1
    if (-not $exe) { throw "No portable exe in packages/ - run build/get-sdk.ps1 -Portable first" }
    $stage = Join-Path $dist "stage-portable"
    if (Test-Path $stage) { Remove-Item -Recurse -Force $stage }
    New-Item -ItemType Directory -Force (Join-Path $stage "plugins") | Out-Null
    Copy-Item $exe.FullName (Join-Path $stage "ueBar.exe")
    Copy-Item -Recurse (Join-Path $src "bin/Release/plugin/$id") (Join-Path $stage "plugins/$id")
    $portableZip = Join-Path $dist "ueBar-portable-$id-$version.zip"
    Compress-Archive -Path (Join-Path $stage "*") -DestinationPath $portableZip -Force
    Remove-Item -Recurse -Force $stage
    Write-Host "Portable: $portableZip ($($exe.Name) + plugins\$id)"
}
