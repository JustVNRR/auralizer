# Auralizer

Auralisateur binaural temps réel moderne pour Windows (**C# / .NET 10** + **C++20**), conçu avec une **Architecture Hexagonale** côté applicatif et un graphe DSP **lock-free** côté moteur natif.

---

## Fonctionnalités principales

* **Rendu binaural temps réel pur (WASAPI)** via **miniaudio** et **Valve Steam Audio (`libphonon v4.8.1`)**, avec gestion multi-utilisateurs, profils **HRTF `.sofa`** (import personnalisé et catalogue par défaut dont `hrtfGardnerDiff.sofa` ; profils libres **SADIE II** `KEMAR D1` et `Neumann KU100 D2` téléchargeables via `scripts\fetch-hrtf-assets.ps1`) et test de localisation `G / C / D` ancré sur l'auditeur actif (réverbération isolée pendant le test).
* **Salles acoustiques & maquettes visuelles glTF 2.0 (`.glb`)** : import, inspection géométrique et métrique (volume $m^3$, surface $m^2$, catalogue matériaux 10 bandes → 3 bandes), 6 salles seedées (`Amphitheater`, `BeauxArts`, `Elmia`, `Musikverein`, `Pleyel`, `Studio`) dotées de maquettes architecturales dédiées (`assets/rooms/*_visual.glb`) et d'une bascule à chaud vers la **maquette acoustique Embree** (carte d'absorption $\alpha$ + arêtes de surface), avec coupure acoustique automatique dès que l'auditeur sort du volume de la salle.
* **Réverbération modulaire par plugins ABI C chargés dynamiquement (`plugins/reverb/*.dll`)** :
  * **`reverb_steamaudio.dll`** : ray tracing **Intel Embree** (CPU multi-thread optimisé pour architectures hybrides Intel Core Ultra / Panther Lake), encodage **Ambisonics** et décodage binaural — modes sélectionnables à chaud **`Hybrid`** (recommandé temps réel), **`Parametric`** et **`Convolution`**.
  * **`reverb_fdn_light.dll`** : réverbération paramétrique Sabine/Eyring + **FDN 8 canaux** sans dépendance externe (fallback CPU léger / comparaison A/B).
* **Studio 3D interactif (Silk.NET OpenGL)** compatible ANGLE / OpenGL Core :
  * Interface épurée pilotée par boutons icônes avec infobulles (rail latéral thème sombre/clair, plein écran immersif et navigation), barre de télémétrie CPU / DSP / $RT_{60}$ temps réel en pied de fenêtre, sélection directe de salle, périphérique WASAPI, réverbération et niveau wet.
  * Démarrage en **1re personne** et vue **Orbite** en surplomb 3ᵉ personne centrée sur l'auditeur dans les limites de la salle (à 80 % du recul maximal), plus un **mode plein écran immersif (`F11` / `Échap`)** ne conservant que le viewport 3D bord à bord et le HUD translucide.
  * Modèles d'instruments procéduraux orientés vers le public, étiquettes 3D activables individuellement par source, avatar binaural et *ray picking* avec gizmo `(X, Y, Z)`.
* **Catalogue unifié & Mode « Concert » asynchrone** : sélecteur unique regroupant les concerts multipistes **PHENICX** (`Mozart` 10 pistes, `Beethoven` 20, `Mahler` 30, `Bruckner` 39) et les sources anéchoïques individuelles ; placement automatique sur la scène détectée (`RoomStageResolver`), chargement asynchrone avec barre de progression et curseur sablier, curseur *Seek* et contrôles par pupitre (`▶/⏸`, `Muet`, `Solo`, `Boucle`, `Étiquette`, `Gain dB`, position `(X, Y, Z)`).
* **Sauvegarde `.auralscene.json` & Export Binaural WAV** : persistance complète de scène et export stéréo RIFF/WAVE *offline* déterministe sans couper l'écoute WASAPI active.
* **Dégradation gracieuse DSP** : surveillance temps réel (`DspLoadGuard`) avec hystérésis et bascule automatique par paliers (`Convolution` → `Hybrid` → `Parametric` → `fdn_light`) au-delà de 75 % de charge DSP, accompagnée d'un budget de rayons Embree adaptatif.

---

## Prérequis

* Windows 10 / 11 (64 bits)
* **Visual Studio 2026** (ou 2022) avec les charges de travail :
  * Développement .NET Desktop (**`.NET 10 SDK`**)
  * Développement Desktop en C++ (**MSVC x64** + Windows 10/11 SDK)
* Git et PowerShell

Les dépendances natives (`miniaudio 0.11.26` et `Valve Steam Audio 4.8.1`) sont téléchargées automatiquement au premier build via [scripts/fetch-native-deps.ps1](scripts/fetch-native-deps.ps1) dans `native/third_party/` (exclu du dépôt Git).

---

## Structure du dépôt et des sorties (`bin/`)

