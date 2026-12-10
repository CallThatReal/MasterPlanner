# Copyright (C) 2026 MasterPlanner contributors.
# SPDX-License-Identifier: GPL-3.0-or-later

#Requires -Version 5.1
[CmdletBinding()]
param(
    [ValidatePattern('\A\d+\.\d+\.\d+(?:-[0-9A-Za-z-]+(?:\.[0-9A-Za-z-]+)*)?\z')]
    [string]$Version
)

$ErrorActionPreference = 'Stop'

trap {
    [Console]::Error.WriteLine("Packaging failed: $($_.Exception.Message)")
    exit 1
}

$AddonName = 'MasterPlanner'
$root = Split-Path -Parent $PSScriptRoot
$build = Join-Path $root "src\MasterPlanner\bin\Release\net10.0"
$fileNames = @('MasterPlanner.dll', 'MasterPlanner.Core.dll')
$files = foreach ($name in $fileNames) {
    $path = Join-Path $build $name
    if (-not (Test-Path -LiteralPath $path -PathType Leaf)) {
        throw "Missing Release output $name. Run .\scripts\build.cmd first."
    }
    Get-Item -LiteralPath $path
}
$licenseFiles = foreach ($name in 'LICENSE', 'LICENSE-EXCEPTION') {
    $file = Get-Item -LiteralPath (Join-Path $root $name)
    if ($file -isnot [IO.FileInfo] -or $file.Length -eq 0) { throw "Missing or empty $name." }
    $file
}
$files = @($files) + @($licenseFiles)

Add-Type -AssemblyName System.IO.Compression
Add-Type -AssemblyName System.IO.Compression.FileSystem
$artifacts = Join-Path $root 'artifacts'
[IO.Directory]::CreateDirectory($artifacts) | Out-Null
$suffix = if ($Version) { $Version } else { "Release" }
$destination = Join-Path $artifacts "$AddonName-$suffix.zip"
$staged = Join-Path $artifacts ('.package-' + [guid]::NewGuid().ToString('N') + '.tmp')
$stagedCreated = $false
try {
    $stream = [IO.File]::Open($staged, [IO.FileMode]::CreateNew)
    $stagedCreated = $true
    try {
        $zip = [IO.Compression.ZipArchive]::new($stream, [IO.Compression.ZipArchiveMode]::Create)
        try {
            foreach ($file in $files) {
                [IO.Compression.ZipFileExtensions]::CreateEntryFromFile(
                    $zip, $file.FullName, "mods/$AddonName/$($file.Name)", [IO.Compression.CompressionLevel]::Optimal
                ) | Out-Null
            }
        }
        finally { $zip.Dispose() }
    }
    finally { $stream.Dispose() }

    $verifiedStream = [IO.File]::Open($staged, 'Open', 'Read', 'Read')
    try {
        $zip = [IO.Compression.ZipArchive]::new($verifiedStream, [IO.Compression.ZipArchiveMode]::Read, $true)
        try {
            if ($zip.Entries.Count -ne $files.Count) { throw 'Unexpected archive entry count.' }
            foreach ($file in $files) {
                $entry = $zip.GetEntry("mods/$AddonName/$($file.Name)")
                if ($null -eq $entry) { throw "Archive is missing $($file.Name)." }
                $entryStream = $entry.Open()
                try { $hash = (Get-FileHash -InputStream $entryStream -Algorithm SHA256).Hash }
                finally { $entryStream.Dispose() }
                if ($hash -ne (Get-FileHash -LiteralPath $file.FullName -Algorithm SHA256).Hash) {
                    throw "Archive hash mismatch for $($file.Name)."
                }
            }
        }
        finally { $zip.Dispose() }

        if ($Version) {
            $verifiedStream.Position = 0
            $digest = (Get-FileHash -InputStream $verifiedStream -Algorithm SHA256).Hash.ToLowerInvariant()
        }
    }
    finally { $verifiedStream.Dispose() }

    if ([IO.File]::Exists($destination)) {
        [IO.File]::Replace($staged, $destination, [System.Management.Automation.Language.NullString]::Value)
    }
    else {
        [IO.File]::Move($staged, $destination)
    }
    Write-Output "Packaged and verified artifacts/$AddonName-$suffix.zip"
    if ($digest) { Write-Output "SHA-256: $digest" }
}
finally {
    if ($stagedCreated) { [IO.File]::Delete($staged) }
}
