[CmdletBinding()]
param(
    [string]$OutputDir = "",
    [string]$Version = "",
    [switch]$IncludeSeededData,
    [switch]$CreateZip,
    [switch]$SkipNativeBuild
)

$ErrorActionPreference = "Stop"

$repoRoot = [System.IO.Path]::GetFullPath((Join-Path $PSScriptRoot ".."))
if ([string]::IsNullOrWhiteSpace($OutputDir)) {
    $OutputDir = Join-Path $repoRoot "bin\publish\win-x64"
}
else {
    $OutputDir = [System.IO.Path]::GetFullPath($OutputDir)
}

Write-Host "=== Auralizer Packaging Windows (win-x64) ===" -ForegroundColor Cyan
Write-Host "Repo Root  : $repoRoot"
Write-Host "Output Dir : $OutputDir"

$nativeOutDir = Join-Path $repoRoot "bin\x64\native\Release"
$uiProj = Join-Path $repoRoot "src\Auralizer.UI\Auralizer.UI.csproj"

if (-not $SkipNativeBuild) {
    $vswhere = "${env:ProgramFiles(x86)}\Microsoft Visual Studio\Installer\vswhere.exe"
    if (-not (Test-Path $vswhere)) {
        throw "vswhere.exe introuvable : Visual Studio 2022/2026 avec C++ MSVC x64 est requis."
    }

    $vsPath = & $vswhere -latest -products * -requires Microsoft.VisualStudio.Component.VC.Tools.x86.x64 -property installationPath
    if ([string]::IsNullOrWhiteSpace($vsPath)) {
        throw "Aucune installation Visual Studio avec outils C++ x64 n'a été détectée."
    }

    $msbuild = Join-Path $vsPath "MSBuild\Current\Bin\amd64\MSBuild.exe"
    if (-not (Test-Path $msbuild)) {
        throw "MSBuild.exe introuvable à '$msbuild'."
    }

    Write-Host "`n[1/4] Compilation des binaires natifs C++20 (Release|x64)..."
    $nativeProjects = @(
        (Join-Path $repoRoot "native\Auralizer.Reverb.FdnLight\Auralizer.Reverb.FdnLight.vcxproj"),
        (Join-Path $repoRoot "native\Auralizer.Reverb.SteamAudio\Auralizer.Reverb.SteamAudio.vcxproj"),
        (Join-Path $repoRoot "native\Auralizer.Native.Engine\Auralizer.Native.Engine.vcxproj")
    )

    foreach ($proj in $nativeProjects) {
        & $msbuild $proj /p:Configuration=Release /p:Platform=x64 /m /v:minimal
        if ($LASTEXITCODE -ne 0) {
            throw "Échec MSBuild pour $proj (code $LASTEXITCODE)."
        }
    }
}
else {
    Write-Host "`n[1/4] Build natif ignoré (-SkipNativeBuild)."
}

if (Test-Path $OutputDir) {
    Remove-Item -Recurse -Force $OutputDir
}
New-Item -ItemType Directory -Force -Path $OutputDir | Out-Null

Write-Host "`n[2/4] Publication autonome .NET 10 (dotnet publish -r win-x64)..."
$publishArgs = @(
    $uiProj,
    "-c", "Release",
    "-r", "win-x64",
    "--self-contained", "true",
    "-p:Platform=x64",
    "-p:PublishSingleFile=false",
    "-o", $OutputDir
)
if (-not [string]::IsNullOrWhiteSpace($Version)) {
    $publishArgs += "-p:Version=$Version"
}

& dotnet publish @publishArgs
if ($LASTEXITCODE -ne 0) {
    throw "Échec dotnet publish (code $LASTEXITCODE)."
}

Write-Host "`n[3/4] Copie des bibliothèques natives et plugins réverbération..."
$requiredNative = @(
    "AuralizerEngine.dll",
    "phonon.dll"
)

foreach ($dll in $requiredNative) {
    $src = Join-Path $nativeOutDir $dll
    if (-not (Test-Path $src)) {
        throw "Binaire natif requis manquant : $src"
    }
    Copy-Item -Path $src -Destination (Join-Path $OutputDir $dll) -Force
}

