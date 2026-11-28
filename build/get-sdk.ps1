# SPDX-License-Identifier: GPL-3.0-or-later
# Copyright (C) 2026 Dominik Poschinger
# Downloads the UeBar.Sdk package (and with -Portable the portable exe) from the ue-bar release named in
# Directory.Build.props into packages/. Needs the GitHub CLI (gh). The SDK is never copied into this repository.
param([switch]$Portable)
$ErrorActionPreference = "Stop"
$root = Split-Path -Parent $PSScriptRoot
[xml]$props = Get-Content (Join-Path $root "Directory.Build.props")
$group = $props.Project.PropertyGroup | Select-Object -First 1
$sdk = $group.UeBarSdkVersion
$release = $group.UeBarRelease
$packages = Join-Path $root "packages"
New-Item -ItemType Directory -Force $packages | Out-Null
if (-not (Test-Path (Join-Path $packages "UeBar.Sdk.$sdk.nupkg"))) {
    gh release download $release -R ueD0minik/ue-bar -p "UeBar.Sdk.$sdk.nupkg" -D $packages --clobber
    if ($LASTEXITCODE -ne 0) { throw "UeBar.Sdk $sdk not found in the ue-bar release $release" }
}
Write-Host "UeBar.Sdk $sdk from ue-bar $release"
if ($Portable) {
    gh release download $release -R ueD0minik/ue-bar -p "ueBar-*-portable.exe" -D $packages --clobber
    if ($LASTEXITCODE -ne 0) { throw "Portable exe not found in the ue-bar release $release" }
}
