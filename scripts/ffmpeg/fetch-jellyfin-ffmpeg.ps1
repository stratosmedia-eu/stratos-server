# SPDX-License-Identifier: AGPL-3.0-only
# Copyright (c) Stratos Contributors. See LICENSE in the project root.
# Downloads the pinned portable jellyfin-ffmpeg release for Windows x64,
# verifies its published SHA-256 digest from scripts/ffmpeg/version.txt, and unpacks ffmpeg.exe and ffprobe.exe
# into the target folder (default: src\sms\Stratos.MediaServer\ffmpeg).
# Usage: pwsh scripts/ffmpeg/fetch-jellyfin-ffmpeg.ps1 [-TargetDir <path>]

[CmdletBinding()]
param(
    [Parameter(Position = 0)]
    [string]$TargetDir
)

$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest

$ScriptDir = Split-Path -Parent $MyInvocation.MyCommand.Path
$RepoRoot = Resolve-Path (Join-Path $ScriptDir '..\..')

if ([string]::IsNullOrWhiteSpace($TargetDir)) {
    $TargetDir = Join-Path $RepoRoot 'src\sms\Stratos.MediaServer\ffmpeg'
}

$VersionFile = Join-Path $ScriptDir 'version.txt'
$Config = @{}
foreach ($Line in Get-Content -Path $VersionFile) {
    $Trimmed = $Line.Trim()
    if ($Trimmed.Length -eq 0 -or $Trimmed.StartsWith('#')) {
        continue
    }
    $Parts = $Trimmed -split '=', 2
    if ($Parts.Count -eq 2) {
        $Config[$Parts[0].Trim()] = $Parts[1].Trim()
    }
}

$Version = $Config['JELLYFIN_FFMPEG_VERSION']
$ExpectedSha256 = $Config['SHA256_WIN64']
if ([string]::IsNullOrWhiteSpace($Version) -or [string]::IsNullOrWhiteSpace($ExpectedSha256)) {
    throw "Missing JELLYFIN_FFMPEG_VERSION or SHA256_WIN64 in $VersionFile"
}

$AssetName = "jellyfin-ffmpeg_${Version}_portable_win64-clang-gpl.zip"
$DownloadUrl = "https://github.com/jellyfin/jellyfin-ffmpeg/releases/download/v${Version}/${AssetName}"

New-Item -ItemType Directory -Force -Path $TargetDir | Out-Null
$TmpArchive = Join-Path $TargetDir ".jellyfin-ffmpeg-$([Guid]::NewGuid().ToString('N')).zip"

try {
    Write-Host "Downloading $AssetName from $DownloadUrl ..."
    Invoke-WebRequest -Uri $DownloadUrl -OutFile $TmpArchive -UseBasicParsing

    $ActualSha256 = (Get-FileHash -Path $TmpArchive -Algorithm SHA256).Hash.ToLowerInvariant()
    if ($ActualSha256 -ne $ExpectedSha256.ToLowerInvariant()) {
        throw "SHA-256 checksum mismatch for ${AssetName}! Expected: ${ExpectedSha256}, Actual: ${ActualSha256}"
    }

    Write-Host "SHA-256 verified ($ActualSha256). Unpacking into $TargetDir ..."
    Expand-Archive -Path $TmpArchive -DestinationPath $TargetDir -Force
    Write-Host "Installed jellyfin-ffmpeg $Version into $TargetDir"
}
finally {
    if (Test-Path -LiteralPath $TmpArchive) {
        Remove-Item -LiteralPath $TmpArchive -Force
    }
}
