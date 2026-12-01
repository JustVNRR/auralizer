param(
    [string]$TargetDir = (Join-Path $PSScriptRoot "..\data\hrtf")
)

$ErrorActionPreference = "Stop"

$catalogPath = Join-Path $PSScriptRoot "..\assets\hrtf\catalog.json"
if (-not (Test-Path $catalogPath)) {
    throw "Catalogue HRTF introuvable : $catalogPath"
}

New-Item -ItemType Directory -Force -Path $TargetDir | Out-Null
$catalog = Get-Content -Raw -Path $catalogPath | ConvertFrom-Json

foreach ($entry in $catalog) {
    if ([string]::IsNullOrWhiteSpace($entry.downloadUrl)) {
        continue
    }

    $dest = Join-Path $TargetDir $entry.fileName
    if (Test-Path $dest) {
        Write-Host "[OK] Déjà présent : $dest"
        continue
    }

    Write-Host "[Téléchargement] $($entry.displayName) -> $dest"
    Invoke-WebRequest -Uri $entry.downloadUrl -OutFile $dest
    Write-Host "[OK] Téléchargé : $($entry.fileName)"
}