$thirdPartyWin = Join-Path $repoRoot "native\third_party\steamaudio\lib\windows-x64"
$embreeSrc = Join-Path $thirdPartyWin "embree4.dll"
if (Test-Path $embreeSrc) {
    Copy-Item -Path $embreeSrc -Destination (Join-Path $OutputDir "embree4.dll") -Force
}

$pluginsSrcDir = Join-Path $nativeOutDir "plugins\reverb"
$pluginsDstDir = Join-Path $OutputDir "plugins\reverb"
New-Item -ItemType Directory -Force -Path $pluginsDstDir | Out-Null
Get-ChildItem -Path $pluginsSrcDir -Filter "*.dll" | ForEach-Object {
    Copy-Item -Path $_.FullName -Destination (Join-Path $pluginsDstDir $_.Name) -Force
}

$catalogSrc = Join-Path $repoRoot "assets\hrtf\catalog.json"
if (Test-Path $catalogSrc) {
    $catalogDstDir = Join-Path $OutputDir "assets\hrtf"
    New-Item -ItemType Directory -Force -Path $catalogDstDir | Out-Null
    Copy-Item -Path $catalogSrc -Destination (Join-Path $catalogDstDir "catalog.json") -Force
}

$hrtfAssetsSrc = Join-Path $repoRoot "assets\hrtf"
if (Test-Path $hrtfAssetsSrc) {
    $hrtfAssetsDst = Join-Path $OutputDir "assets\hrtf"
    New-Item -ItemType Directory -Force -Path $hrtfAssetsDst | Out-Null
    Get-ChildItem -Path $hrtfAssetsSrc -Filter "*.sofa" | ForEach-Object {
        Copy-Item -Path $_.FullName -Destination (Join-Path $hrtfAssetsDst $_.Name) -Force
    }
}

$roomsAssetsSrc = Join-Path $repoRoot "assets\rooms"
if (Test-Path $roomsAssetsSrc) {
    $roomsAssetsDst = Join-Path $OutputDir "assets\rooms"
    New-Item -ItemType Directory -Force -Path $roomsAssetsDst | Out-Null
    Get-ChildItem -Path $roomsAssetsSrc -Filter "*.glb" | ForEach-Object {
        Copy-Item -Path $_.FullName -Destination (Join-Path $roomsAssetsDst $_.Name) -Force
    }
}

if ($IncludeSeededData) {
    $dataSrc = Join-Path $repoRoot "data"
    if (Test-Path $dataSrc) {
        $dataDst = Join-Path $OutputDir "data"
        Write-Host "Copie des assets seedés ($dataSrc -> $dataDst)..."
        Copy-Item -Path $dataSrc -Destination $dataDst -Recurse -Force
    }
}

Write-Host "`n[4/4] Validation du package..."
$exePath = Join-Path $OutputDir "Auralizer.UI.exe"
if (-not (Test-Path $exePath)) {
    throw "Exécutable principal manquant : $exePath"
}

$expectedPlugins = @("reverb_steamaudio.dll", "reverb_fdn_light.dll")
foreach ($p in $expectedPlugins) {
    $pluginPath = Join-Path $pluginsDstDir $p
    if (-not (Test-Path $pluginPath)) {
        throw "Plugin réverbération manquant dans le package : $pluginPath"
    }
}

$expectedBundledAssets = @(
    "assets\hrtf\catalog.json",
    "assets\hrtf\hrtfGardnerDiff.sofa",
    "assets\rooms\materials.glb",
    "assets\rooms\Musikverein.glb",
    "assets\rooms\Musikverein_visual.glb"
)
foreach ($relAsset in $expectedBundledAssets) {
    $assetPath = Join-Path $OutputDir $relAsset
    if (-not (Test-Path $assetPath)) {
        throw "Asset embarqué manquant dans le package : $assetPath"
    }
}

if ($CreateZip) {
    $zipPath = Join-Path (Split-Path -Parent $OutputDir) "Auralizer-win-x64.zip"
    if (Test-Path $zipPath) {
        Remove-Item -Force $zipPath
    }
    Compress-Archive -Path (Join-Path $OutputDir "*") -DestinationPath $zipPath -CompressionLevel Optimal
    Write-Host "Archive créée : $zipPath" -ForegroundColor Green
}

Write-Host "`n[OK] Package prêt dans : $OutputDir" -ForegroundColor Green
