# Feuille de route — Auralizer (Windows, Temps Réel, Binaural)

Ce document décrit l'architecture technique retenue et le découpage progressif en **8 sprints** (`Sprint 0` à `Sprint 7`).  
Chaque sprint produit un incrément fonctionnel testable, une mise à jour de [CHANGELOG.md](CHANGELOG.md) et **un commit dédié** sur Git.

---

## 1. Constats issus de l'analyse du legacy et de la machine cible

* **Assets legacy directement exploitables (`auralisateur-legacy/`, exclu du Git via `.gitignore`)** :
  * **HRTF** : déjà au format standard moderne **SOFA** ([hrtfGardnerDiff.sofa](auralisateur-legacy/assets/hrtf/hrtfGardnerDiff.sofa)).
  * **Salles (6)** : déjà exportées depuis Blender en **glTF 2.0 (`.glb`)** (`Amphitheater`, `BeauxArts`, `Elmia`, `Musikverein`, `Pleyel`, `Studio`) avec géométrie 3D + `extras` JSON référençant le catalogue [materials.glb](auralisateur-legacy/assets/soundstage/materials.glb) (69 matériaux acoustiques avec absorption et diffusion sur 10 bandes de fréquences).
  * **Sources anéchoïques** : `PHENICX-Anechoic_1.zip` (4 œuvres symphoniques multi-pistes synchronisées : Mozart 10 pistes, Beethoven 20 pistes, Mahler 30 pistes, Bruckner 39 pistes — 99 pistes au total) + WAV individuels (`violin.wav`, `violoncelle.wav`, `Voice.wav`, `FrenchVoiceDroits.wav`, etc.).
* **Matériel & Outillage cible vérifiés** :
  * Windows x64, processeur **Intel Core Ultra X7 358H (Panther Lake)** sans GPU NVIDIA CUDA.
  * **.NET 10 SDK** (`10.0.402`), **Visual Studio 2026 Community** (MSVC `14.51`, CMake, CTest), **Git**, **Python**.

---

## 2. Stack technique et architecture retenue

> **Principe directeur** : simple, modulaire, sans réinventer la roue. Architecture hexagonale stricte côté applicatif C#, et pipeline *data-oriented / lock-free* côté DSP C++20.

| Couche | Technologie choisie | Justification |
| :--- | :--- | :--- |
| **UI & MVVM** | **C# / .NET 10** + **Avalonia UI** + `CommunityToolkit.Mvvm` | Interface desktop Windows moderne, MVVM propre, testable en mode *headless*, pérenne. |
| **Cœur Métier & Persistance** | **Architecture Hexagonale** + **SQLite / EF Core** + **SharpGLTF** | Séparation stricte Domaine / Application / Infrastructure ; lecture native des `.glb` et de leurs `extras` acoustiques. |
| **Viewport 3D temps réel** | **Silk.NET (OpenGL 4.x)** dans Avalonia (`OpenGlControlBase`) | Rendu des salles `.glb` et des modèles 3D de sources (type Blender `.glb`), déplacement fluide de l'auditeur (`WASD` + souris), *ray picking* des sources. |
| **Audio I/O** | **C++20** + **miniaudio** (backend **WASAPI**) | Zéro boilerplate COM, très faible latence sous Windows, thread audio temps réel isolé. |
| **Spatialisation & Acoustique** | **Valve Steam Audio (`libphonon`, Apache 2.0)** + **Intel Embree** | SDK éprouvé : lecture native `.sofa`, **binaural direct**, **Ambisonics**, **ray tracing CPU SIMD Embree** (très performant sur Panther Lake), **Hybrid Reverb** (early reflections + late reverb), **Convolution** et **Parametric**. |
| **Plugins Réverbération** | **ABI C stable** (`auralizer_reverb_plugin.h`) chargée dynamiquement (`DLL`) | Permet de changer d'algorithme ou de mode matériel (`CPU léger`, `Steam Audio Embree`, futur `CUDA/OptiX`) **sans recompiler** l'application. |
| **Qualité, Tests & CI** | **xUnit**, **CppUnitTest (`vstest.console.exe`)**, **GitHub Actions**, **CodeQL** | Analyse statique sécurité/qualité C# + C++, compilation MSBuild et tests automatiques à chaque push/PR. |

### Architecture de haut niveau

