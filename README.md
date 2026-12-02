# Auralizer

Auralisateur binaural temps réel moderne pour Windows (**C# / .NET 10** + **C++20**), conçu avec une **Architecture Hexagonale** côté applicatif et un graphe DSP **lock-free** côté moteur natif.

---

## Fonctionnalités principales

* **Rendu binaural temps réel pur (WASAPI)** via **miniaudio** et **Valve Steam Audio (`libphonon v4.8.1`)**, avec gestion multi-utilisateurs, profils **HRTF `.sofa`** (import personnalisé et catalogue par défaut dont `hrtfGardnerDiff.sofa` ; profils libres **SADIE II** `KEMAR D1` et `Neumann KU100 D2` téléchargeables via `scripts\fetch-hrtf-assets.ps1`) et test de localisation `G / C / D` ancré sur l'auditeur actif (réverbération isolée pendant le test).
* **Salles acoustiques & visuelles glTF 2.0 (`.glb`)** : import, inspection géométrique et métrique (volume $m^3$, surface $m^2$, catalogue matériaux 10 bandes → 3 bandes), plus les 6 salles seedées (`Amphitheater`, `BeauxArts`, `Elmia`, `Musikverein`, `Pleyel`, `Studio`), avec coupure acoustique automatique (champ direct + réverbération) dès que l'auditeur sort du volume de la salle.
* **Réverbération modulaire par plugins ABI C chargés dynamiquement (`plugins/reverb/*.dll`)** :
  * **`reverb_steamaudio.dll`** : ray tracing **Intel Embree** (CPU multi-thread optimisé pour architectures hybrides Intel Core Ultra / Panther Lake), encodage **Ambisonics** et décodage binaural — modes sélectionnables à chaud **`Hybrid`** (recommandé temps réel), **`Parametric`** et **`Convolution`**.
  * **`reverb_fdn_light.dll`** : réverbération paramétrique Sabine/Eyring + **FDN 8 canaux** sans dépendance externe (fallback CPU léger / comparaison A/B).
* **Studio 3D interactif (Silk.NET OpenGL)** compatible ANGLE / OpenGL Core : démarrage direct en **1re personne** (navigation possible aussi en **Orbite**), sélection directe de la **Salle**, bouton **`Réverb ON/OFF`**, choix du mode, niveau wet et $RT_{60}$ temps réel, modèles 3D de sources, avatar binaural et *ray picking* avec gizmo `(X, Y, Z)`.
* **Mode « Concert » & Presets PHENICX** : lecture synchronisée jusqu'à 64 pistes, curseur *Seek*, contrôles individuels (`▶/⏸`, `Muet`, `Solo`, `Gain dB`), déploiement automatique en arc symphonique des œuvres `Mozart` (10 pistes), `Beethoven` (20), `Mahler` (30) et `Bruckner` (39).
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
├── src/
│   ├── Auralizer.Domain/               # Entités, objets-valeurs, invariants acoustiques
│   ├── Auralizer.Application/          # Ports, services applicatifs, DspLoadGuard, OrchestraPresetService
│   ├── Auralizer.Infrastructure/       # P/Invoke LibraryImport, SQLite/EF Core, SharpGLTF, Seeder, WAV
│   └── Auralizer.UI/                   # Interface Avalonia 12 MVVM + Viewport Silk.NET OpenGL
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
│   └── publish-win-x64.ps1
├── ROADMAP.md                          # Feuille de route Sprint 0 -> Sprint 7
└── CHANGELOG.md                        # Historique versionné des sprints
```

---

## Raccourcis du Viewport 3D

| Action | Raccourci |
| :--- | :--- |
| Avancer / Reculer / Gauche / Droite (1re pers. / cible Orbite) | `↑`/`↓`/`←`/`→` ou `Z`/`Q`/`S`/`D` ou `W`/`A`/`S`/`D` |
| Monter / Descendre en altitude | `Maj + ↑` / `Maj + ↓` (ou `Espace` / `E` et `C`) |
| Tourner la tête à gauche / droite (`1re pers.`) | `Ctrl + ←` / `Ctrl + →` ou **clic gauche/droit** + glisser |
| Lever / Baisser la tête (`1re pers.`) | `Ctrl + ↑` / `Ctrl + ↓` ou **clic gauche/droit** + glisser |
| Accélérer le déplacement latéral / ZQSD ($\times 2{,}5$) | `Shift` (`Maj`) |
| Panoramique cible (mode Orbite) | Maintenir **clic milieu** + déplacer la souris |
| Zoom Orbite / Ajuster hauteur d'oreille (1re personne) | **Molette souris** |
| Sélectionner / déplacer une source au sol ou par axe `(X, Y, Z)` | **Clic gauche** sur la source puis glisser sur le gizmo ou le plan |
| Supprimer la source sélectionnée | `Suppr` (`Delete`) |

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
