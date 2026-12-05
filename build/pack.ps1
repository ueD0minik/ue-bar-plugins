# SPDX-License-Identifier: GPL-3.0-or-later
# Copyright (C) 2026 Dominik Poschinger
# Packs one plugin for a release into dist/:
#   ueBar-plugin-<id>-<version>.zip   the plugin in ONE folder named after its ID (<id>/plugin.json, ...):
#                                     - next to the portable ue Bar: put the ZIP into plugins\ as it is (plug and play),
#                                       or unzip it there, which gives plugins\<id>\
#                                     - installed ue Bar: Settings -> Plugins -> Add plugin ...
#   SHA256SUMS                        SHA-256 of the ZIP (format of sha256sum; check with Get-FileHash)
# Since P3-2 there is no "portable + plugin" package any more - the portable exe comes from the ue-bar release.
# Call:  powershell -File build/pack.ps1 -Plugin claude
param([Parameter(Mandatory)][string]$Plugin)
$ErrorActionPreference = "Stop"
Add-Type -AssemblyName System.IO.Compression, System.IO.Compression.FileSystem

# A ZIP that holds the folder itself (<name>/...), entries always with "/" (Windows PowerShell 5.1 would write "\").
function New-FolderZip([string]$Folder, [string]$Zip) {
    $Folder = (Resolve-Path $Folder).Path.TrimEnd('\', '/')
    $name = Split-Path -Leaf $Folder
    if (Test-Path $Zip) { Remove-Item $Zip -Force }
    $archive = [IO.Compression.ZipFile]::Open($Zip, [IO.Compression.ZipArchiveMode]::Create)
    try {
        foreach ($file in Get-ChildItem $Folder -Recurse -File) {
            $relative = $file.FullName.Substring($Folder.Length + 1).Replace('\', '/')
            [void][IO.Compression.ZipFileExtensions]::CreateEntryFromFile($archive, $file.FullName, "$name/$relative", [IO.Compression.CompressionLevel]::Optimal)
        }
    } finally {
        $archive.Dispose()
    }
}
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

# PackPlugin stages the plugin folder bin/Release/plugin/<id>/ - the ZIP holds exactly that folder.
$folder = Join-Path $src "bin/Release/plugin/$id"
if (-not (Test-Path (Join-Path $folder "plugin.json"))) { throw "No plugin folder at $folder" }
$zip = Join-Path $dist "ueBar-plugin-$id-$version.zip"
New-FolderZip $folder $zip
Write-Host "Plugin:     $zip"

# Checksums of what this release publishes ("<sha256>  <file>", lower case, LF, no BOM).
$hash = (Get-FileHash $zip -Algorithm SHA256).Hash.ToLowerInvariant()
$sums = Join-Path $dist "SHA256SUMS"
[IO.File]::WriteAllText($sums, "$hash  $(Split-Path -Leaf $zip)`n", (New-Object Text.UTF8Encoding($false)))
Write-Host "Checksums:  $sums"
