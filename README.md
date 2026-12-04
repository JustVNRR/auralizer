<div align="center">

<img src="assets/auralizer-logo.png" alt="Logo Auralizer" width="88" />

# Auralizer

**Auralisateur binaural 3D temps réel pour Windows (C# / .NET 10 + C++20)**

[![CI](https://img.shields.io/badge/CI-GitHub%20Actions-2088FF?logo=githubactions&logoColor=white)](.github/workflows/ci.yml)
[![CodeQL](https://img.shields.io/badge/CodeQL-Security%20Analysis-24292F?logo=github&logoColor=white)](.github/workflows/codeql.yml)
[![Dependabot](https://img.shields.io/badge/Dependabot-Enabled-025E8C?logo=dependabot&logoColor=white)](.github/dependabot.yml)
[![Docs](https://img.shields.io/badge/Docs-DocFX%20%7C%20GitHub%20Pages-0A66C2?logo=readthedocs&logoColor=white)](https://justvnrr.github.io/auralizer/)
[![License: MIT](https://img.shields.io/badge/License-MIT-green.svg)](https://opensource.org/licenses/MIT)
[![.NET 10](https://img.shields.io/badge/.NET-10.0-512BD4?logo=dotnet&logoColor=white)](https://dotnet.microsoft.com/)
[![C++20](https://img.shields.io/badge/C%2B%2B-20-00599C?logo=cplusplus&logoColor=white)](https://isocpp.org/)
[![Avalonia 12](https://img.shields.io/badge/Avalonia-12.2-8B44AC?logo=avaloniaui&logoColor=white)](https://avaloniaui.net/)
[![Windows x64](https://img.shields.io/badge/Platform-Windows%20x64-0078D6?logo=windows&logoColor=white)](#prérequis)

[En bref](#en-bref) · [Fonctionnalités](#fonctionnalités) · [Démarrage rapide](#démarrage-rapide) · [Guide utilisateur](#guide-utilisateur) · [Architecture](#architecture-et-structure-du-dépôt) · [Documentation](#documentation)

</div>

---

## En bref

**Auralizer** simule en temps réel l'écoute au casque (binaurale HRTF) de sources sonores et d'orchestres complets placés dans des salles de concert modélisées en 3D.

L'application associe une interface **Avalonia MVVM** et un viewport **OpenGL (Silk.NET)** à un moteur audio **C++20 lock-free** basé sur **miniaudio (WASAPI)**, **Valve Steam Audio (`libphonon`)** et **Intel Embree**.

---

## Fonctionnalités

### Audio binaural & HRTF
* Rendu binaural temps réel via **WASAPI** (**miniaudio**) et **Steam Audio (`v4.8.1`)**.
* Gestion multi-utilisateurs avec import de profils **HRTF `.sofa`** (catalogue inclus dont `hrtfGardnerDiff.sofa`, plus profils libres **SADIE II** via `scripts/fetch-hrtf-assets.ps1`).
* Test de localisation **G / C / D** ancré sur la position et l'orientation de l'auditeur actif.

### Acoustique & réverbération modulaire
* Import et inspection de salles **glTF 2.0 (`.glb`)** avec propriétés matériaux 10 bandes → 3 bandes, plus **5 salles embarquées et seedées au démarrage** (`Amphitheater`, `BeauxArts`, `Elmia`, `Musikverein`, `Pleyel` — maquettes acoustiques, visuelles et catalogue `materials.glb`). Les maquettes visuelles, acoustiques et modèles 3D de sources sont conçus en amont dans un modeleur externe tel que **Blender** puis exportés en `.glb` *(voir le [Guide utilisateur](docs/USER_GUIDE.md#modélisation-en-amont-blender--glb))*.
* Maquettes architecturales visuelles dédiées et bascule à chaud vers la **maquette acoustique Embree** (carte d'absorption `α` et arêtes).
* Plugins de réverbération en ABI C chargés dynamiquement (`plugins/reverb/*.dll`) :
  * **`reverb_steamaudio.dll`** : ray tracing **Intel Embree** + Ambisonics (`Hybrid`, `Parametric`, `Convolution`).
  * **`reverb_fdn_light.dll`** : réverbération Sabine/Eyring + FDN 8 canaux légère sans dépendance externe.
* Coupure sonore automatique lorsque l'auditeur sort du volume de la salle et garde-fou **`DspLoadGuard`** adaptatif au-delà de 75 % de charge DSP.

### Studio 3D interactif
* Interface pilotée par boutons icônes avec infobulles, thème sombre/clair, et barre de télémétrie en pied de fenêtre (**RT60**, **DSP %**, **Réverb %**, **Rayons**).
* Vue **1re personne** par défaut et vue **Orbite** en surplomb 3ᵉ personne centrée sur l'auditeur dans les limites de la salle.
* **Mode plein écran immersif (`F11` / `Échap`)** ne conservant que le viewport 3D bord à bord et l'encart HUD.
* Modèles 3D d'instruments orientés vers le public, étiquettes individuelles par source, avatar binaural et manipulation directe via gizmo `(X, Y, Z)`.

### Concerts, scènes & export
* **Catalogue unifié** regroupant les concerts multipistes **PHENICX** (`Mozart` 10 pistes, `Beethoven` 20, `Mahler` 30, `Bruckner` 39) et les sources anéchoïques individuelles *(fichiers `.wav` non inclus dans Git ; voir [Ressources audio externes](#ressources-audio-externes-hrtf-sadie-ii--enregistrements-anéchoïques) ou le [Guide utilisateur](docs/USER_GUIDE.md#télécharger-et-importer-des-fichiers-anéchoïques-libres))*.
* Déploiement automatique sur la scène détectée, chargement asynchrone (curseur sablier + barre de progression) et mixage temps réel (`▶/⏸`, Muet, Solo, Boucle, Gain dB).
* Sauvegarde/chargement complet de scènes (`.auralscene.json`) et **export WAV binaural *offline*** (48 kHz / 16 bits) sans interrompre l'écoute active.

---

## Démarrage rapide

> **Utilisateurs finaux :** pour installer Auralizer directement sans compiler le code source, téléchargez `Auralizer-win-Setup.exe` (avec mises à jour automatiques **Velopack**) ou la version portable `.zip` depuis les **[GitHub Releases](https://github.com/JustVNRR/auralizer/releases)**.

### Prérequis

* **Windows 10 / 11** (64 bits)
* **Visual Studio 2026** (ou 2022) avec :
  * Développement .NET Desktop (**`.NET 10 SDK`**)
  * Développement Desktop en C++ (**MSVC x64** + SDK Windows 10/11)
* **Git** et **PowerShell**

> Les dépendances natives (**miniaudio 0.11.26** et **Valve Steam Audio 4.8.1**) sont téléchargées automatiquement lors du premier build via `scripts/fetch-native-deps.ps1` dans `native/third_party/`.

### Cloner le dépôt

```powershell
git clone https://github.com/JustVNRR/auralizer.git
cd auralizer
```

### Compiler et lancer les tests

```powershell
# 1. Restauration + build complet (C++20 + .NET 10) dans bin/
msbuild Auralizer.sln /restore /p:Configuration=Release /p:Platform=x64 /m

# 2. Tests natifs C++ (incluant le benchmark 39 sources)
vstest.console.exe bin\x64\native\Release\Auralizer.Native.Tests.dll /Platform:x64

# 3. Tests C# (Domaine, Infrastructure, Scènes, UI Headless, Benchmark 39 sources)
dotnet test --project tests\Auralizer.Tests\Auralizer.Tests.csproj -c Release -p:Platform=x64 --no-build
```

### Ressources audio externes (HRTF SADIE II & enregistrements anéchoïques)

Le profil HRTF par défaut (`hrtfGardnerDiff.sofa`), les 5 salles (`*.glb` visuels et acoustiques) et `materials.glb` sont embarqués dans `assets/` et seedés automatiquement. En revanche, les jeux HRTF complémentaires et les enregistrements **anéchoïques (`.wav`)** ne sont pas versionnés dans le dépôt Git (`data/` est ignoré) :

* **Profils HRTF SADIE II (`KEMAR D1`, `Neumann KU100 D2`)** *(optionnel)* :

```powershell
powershell -ExecutionPolicy Bypass -File scripts\fetch-hrtf-assets.ps1
```

* **Enregistrements anéchoïques libres d'orchestre** *(importables au format `.wav` via l'onglet **Sources**)* :
  * **Aalto University — Anechoic Orchestral Recordings** : <https://research.cs.aalto.fi/acoustics/virtual-acoustics/research/acoustic-measurement-and-analysis/85-anechoic-recordings.html>
  * **PHENICX-Anechoic (Zenodo)** : <https://zenodo.org/records/840025>

### Créer un package ou un installeur Windows (Velopack)

```powershell
# Package autonome dans bin\publish\win-x64\ (ajoutez -IncludeSeededData pour embarquer data/)
powershell -ExecutionPolicy Bypass -File scripts\publish-win-x64.ps1 -CreateZip

# Installeur Windows + auto-update Velopack dans bin\releases\win-x64\
powershell -ExecutionPolicy Bypass -File scripts\pack-velopack-win-x64.ps1
```

> Chaque tag `v*.*.*` poussé sur GitHub déclenche automatiquement le workflow [`.github/workflows/release.yml`](.github/workflows/release.yml) qui publie `Auralizer-win-Setup.exe`, la version portable et les paquets différentiels sur **GitHub Releases**.

---

## Guide utilisateur

Les commandes essentielles du studio sont résumées ci-dessous. Pour la prise en main complète (interface, modes de vue, mixage, réverbération, HRTF et export), consultez le guide dédié :

📘 **[Lire le Guide utilisateur complet (docs/USER_GUIDE.md)](docs/USER_GUIDE.md)**

| Action | Raccourci / Contrôle |
| :--- | :--- |
| Plein écran immersif (vue 3D + HUD) | `F11` (sortie : `Échap` ou `F11`) |
| Ouvrir / Sauvegarder une scène | `Ctrl + O` / `Ctrl + S` |
| Lecture / Pause du concert | `Espace` |
| Point de vue (`1re pers.` ↔ `Orbite`) · Recentrer · Maquette acoustique | `V` · `R` · `M` |
| Déplacement horizontal (`1re pers.` / cible `Orbite`) | `↑`/`↓`/`←`/`→` ou `Z`/`Q`/`S`/`D` (accélérer : `Maj`) |
| Avancer / Reculer (`1re pers.`) · Zoom (`Orbite`) | **Molette souris** |
| Monter / Descendre en altitude | **Clic droit + Molette**, `Maj + ↑`/`↓`, ou `E`/`C` |
| Tourner la tête / Orbiter | **Clic gauche/droit + glisser**, ou `Ctrl + Flèches` |
| Déplacer ou supprimer la source sélectionnée | **Clic gauche + glisser** (gizmo/sol) · `Suppr` |

---

## Architecture et structure du dépôt

```text
auralizer/
├── Auralizer.sln                       # Solution Visual Studio unifiée (.csproj + .vcxproj)
├── assets/
│   ├── auralizer-logo.png              # Logo de l'application
│   ├── hrtf/                           # Manifeste catalogue.json + HRTF par défaut (hrtfGardnerDiff.sofa)
│   └── rooms/                          # 5 salles (acoustiques *.glb + visuelles *_visual.glb) & materials.glb
├── bin/                                # Dossier unique des sorties de build (ignoré par Git)
│   ├── x64/native/<Config>/            # DLLs C++20 (AuralizerEngine.dll, plugins/reverb/*.dll, tests)
│   ├── x64/<Projet>/<config>/          # Binaires .NET 10 (net10.0, UI, Tests)
│   ├── publish/win-x64/                # Package Windows autonome
│   └── releases/win-x64/               # Installeur Velopack, version portable et paquets delta
├── src/
│   ├── Auralizer.Domain/               # Entités, objets-valeurs (RoomStageZone), invariants acoustiques
│   ├── Auralizer.Application/          # Ports, services (RoomStageResolver, DspLoadGuard, OrchestraPresetService)
│   ├── Auralizer.Infrastructure/       # P/Invoke LibraryImport, SQLite/EF Core, SharpGLTF, Seeder, WAV
│   └── Auralizer.UI/                   # Interface Avalonia MVVM + Assets/ + Viewport Silk.NET OpenGL
├── native/
│   ├── reverb_api/                     # Contrat ABI C stable + CMakeLists.txt externe
│   ├── Auralizer.Native.Engine/        # Moteur C++20 lock-free (miniaudio WASAPI + Steam Audio SOFA)
│   ├── Auralizer.Reverb.SteamAudio/    # Plugin réverbération Embree / Ambisonics
│   ├── Auralizer.Reverb.FdnLight/      # Plugin réverbération Sabine/Eyring + FDN 8 canaux
│   └── Auralizer.Native.Tests/         # Tests unitaires et benchmark C++ (CppUnitTest)
├── tests/Auralizer.Tests/              # Tests unitaires, UI headless, scènes, E2E WAV & benchmark
├── docs/
│   ├── docfx.json                      # Configuration DocFX (template modern + référence API)
│   ├── architecture/                   # Architecture hexagonale, pipeline DSP C++20, ABI C, OpenGL/MVVM
│   ├── USER_GUIDE.md                   # Guide utilisateur détaillé
│   └── REVERB_PLUGIN_SDK.md            # SDK pour compiler un plugin de réverbération externe
├── scripts/                            # Scripts PowerShell & Python (deps, HRTF, maquettes, icône, packaging)
├── ROADMAP.md                          # Feuille de route Sprint 0 -> Sprint 7
└── CHANGELOG.md                        # Historique versionné
```

---

## Documentation

* **Portail DocFX (GitHub Pages)** : [https://justvnrr.github.io/auralizer/](https://justvnrr.github.io/auralizer/)
* **Architecture technique** : [docs/architecture/overview.md](docs/architecture/overview.md)
* **Guide utilisateur** : [docs/USER_GUIDE.md](docs/USER_GUIDE.md)
* **SDK Plugin de réverbération externe (ABI C / CUDA / OptiX)** : [docs/REVERB_PLUGIN_SDK.md](docs/REVERB_PLUGIN_SDK.md)
* **Feuille de route** : [ROADMAP.md](ROADMAP.md)
* **Historique des versions** : [CHANGELOG.md](CHANGELOG.md)

Pour générer et prévisualiser le site DocFX en local (après un build Release) :

```powershell
dotnet tool restore
dotnet docfx docs\docfx.json --serve
```
