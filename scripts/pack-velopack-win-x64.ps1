[CmdletBinding()]
param(
    [string]$Version = "",
    [string]$PublishDir = "",
    [string]$ReleasesDir = "",
    [switch]$SkipPublish,
    [switch]$SkipNativeBuild,
    [switch]$IncludeSeededData,
    [string]$RepoUrl = "",
    [string]$GithubToken = ""
)

$ErrorActionPreference = "Stop"

$repoRoot = [System.IO.Path]::GetFullPath((Join-Path $PSScriptRoot ".."))

if ([string]::IsNullOrWhiteSpace($Version)) {
    $gitTag = (& git -C $repoRoot describe --tags --abbrev=0 --match "v*" 2>$null)
    if ($LASTEXITCODE -eq 0 -and -not [string]::IsNullOrWhiteSpace($gitTag)) {
        $Version = $gitTag.Trim().TrimStart('v', 'V')
    }
    else {
        $Version = "1.1.0"
    }
}
else {
    $Version = $Version.Trim().TrimStart('v', 'V')
}

if ([string]::IsNullOrWhiteSpace($PublishDir)) {
    $PublishDir = Join-Path $repoRoot "bin\publish\win-x64"
}
else {
    $PublishDir = [System.IO.Path]::GetFullPath($PublishDir)
}

if ([string]::IsNullOrWhiteSpace($ReleasesDir)) {
    $ReleasesDir = Join-Path $repoRoot "bin\releases\win-x64"
}
else {
    $ReleasesDir = [System.IO.Path]::GetFullPath($ReleasesDir)
}

Write-Host "=== Auralizer Packaging Velopack (win-x64) ===" -ForegroundColor Cyan
Write-Host "Version     : $Version"
Write-Host "Publish Dir : $PublishDir"
Write-Host "Releases Dir: $ReleasesDir"

if (-not $SkipPublish) {
    $publishScript = Join-Path $PSScriptRoot "publish-win-x64.ps1"
    $publishParams = @{
        OutputDir = $PublishDir
        Version   = $Version
    }
    if ($SkipNativeBuild) {
        $publishParams.SkipNativeBuild = $true
    }
    if ($IncludeSeededData) {
        $publishParams.IncludeSeededData = $true
    }

    & $publishScript @publishParams
}
elseif (-not (Test-Path (Join-Path $PublishDir "Auralizer.UI.exe"))) {
    throw "Répertoire publié invalide ou incomplet : $PublishDir"
}

Write-Host "`n[Velopack 1/3] Restauration de l'outil vpk..."
Push-Location $repoRoot
try {
    & dotnet tool restore
    if ($LASTEXITCODE -ne 0) {
        throw "Échec dotnet tool restore (code $LASTEXITCODE)."
    }

    if (Test-Path $ReleasesDir) {
        Remove-Item -Recurse -Force $ReleasesDir
    }
    New-Item -ItemType Directory -Force -Path $ReleasesDir | Out-Null

    if (-not [string]::IsNullOrWhiteSpace($RepoUrl)) {
        Write-Host "`n[Velopack 2/3] Téléchargement des releases précédentes pour génération des deltas..."
        $downloadArgs = @(
            "vpk", "download", "github",
            "--repoUrl", $RepoUrl,
            "--outputDir", $ReleasesDir
        )
        if (-not [string]::IsNullOrWhiteSpace($GithubToken)) {
            $downloadArgs += @("--token", $GithubToken)
        }

        & dotnet @downloadArgs
        if ($LASTEXITCODE -ne 0) {
            Write-Host "[Info] Aucune release Velopack précédente trouvée (première publication ou dépôt sans release). Poursuite sans delta." -ForegroundColor Yellow
        }
    }
    else {
        Write-Host "`n[Velopack 2/3] Téléchargement des releases précédentes ignoré (-RepoUrl non renseigné)."
    }

    $iconPath = Join-Path $repoRoot "src\Auralizer.UI\Assets\auralizer.ico"
    if (-not (Test-Path $iconPath)) {
        throw "Icône applicative introuvable : $iconPath"
    }

    Write-Host "`n[Velopack 3/3] Génération de l'installeur et des packages Velopack..."
    & dotnet vpk pack `
        --packId "Auralizer" `
        --packTitle "Auralizer" `
        --packAuthors "JustVNRR" `
        --packVersion $Version `
        --packDir $PublishDir `
        --mainExe "Auralizer.UI.exe" `
        --icon $iconPath `
        --runtime "win-x64" `
        --framework "vcredist143-x64" `
        --outputDir $ReleasesDir
    if ($LASTEXITCODE -ne 0) {
        throw "Échec dotnet vpk pack (code $LASTEXITCODE)."
    }
}
finally {
    Pop-Location
}

$expectedFiles = @(
    "Auralizer-win-Setup.exe",
    "Auralizer-win-Portable.zip",
    "Auralizer-$Version-full.nupkg",
    "releases.win.json"
)

foreach ($file in $expectedFiles) {
    $fullPath = Join-Path $ReleasesDir $file
    if (-not (Test-Path $fullPath)) {
        throw "Artefact Velopack attendu manquant : $fullPath"
    }
}

Write-Host "`n[OK] Artefacts Velopack prêts dans : $ReleasesDir" -ForegroundColor Green
Get-ChildItem -Path $ReleasesDir | Select-Object Name, Length | Format-Table -AutoSize
