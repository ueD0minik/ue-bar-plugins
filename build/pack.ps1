# SPDX-License-Identifier: GPL-3.0-or-later
# Copyright (C) 2026 Dominik Poschinger
# Packs one plugin for a release into dist/:
#   ueBar-plugin-<id>-<version>.zip                  the plugin - "Settings -> Plugins -> Add plugin ..." in ue Bar
#   ueBar-<app>-portable-<id>-<version>.zip          with -Portable: the newest portable ue Bar (ueBar-portable.exe) and the
#                                                    plugin next to it (plugins\<id>\) - unzip anywhere and start, nothing to
#                                                    install. Needs build/get-sdk.ps1 -Portable first.
# The portable must offer the plugin interface the plugin needs (same major, minor not lower) - otherwise it stops.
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
    $portableDir = Join-Path $root "packages/portable"
    $infoFile = Join-Path $portableDir "portable.json"
    if (-not (Test-Path $infoFile)) { throw "No portable exe in packages/portable - run build/get-sdk.ps1 -Portable first" }
    $info = Get-Content $infoFile -Raw | ConvertFrom-Json

    # The portable must be able to load the plugin: same major version, at least the plugin's minor version.
    $need = [version]("$($manifest.sdkVersion).0")
    if (-not $info.sdk) { throw "The ue-bar release $($info.tag) does not say its plugin interface (no UeBar.Sdk package) - nothing is packed" }
    $offer = [version]$info.sdk
    if ($offer.Major -ne $need.Major -or $offer.Minor -lt $need.Minor) {
        throw "The portable ue Bar $($info.version) offers plugin interface $($offer.Major).$($offer.Minor), but $id $version needs $($manifest.sdkVersion) - nothing is packed"
    }

    $stage = Join-Path $dist "stage-portable"
    if (Test-Path $stage) { Remove-Item -Recurse -Force $stage }
    New-Item -ItemType Directory -Force (Join-Path $stage "plugins") | Out-Null
    Copy-Item (Join-Path $portableDir $info.exe) (Join-Path $stage "ueBar-portable.exe")
    Copy-Item -Recurse (Join-Path $src "bin/Release/plugin/$id") (Join-Path $stage "plugins/$id")
    $portableZip = Join-Path $dist "ueBar-$($info.version)-portable-$id-$version.zip"
    Compress-Archive -Path (Join-Path $stage "*") -DestinationPath $portableZip -Force
    Remove-Item -Recurse -Force $stage
    Write-Host "Portable: $portableZip (ue Bar $($info.version), interface $($offer.Major).$($offer.Minor), plugins\$id)"
}