```text
┌──────────────────────────────────────────────────────────────────────┐
│  Avalonia UI (C# .NET 10, MVVM) + Viewport 3D Silk.NET (OpenGL)      │
└───────────────────────────────┬──────────────────────────────────────┘
                                │ Ports d'Application (Hexagonal)
┌───────────────────────────────▼──────────────────────────────────────┐
│  Auralizer.Domain & Auralizer.Application                            │
│  - Entités : UserProfile (SOFA), Room (GLB+Acoustique),              │
│              AudioSource (WAV+GLB), AcousticScene                    │
│  - Adapters : SQLite/EF Core, SharpGLTF, Seeder PHENICX/Legacy       │
└───────────────────────────────┬──────────────────────────────────────┘
                                │ P/Invoke ([LibraryImport], ABI C)
┌───────────────────────────────▼──────────────────────────────────────┐
│  AuralizerEngine.dll (C++20, Lock-Free Audio Graph)                  │
│  - Horloge maître "Concert" (sample-accurate jusqu'à 40+ pistes)     │
│  - miniaudio (WASAPI) + Direct Binaural HRTF (Steam Audio SOFA)      │
│  - ReverbPluginLoader ──► plugins/reverb/*.dll (ABI C stable)        │
│      ├── reverb_steamaudio.dll (Embree RT / Hybrid / Parametric)     │
│      ├── reverb_fdn_light.dll  (Fallback CPU léger Sabine/FDN)       │
│      └── [Extensible] reverb_cuda_optix.dll (chargée si GPU présent) │
└──────────────────────────────────────────────────────────────────────┘
```

---

## 3. Planification détaillée par Sprint (1 sprint = 1 commit)

### Sprint 0 — Socle du projet, Git, CI/CodeQL & Solution Visual Studio unifiée
**Objectif** : Mettre en place une solution Visual Studio unifiée (`.csproj` + `.vcxproj`), reproductible et sécurisée avant d'écrire la logique métier.
* Initialiser le dépôt Git (`git init`), configurer `.gitignore` (exclure `auralisateur-legacy/`, builds `bin/`/`obj/`/`artifacts/`, bases SQLite locales, gros caches extraits).
* Ajouter `.editorconfig`, `.clang-format`, `Directory.Build.props` et `Directory.Packages.props`.
* Créer la solution Visual Studio unifiée **`Auralizer.sln`** (`Debug|x64` et `Release|x64`) :
  * Projets C# (.NET 10) : `Auralizer.Domain`, `Auralizer.Application`, `Auralizer.Infrastructure`, `Auralizer.UI` (Avalonia), `Auralizer.Tests` (xUnit).
  * Projets C++20 (`.vcxproj`) : `Auralizer.Native.Engine` (`AuralizerEngine.dll`), `Auralizer.Reverb.FdnLight` (`reverb_fdn_light.dll`), `Auralizer.Native.Tests` (`CppUnitTest`).
  * SDK plugins CMake léger (`native/reverb_api/CMakeLists.txt` + `reverb_plugin_api.h`) pour permettre la compilation de plugins externes sous Visual Studio ou CMake.
* Configurer les workflows **GitHub Actions** (`.github/workflows/ci.yml` et `codeql.yml`) :
  * Build complet `msbuild Auralizer.sln` + tests natifs `vstest.console.exe` + tests C# `dotnet test` sur `windows-latest`.
  * Analyse **CodeQL** pour les langages `csharp` et `cpp`.
* **Critères d'acceptation & Tests** : `msbuild Auralizer.sln`, `vstest.console.exe` et `dotnet test` passent à vert ; configuration CMake du SDK plugin et workflows CI/CodeQL valides.
* **Commit** : `chore: initialize Visual Studio solution, native ABI, tests, and CI/CodeQL`

---