```text
auralizer/
├── Auralizer.sln                       # Solution Visual Studio unifiée (.csproj + .vcxproj)
├── bin/                                # Dossier UNIQUE des builds (ignoré par Git)
│   ├── x64/native/<Config>/            # DLLs C++20 (AuralizerEngine.dll, plugins/reverb/*.dll, tests)
│   ├── x64/<Projet>/<config>/          # Binaires .NET 10 (net10.0, UI, Tests)
│   ├── obj/                            # Tous les intermédiaires .NET & C++ (zéro obj/ dans src/)
│   └── publish/win-x64/                # Package Windows autonome généré par publish-win-x64.ps1
├── assets/
│   ├── auralizer-logo.png              # Logo vectoriel de l'application
│   ├── hrtf/                           # Manifeste catalogue HRTF (.sofa)
│   └── rooms/                          # Maquettes architecturales visuelles (*_visual.glb)
├── src/
│   ├── Auralizer.Domain/               # Entités, objets-valeurs (RoomStageZone), invariants acoustiques
│   ├── Auralizer.Application/          # Ports, services (RoomStageResolver, DspLoadGuard, OrchestraPresetService)
│   ├── Auralizer.Infrastructure/       # P/Invoke LibraryImport, SQLite/EF Core, SharpGLTF, Seeder, WAV
│   └── Auralizer.UI/                   # Interface Avalonia MVVM + Assets/auralizer.ico + Viewport Silk.NET OpenGL
├── native/
│   ├── reverb_api/                     # Contrat ABI C stable + CMakeLists.txt externe
│   ├── Auralizer.Native.Engine/        # Moteur C++20 lock-free (miniaudio WASAPI + Steam Audio SOFA)
│   ├── Auralizer.Reverb.SteamAudio/    # Plugin réverbération Embree / Ambisonics
│   ├── Auralizer.Reverb.FdnLight/      # Plugin réverbération Sabine/Eyring + FDN 8 canaux
│   └── Auralizer.Native.Tests/         # Tests unitaires et benchmark C++ (CppUnitTest)
├── tests/Auralizer.Tests/              # Tests unitaires, UI headless, scènes, E2E WAV & benchmark 39 pistes
├── docs/REVERB_PLUGIN_SDK.md           # Documentation pour compiler un plugin externe sans recompiler l'app
├── scripts/
│   ├── fetch-native-deps.ps1
│   ├── fetch-hrtf-assets.ps1
│   ├── generate-all-room-visuals.py
│   ├── generate-musikverein-visual.py
│   ├── generate-app-icon.py
│   └── publish-win-x64.ps1
├── ROADMAP.md                          # Feuille de route Sprint 0 -> Sprint 7
└── CHANGELOG.md                        # Historique versionné des sprints
```

---

## Raccourcis clavier et Viewport 3D

### Raccourcis globaux et studio

| Action | Raccourci |
| :--- | :--- |
| Activer / Quitter le mode plein écran immersif (vue 3D + HUD) | `F11` |
| Quitter le mode plein écran immersif | `Échap` (`Escape`) |
| Ouvrir une scène (`.auralscene.json`) | `Ctrl + O` |
| Sauvegarder la scène (`.auralscene.json`) | `Ctrl + S` |
| Lecture / Pause du concert | `Espace` (`Space`) |
| Basculer le point de vue (`1re personne` ↔ `Orbite`) | `V` |
| Recentrer la caméra sur la salle | `R` |
| Basculer Maquette visuelle ↔ Maquette acoustique (Embree) | `M` |

### Navigation et manipulation 3D

| Action | Raccourci |
| :--- | :--- |
| Avancer / Reculer / Gauche / Droite (`1re pers.` / cible `Orbite`) | `↑`/`↓`/`←`/`→` ou `Z`/`Q`/`S`/`D` ou `W`/`A`/`S`/`D` |
| Monter / Descendre en altitude | `Maj + ↑` / `Maj + ↓` (ou `E` et `C`) |
| Tourner la tête (`1re pers.`) / Orbiter autour de l'auditeur (`Orbite`) | `Ctrl + ←`/`→`/`↑`/`↓` ou **clic gauche/droit** + glisser |
| Accélérer le déplacement ($\times 2{,}5$) | `Maj` (`Shift`) |
| Panoramique de la cible (mode `Orbite`) | Maintenir **clic milieu** + déplacer la souris |
| Avancer / Reculer (`1re pers.`) · Zoom (`Orbite`) | **Molette souris** |
| Monter / Descendre en altitude | Maintenir **clic droit** + **Molette souris** |
| Sélectionner / déplacer une source au sol ou par axe `(X, Y, Z)` | **Clic gauche** sur la source puis glisser sur le gizmo ou le plan |
| Retirer la source sélectionnée | `Suppr` (`Delete`) |

---

## Compilation, tests et packaging Windows

### Build et tests complets

```powershell
# 1. Restauration + build complet (C++20 + .NET 10) dans bin/
msbuild Auralizer.sln /restore /p:Configuration=Release /p:Platform=x64 /m

# 2. Tests natifs C++ (dont benchmark soutenu 39 sources)
vstest.console.exe bin\x64\native\Release\Auralizer.Native.Tests.dll /Platform:x64

# 3. Tests C# (Domaine, Infrastructure, Scènes, UI Headless, Benchmark 39 sources)
dotnet test tests\Auralizer.Tests\Auralizer.Tests.csproj -c Release -p:Platform=x64 --no-build
```

### Créer un package Windows autonome distribuable

```powershell
# Produit bin\publish\win-x64\ (et optionnellement une archive ZIP)
powershell -ExecutionPolicy Bypass -File scripts\publish-win-x64.ps1 -CreateZip
```

Ajoutez `-IncludeSeededData` pour embarquer également le dossier `data/` (base SQLite, HRTF, salles `.glb` et pistes anéchoïques extraites).

---

## Documentation et exten­sibilité

* Feuille de route : [ROADMAP.md](ROADMAP.md)
* Journal des versions : [CHANGELOG.md](CHANGELOG.md)
* Développer un plugin de réverbération externe (ex. CUDA/OptiX) : [docs/REVERB_PLUGIN_SDK.md](docs/REVERB_PLUGIN_SDK.md)
