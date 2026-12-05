# SPDX-License-Identifier: GPL-3.0-or-later
# Copyright (C) 2026 Dominik Poschinger
# Downloads the UeBar.Sdk package the plugins are built against (from the ue-bar release named in Directory.Build.props)
# into packages/. With -Portable also the portable exe of the NEWEST ue-bar release (for the "portable + plugin" ZIP),
# its checksum file if the release has one, and that release's SDK package name (it says which plugin interface the
# portable offers). Needs the GitHub CLI (gh). The SDK is never copied into this repository.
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
    $latest = gh release view -R ueD0minik/ue-bar --json tagName,assets | ConvertFrom-Json
    if ($LASTEXITCODE -ne 0 -or -not $latest) { throw "The newest ue-bar release could not be read" }
    $portableDir = Join-Path $packages "portable"
    if (Test-Path $portableDir) { Remove-Item -Recurse -Force $portableDir }
    New-Item -ItemType Directory -Force $portableDir | Out-Null
    $names = @($latest.assets | ForEach-Object { $_.name })
    $exe = $names | Where-Object { $_ -like "ueBar-*-portable.exe" } | Select-Object -First 1
    if (-not $exe) { throw "No portable exe in the newest ue-bar release $($latest.tagName)" }
    gh release download $latest.tagName -R ueD0minik/ue-bar -p $exe -D $portableDir --clobber
    if ($LASTEXITCODE -ne 0) { throw "Download of $exe failed" }

    # A checksum file in the release ("*.sha256" listing the exe) is checked; without one the download is taken as is.
    $sums = $names | Where-Object { $_ -like "*.sha256" -or $_ -like "*SHA256SUMS*" }
    $checked = $false
    foreach ($sum in $sums) {
        gh release download $latest.tagName -R ueD0minik/ue-bar -p $sum -D $portableDir --clobber
        $line = Get-Content (Join-Path $portableDir $sum) | Where-Object { $_ -match [regex]::Escape($exe) } | Select-Object -First 1
        if ($line) {
            $expected = ($line -split '\s+')[0].ToLowerInvariant()
            $actual = (Get-FileHash (Join-Path $portableDir $exe) -Algorithm SHA256).Hash.ToLowerInvariant()
            if ($expected -ne $actual) { throw "Checksum of $exe does not match $sum" }
            $checked = $true
        }
    }

    $hostSdk = $names | Where-Object { $_ -like "UeBar.Sdk.*.nupkg" } | Select-Object -First 1
    $info = [ordered]@{
        tag = $latest.tagName
        exe = $exe
        version = ($exe -replace '^ueBar-', '' -replace '-portable\.exe$', '')
        sdk = if ($hostSdk) { $hostSdk -replace '^UeBar\.Sdk\.', '' -replace '\.nupkg$', '' } else { "" }
        checksum = $checked
    }
    $info | ConvertTo-Json | Set-Content (Join-Path $portableDir "portable.json") -Encoding utf8
    Write-Host "Portable $($info.version) from ue-bar $($info.tag) (plugin interface $($info.sdk), checksum checked: $checked)"
}
