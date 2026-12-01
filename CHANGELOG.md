# Changelog

Toutes les modifications notables apportées à ce projet seront documentées dans ce fichier.

Le format repose sur [Keep a Changelog](https://keepachangelog.com/fr/1.1.0/), et ce projet adhère au [Semantic Versioning](https://semver.org/lang/fr/).

## [Unreleased]

## [0.3.0] - 2026-12-01 — Sprint 2 : Moteur audio C++20, binaural SOFA, WASAPI et horloge Concert

### Ajouté
- **Moteur audio natif C++20 (`AuralizerEngine.dll`)** :
  - Intégration de **miniaudio (`0.11.26`)** pour l'énumération des périphériques et la sortie temps réel **WASAPI** faible latence ainsi que le décodage/rééchantillonnage WAV.
  - Intégration de **Valve Steam Audio (`libphonon v4.8.1`)** : spatialisation binaurale directe avec interpolation bilinéaire, atténuation par distance, chargement à chaud des profils `.sofa` (ou HRTF par défaut), et mise à jour de la transformation auditeur.
  - Architecture temps réel **lock-free** (files circulaires SPSC `spsc_queue.h`, zéro allocation et zéro mutex dans le thread audio, libération différée sur le thread de contrôle).
  - **Horloge maître « Concert »** : lecture synchronisée à l'échantillon près jusqu'à 64 voix (`ConcertPlay`, `ConcertPause`, `ConcertStop`, `ConcertSeek`) et contrôles individuels (`Play`, `Mute`, `Solo`, `Loop`, `GainDb`, `Position`).
  - Mode de rendu **offline** déterministe (`auralizer_engine_render_offline`) et métriques temps réel (`AuralizerEngineStats`).
- **Pont C# (`IAudioEnginePort` / `NativeEngineBridge`)** :
  - Extension complète des bindings `[LibraryImport]` et copie automatique fiable des binaires natifs (`AuralizerEngine.dll`, `phonon.dll`, plugins réverb) vers les sorties C#.
- **Outillage & CI** :
  - Script [scripts/fetch-native-deps.ps1](scripts/fetch-native-deps.ps1) (automatique au build MSBuild et mis en cache dans les workflows GitHub Actions `ci.yml` et `codeql.yml`).

### Tests
- `Auralizer.Native.Tests` (6/6) : tests binaural gauche/droite (ILD), synchronisation multi-pistes Concert, rechargement HRTF `.sofa` à chaud, décodage/rééchantillonnage WAV 44.1 → 48 kHz.
- `Auralizer.Tests` (25/25) : tests d'interop C# ↔ C++ (ILD binaural, transport Concert, stats, chargement réel de `hrtfGardnerDiff.sofa`).

## [0.2.0] - 2026-12-01 — Sprint 1 : Cœur métier hexagonal, SQLite, lecteurs GLB/SOFA/WAV et Seeder

### Ajouté
- **Couche Domaine (`Auralizer.Domain`)** :
  - Objets-valeurs : `Vector3D` (opérations vectorielles complètes), `Transform3D`, `AcousticSpectrum` (10 bandes d'octaves avec projection 3 bandes Low/Mid/High), `BoundingBox3D`, `AudioFormatInfo`.
  - Entités et modèles acoustiques : `UserProfile`, `AcousticMaterial`, `Room`, `AudioSource`, `SceneSourcePlacement`, `AcousticScene`, `AcousticRoomGeometry` / `AcousticSurfaceData`.
- **Couche Application (`Auralizer.Application`)** :
  - Ports hexagonaux (`IUserProfileRepository`, `IAcousticMaterialRepository`, `IRoomRepository`, `IAudioSourceRepository`, `IRoomGeometryLoader`, `ISofaValidator`, `IWavMetadataReader`, `IDataSeeder`).
  - Services applicatifs CRUD et validation : `UserProfileService`, `RoomService`, `AudioSourceService`.
- **Couche Infrastructure (`Auralizer.Infrastructure`)** :
  - Persistance **SQLite / EF Core 10** (`AuralizerDbContext` et 4 dépôts SQLite).
  - Lecteur **SharpGLTF** (`SharpGltfRoomGeometryLoader`) extrayant les matériaux (`materials.glb`), les surfaces, les géométries 3D et les métriques (aires, volume, boîte englobante) des salles `.glb`.
  - Validateur **SOFA** (`SofaFileValidator`, HDF5/NetCDF + conventions SOFA) et parseur binaire RIFF/WAVE (`WavMetadataReader`).
  - **Seeder idempotent** (`LegacyAndPhenicxSeeder`) prenant en charge les assets legacy (`hrtfGardnerDiff.sofa`, 6 salles `.glb`, 69 matériaux), l'extraction/indexation des 99 pistes de `PHENICX-Anechoic_1.zip` (Mozart, Beethoven, Mahler, Bruckner) et les sources solo.
- **Catalogue HRTF modernes** : manifeste [assets/hrtf/catalog.json](assets/hrtf/catalog.json) et script [scripts/fetch-hrtf-assets.ps1](scripts/fetch-hrtf-assets.ps1) pour télécharger les jeux **SADIE II** (`KEMAR D1` et `Neumann KU100 D2`).

### Tests
- Extension de `Auralizer.Tests` à 22 tests unitaires et d'intégration xUnit (Domaine, Services, EF Core SQLite, lecteurs GLB/SOFA/WAV, Seeder idempotent et validation réelle sur `auralisateur-legacy/assets/`).

## [0.1.0] - 2026-12-01 — Sprint 0 : Socle Visual Studio, ABI native, tests et CI/CodeQL

### Ajouté
- Solution Visual Studio unifiée [Auralizer.sln](Auralizer.sln) (`Debug|x64` et `Release|x64`) combinant `.NET 10` (C#) et `C++20` (MSVC).
- Squelette hexagonal C# : `Auralizer.Domain` (`Vector3D`), `Auralizer.Application` (`IAudioEnginePort`), `Auralizer.Infrastructure` (`NativeEngineBridge` via `[LibraryImport]`), `Auralizer.UI` (fenêtre Avalonia).
- Squelette natif C++20 :
  - Contrat ABI C stable dans `native/reverb_api/include/auralizer/reverb_plugin_api.h` (+ `CMakeLists.txt` pour SDK plugins externes).
  - `Auralizer.Native.Engine` (`AuralizerEngine.dll`) et plugin dynamique initial `Auralizer.Reverb.FdnLight` (`plugins/reverb/reverb_fdn_light.dll`).
- Feuille de route complète ([ROADMAP.md](ROADMAP.md)) et documentation initiale ([README.md](README.md)).

### Infrastructure / CI
- Configuration du dépôt : `.gitignore` (exclusion de `auralisateur-legacy/`, archives et artefacts de build), `.editorconfig`, `.clang-format`, `Directory.Build.props`, `Directory.Packages.props`.
- Workflows GitHub Actions : build + tests C#/C++ (`ci.yml`) et analyse statique CodeQL C# + C++ (`codeql.yml`).

### Tests
- Suite C++ (`Auralizer.Native.Tests`) vérifiant les versions ABI du moteur et le chargement dynamique (`LoadLibraryW`) de `reverb_fdn_light.dll`.
- Suite C# xUnit (`Auralizer.Tests`) vérifiant `Vector3D` et l'interop P/Invoke avec `AuralizerEngine.dll`.
