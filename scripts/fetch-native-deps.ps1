param(
    [string]$ThirdPartyRoot = (Join-Path $PSScriptRoot "..\native\third_party")
)

$ErrorActionPreference = "Stop"

$MiniaudioVersion = "0.11.26"
$SteamAudioVersion = "4.8.1"

$miniaudioDir = Join-Path $ThirdPartyRoot "miniaudio"
$miniaudioHeader = Join-Path $miniaudioDir "miniaudio.h"

if (-not (Test-Path $miniaudioHeader)) {
    New-Item -ItemType Directory -Force -Path $miniaudioDir | Out-Null
    $url = "https://raw.githubusercontent.com/mackron/miniaudio/$MiniaudioVersion/miniaudio.h"
    Write-Host "[Download] miniaudio $MiniaudioVersion -> $miniaudioHeader"
    Invoke-WebRequest -Uri $url -OutFile $miniaudioHeader
}
else {
    Write-Host "[OK] miniaudio.h already present."
}

$steamRoot = Join-Path $ThirdPartyRoot "steamaudio"
$steamInclude = Join-Path $steamRoot "include"
$steamLib = Join-Path $steamRoot "lib\windows-x64"
$phononDll = Join-Path $steamLib "phonon.dll"
$phononLib = Join-Path $steamLib "phonon.lib"
$phononHeader = Join-Path $steamInclude "phonon.h"

if (-not ((Test-Path $phononDll) -and (Test-Path $phononLib) -and (Test-Path $phononHeader))) {
    New-Item -ItemType Directory -Force -Path $steamInclude | Out-Null
    New-Item -ItemType Directory -Force -Path $steamLib | Out-Null

    $zipUrl = "https://github.com/ValveSoftware/steam-audio/releases/download/v$SteamAudioVersion/steamaudio_$SteamAudioVersion.zip"
    $tempZip = Join-Path ([System.IO.Path]::GetTempPath()) "steamaudio_$SteamAudioVersion-$([Guid]::NewGuid().ToString('N')).zip"

    try {
        Write-Host "[Download] Steam Audio $SteamAudioVersion -> $tempZip"
        Invoke-WebRequest -Uri $zipUrl -OutFile $tempZip

        Add-Type -AssemblyName System.IO.Compression.FileSystem
        $archive = [System.IO.Compression.ZipFile]::OpenRead($tempZip)
        try {
            foreach ($entry in $archive.Entries) {
                if ([string]::IsNullOrEmpty($entry.Name)) {
                    continue
                }

                $normalized = $entry.FullName -replace '\\', '/'
                if ($normalized -match '^steamaudio/include/(.+)$') {
                    $rel = $Matches[1] -replace '/', '\'
                    $dest = Join-Path $steamInclude $rel
                    New-Item -ItemType Directory -Force -Path ([System.IO.Path]::GetDirectoryName($dest)) | Out-Null
                    [System.IO.Compression.ZipFileExtensions]::ExtractToFile($entry, $dest, $true)
                }
                elseif ($normalized -match '^steamaudio/lib/windows-x64/(.+)$') {
                    $rel = $Matches[1] -replace '/', '\'
                    $dest = Join-Path $steamLib $rel
                    New-Item -ItemType Directory -Force -Path ([System.IO.Path]::GetDirectoryName($dest)) | Out-Null
                    [System.IO.Compression.ZipFileExtensions]::ExtractToFile($entry, $dest, $true)
                }
            }
        }
        finally {
            $archive.Dispose()
        }
    }
    finally {
        if (Test-Path $tempZip) {
            Remove-Item -Force $tempZip
        }
    }

    if (-not ((Test-Path $phononDll) -and (Test-Path $phononLib) -and (Test-Path $phononHeader))) {
        throw "Steam Audio extraction incomplete: missing phonon.h, phonon.lib, or phonon.dll."
    }

    Write-Host "[OK] Steam Audio $SteamAudioVersion extracted to $steamRoot"
}
else {
    Write-Host "[OK] Steam Audio binaries and headers already present."
}