### Sprint 1 — Cœur Métier (Architecture Hexagonale), Import GLB/SOFA & Seeding
**Objectif** : Modéliser tout le domaine métier et être capable de lire, valider, persister et seeder les salles, HRTF et sources anéchoïques.
* **Domaine (`Auralizer.Domain`)** :
  * Entités et objets-valeurs : `UserProfile` (nom, chemin `.sofa`, égalisation optionnelle), `AcousticMaterial` (absorption 10 bandes → projection 3 bandes Steam Audio, diffusion), `Room` (métadonnées, référence `.glb` visuel + maillage acoustique), `AudioSource` (WAV anéchoïque mono/stéréo normalisé, modèle 3D `.glb`, œuvre/groupe d'appartenance), `AcousticScene` (salle active, auditeur `Transform3D`, instances de sources).
* **Infrastructure (`Auralizer.Infrastructure`)** :
  * Persistance **SQLite + EF Core** (migrations propres, dépôts implémentant les ports du domaine).
  * Lecteur **SharpGLTF** pour parser `materials.glb` et les `rooms/*.glb` (extraction des maillages, normales, UVs et `extras` JSON `surface_id`, `material_id`).
  * Validateur **SOFA** (vérification format HDF5/NetCDF + dimensions HRTF avant enregistrement utilisateur).
  * **Seeder idempotent au premier lancement** :
    * Utilisateurs par défaut avec `hrtfGardnerDiff.sofa` ainsi que des HRTF libres modernes (Neumann KU100 / KEMAR issues de SADIE II en `.sofa`).
    * Les 6 salles legacy + catalogue de matériaux.
    * Extraction et indexation de `PHENICX-Anechoic_1.zip` (groupes Mozart, Beethoven, Mahler, Bruckner) + sources solo.
* **Tests (xUnit)** :
  * Tests unitaires du domaine (conversion 10 bandes → 3 bandes, invariants géométriques, validation).
  * Tests d'intégration du lecteur `.glb` sur les vraies salles et du Seeder sur base SQLite en mémoire/temporaire.
* **Commit** : `feat(domain): implement hexagonal core, SQLite persistence, GLB/SOFA readers, and legacy seeder`

---

### Sprint 2 — Moteur Audio C++20 Temps Réel, Binaural SOFA & Horloge Concert
**Objectif** : Faire chanter le moteur C++20 en binaural pur avec changement de HRTF et lecture synchronisée multi-sources.
* **Moteur natif (`auralizer_engine`)** :
  * Intégration de **miniaudio** (WASAPI Windows, énumération des périphériques de sortie, choix buffer/sample rate).
  * Intégration de **Valve Steam Audio (`libphonon`)** : contexte, création `IPLHRTF` depuis `.sofa` (avec rechargement à chaud si l'utilisateur change de profil HRTF), effet binaural direct (`IPLBinauralEffect`) + atténuation par distance.
  * Lecteur WAV anéchoïque (streaming ou préchargement RAM sécurisé avec rééchantillonnage automatique vers la fréquence du périphérique, ex. 48 kHz).
  * **Architecture *Lock-Free*** : file SPSC pour commandes UI → Audio (`AddSource`, `RemoveSource`, `UpdateTransform`, `Play`, `Stop`), zéro allocation et zéro mutex dans le callback WASAPI.
  * **Horloge maître « Concert »** : contrôle individuel par source (`Play`/`Pause`/`Stop`/`Gain`/`Mute`) ET transport global synchronisé à l'échantillon près (`ConcertPlay`/`ConcertPause`/`ConcertStop`/`Seek`).
* **Pont Interop C# (`Auralizer.Infrastructure.Audio`)** :
  * Bindings P/Invoke modernes (`[LibraryImport]`) encapsulés derrière un port `IAudioEnginePort`.
* **Tests (GoogleTest + xUnit)** :
  * Mode de rendu *offline* déterministe dans `auralizer_engine` pour tester sans carte son en CI :
    * Test de spatialisation gauche/droite (ITD/ILD conformes).
    * Test de synchronisation *sample-accurate* sur plusieurs pistes en mode Concert.
    * Test de changement de fichier `.sofa` sans fuite ni crash.
  * Test d'interop C# ↔ C++ (`LibraryImport`).
* **Commit** : `feat(audio): add C++20 lock-free audio engine, WASAPI output, SOFA binaural rendering, and concert sync`

---

### Sprint 3 — Plugins de Réverbération Dynamiques (ABI C) & Simulation Embree
**Objectif** : Implémenter une réverbération temps réel fluide sur CPU (Panther Lake), modulaire sans recompilation et capable de s'adapter à la charge.
* **Contrat ABI C (`include/auralizer/reverb_plugin.h`)** :
  * Interface stable versionnée (`AURALIZER_REVERB_API_VERSION`) : capacités (`supports_gpu`, `supports_raytracing`, `supported_modes`), cycle de vie (`create`, `destroy`, `set_geometry`, `update_listener`, `update_source`, `process_block`, `get_stats`), et métriques de charge (`cpu_usage_percent`, `active_rays`, `degraded_mode`).
  * **Chargeur dynamique (`ReverbPluginManager`)** : scanne `plugins/reverb/*.dll`, interroge les prérequis matériels, permet de basculer de plugin/mode à chaud sans recompiler, et bascule automatiquement sur un fallback en cas d'erreur de chargement.
* **Plugin 1 : `reverb_steamaudio.dll`** :
  * Charge le maillage acoustique de la salle et ses matériaux (absorption 3 bandes + diffusion) dans `IPLScene` avec accélération **Intel Embree**.
  * Encode les réflexions en **Ambisonics** puis décode en binaural avec la HRTF active (mutualisation du coût pour 40 sources).
  * Expose plusieurs profils sélectionnables à chaud :
    * `Parametric` (très léger),
    * `Hybrid` (réflexions précoces par ray tracing Embree + queue paramétrique — mode recommandé temps réel),
    * `Convolution` (haute fidélité, pour scènes moins chargées).
  * Simulation asynchrone sur thread dédié (jamais dans le thread audio) avec *crossfade* doux lors des déplacements de l'auditeur ou des sources.
* **Plugin 2 : `reverb_fdn_light.dll`** :
  * Réverbération paramétrique pure (estimation Sabine/Eyring des $RT_{60}$ à partir du volume/surfaces + **FDN** multi-bandes), zéro dépendance externe, idéale en mode dégradé ou pour comparaison A/B.
* **Tests (GoogleTest)** :
  * Chargement dynamique et commutation à chaud entre `reverb_fdn_light.dll` et `reverb_steamaudio.dll`.
  * Vérification non-NaN, énergie de queue cohérente ($RT_{60}$ salle réverbérante > salle mate) et stabilité lors de déplacements rapides.
* **Commit** : `feat(reverb): implement C-ABI dynamic reverb plugin architecture with Steam Audio Embree and FDN fallback`

---

### Sprint 4 — Interface Avalonia MVVM & Écrans CRUD
**Objectif** : Fournir une application desktop Windows propre et complète pour gérer utilisateurs, salles, sources et paramètres audio.
* **Shell applicatif Avalonia** (thème sombre/clair moderne, navigation par onglets/vues latérales).
* **CRUD Utilisateurs & HRTF** : créer/modifier/supprimer un profil utilisateur, sélectionner une HRTF par défaut ou importer un `.sofa` personnalisé, écouter un son test de localisation.
* **CRUD Salles** : lister les salles seedées, consulter leurs caractéristiques acoustiques (volume, surface, matériaux, aperçu), importer de nouvelles salles `.glb` (modèle visuel + métadonnées acoustiques), éditer/supprimer.
* **CRUD Sources anéchoïques** : catalogue filtrable (œuvres PHENICX, instruments, voix), import de `.wav` + modèle 3D `.glb` associé, pré-écoute anéchoïque.
* **Panneau Audio & Réverbération** : choix du périphérique WASAPI, sélection du plugin de réverbération (`.dll` détectés dynamiquement) et du mode (`Hybrid`, `Parametric`, `Convolution`, `FDN Light`), indicateur temps réel de charge DSP / latence.
* **Tests (xUnit + Avalonia Headless)** :
  * Tests unitaires de tous les ViewModels (validation formulaires, commandes CRUD, états).
  * Tests d'intégration UI *headless* (navigation, liaison de données).
* **Commit** : `feat(ui): build Avalonia MVVM shell, user/room/source CRUD views, and audio/reverb settings`

---

### Sprint 5 — Viewport 3D Interactif (Silk.NET OpenGL) & Navigation Temps Réel
**Objectif** : Permettre à l'utilisateur de voir la salle, d'y placer des sources avec des modèles 3D, et de se déplacer librement pendant l'écoute.
* **Renderer 3D Silk.NET OpenGL (`OpenGlControlBase`)** :
  * Chargement et rendu des salles `.glb` (couleurs, textures procédurales/normales, éclairage directionnel + ambiant propre, grille métrique optionnelle).
  * Rendu des modèles 3D de sources (modèles `.glb` type Blender : kit de base d'instruments + icône générique + modèles importés par l'utilisateur) et de l'avatar/tête de l'auditeur.
* **Navigation temps réel de l'auditeur** :
  * Mode **Libre / 1re personne** (`Z/Q/S/D` ou `W/A/S/D` + rotation souris pour regarder autour de soi, `Espace/Ctrl` ou molette pour hauteur d'oreille) et mode **Orbite**.
  * Synchronisation continue de la position et de l'orientation (vecteurs *forward/up*) vers le moteur C++20 pour une mise à jour binaurale et acoustique fluide.
* **Manipulation des sources dans la scène** :
  * Ajout d'une source depuis le catalogue directement dans la salle.
  * *Ray picking* à la souris pour sélectionner une source, affichage d'un gizmo de déplacement `(X, Y, Z)` ou glisser sur le plan du sol, indicateurs visuels d'état (lecture active, muet).
* **Tests (xUnit)** :
  * Tests mathématiques (matrices caméra, conversion repère Y-up glTF ↔ repère Steam Audio, *ray-AABB/sphere intersection* pour le picking).
* **Commit** : `feat(3d): integrate Silk.NET OpenGL viewport, GLB room/instrument rendering, real-time navigation, and picking`

---

### Sprint 6 — Mode « Concert », Presets d'Orchestre & Sauvegarde de Scènes
**Objectif** : Offrir l'expérience complète de salle de concert virtuelle et la persistance des scènes utilisateur.
* **Panneau de contrôle des sources & Mode Concert** :
  * Liste des sources présentes dans la scène avec contrôles individuels (`Play`, `Pause`, `Stop`, `Mute`, `Solo`, `Volume/Gain`, couleur/position).
  * Barre de transport **« Concert »** : `Play All`, `Pause All`, `Stop All`, barre de progression (*Seek*) synchronisant parfaitement toutes les pistes d'une œuvre.
* **Presets d'orchestre PHENICX** :
  * Bouton « Charger un concert » (Mozart, Beethoven, Mahler, Bruckner) qui déploie automatiquement les pistes dans la salle choisie selon un plan de scène orchestral réaliste (cordes devant, bois au centre, cuivres au fond), tout en laissant l'utilisateur libre de déplacer les pupitres ensuite.
* **Persistance & Export** :
  * Sauvegarde et rechargement de scènes complètes (`.auralscene.json` : salle, utilisateur/HRTF, sources, positions, réglages réverb).
  * Enregistrement / export **binaural `.wav`** en temps réel ou *offline* de l'écoute (utile pour démonstration et tests comparatifs).
* **Tests (xUnit + GoogleTest)** :
  * Tests de sérialisation/désérialisation de scènes, tests de presets d'orchestre, tests E2E d'export binaural WAV.
* **Commit** : `feat(concert): add synchronized concert mode, PHENICX orchestra presets, scene save/load, and WAV export`

---

### Sprint 7 — Performance (Panther Lake / 39 sources), Dégradation Gracieuse & Packaging Windows
**Objectif** : Valider la tenue en charge réelle (scène Bruckner 39 pistes), finaliser la sécurité CodeQL et livrer un package Windows prêt à l'emploi.
* **Benchmark & Optimisation temps réel** :
  * Profilage sur la scène la plus lourde (**Bruckner — 39 sources simultanées** en `Musikverein.glb`).
  * Réglages adaptés aux cœurs P/E du **Panther Lake X7 358H** (budget rayons Embree, mise à jour échelonnée des réflexions, pooling mémoire).
  * **Dégradation gracieuse automatique** : si la charge du callback DSP dépasse un seuil critique (ex. > 75 % du budget buffer), réduction automatique du nombre de rayons ou bascule optionnelle `Convolution` → `Hybrid` → `Parametric` / `FDN Light` avec alerte non bloquante dans l'UI.
* **Durcissement Qualité & Sécurité** :
  * Zéro alerte **CodeQL** bloquante (C# et C++), zéro warning critique de compilation, revue de couverture des tests.
* **Packaging & Documentation** :
  * Script PowerShell de publication autonome Windows (`publish-win-x64.ps1`) regroupant l'exécutable `.NET`, `auralizer_engine.dll`, `phonon.dll`, `embree4.dll`, `plugins/reverb/*.dll` et les assets seedés.
  * `README.md` complet (installation, architecture, raccourcis 3D) + guide `docs/REVERB_PLUGIN_SDK.md` expliquant comment compiler un plugin de réverbération externe (ex. CUDA/OptiX) sans recompiler l'application.
* **Commit** : `chore(release): optimize 39-source concert performance, pass CodeQL checks, add Windows packaging and docs`

---

## 4. Conventions Git & Qualité appliquées tout au long du projet

* **Commits** : Conventional Commits (`chore:`, `feat:`, `fix:`, `perf:`, `docs:`, `test:`), exactement 1 commit propre par sprint validé.
* **Changelog** : `CHANGELOG.md` mis à jour dans le commit de chaque sprint.
* **Tests** : aucun sprint n'est clôturé sans que les suites `dotnet test` et `vstest.console.exe` passent intégralement.
* **Sécurité & Analyse** : GitHub Actions + **CodeQL** actifs dès le Sprint 0.
