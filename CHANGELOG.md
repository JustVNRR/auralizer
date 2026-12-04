# Changelog

Toutes les modifications notables apportées à ce projet seront documentées dans ce fichier.

Le format repose sur [Keep a Changelog](https://keepachangelog.com/fr/1.1.0/), et ce projet adhère au [Semantic Versioning](https://semver.org/lang/fr/).

## [Unreleased]

## [1.2.2] - 2026-12-04 — Import de concerts (.zip), scan automatique de data/anechoics/ et nettoyage

### Ajouté
- **Import d'archives de concert (`.zip`) & scan automatique de `data/anechoics/` (`IConcertArchiveImporter`, `ConcertArchiveImporter`, `CatalogSeeder`, `SourcesView`)** :
  - Ajout du bouton **`+ Concert (.zip)`** dans l'onglet **Sources** permettant d'importer directement une archive multipiste (ex. **PHENICX-Anechoic** ou tout `.zip` contenant des pistes `.wav`) avec protection anti Zip-Slip.
  - Scan automatique de `data/anechoics/` au démarrage (`*.zip`, `*.wav` solo et sous-dossiers d'œuvres) par `CatalogSeeder`.

### Modifié
- **Nettoyage & renommage (`CatalogSeeder`, `CatalogRoomId`)** : suppression complète des références de reprise initiales et renommage du seeder et de l'identifiant de salle du catalogue (`CatalogSeeder`, `CatalogRoomId`, avec migration automatique transparente de la colonne SQLite dans `AppRuntimeHost`).

## [1.2.1] - 2026-12-04 — Assets acoustiques, matériaux et HRTF par défaut embarqués

### Corrigé
- **Assets embarqués & seeding autonome (`assets/rooms/`, `assets/hrtf/`, `CatalogSeeder`, `Auralizer.UI.csproj`, `publish-win-x64.ps1`)** :
  - Embarquement des 5 maquettes acoustiques (`Amphitheater.glb`, `BeauxArts.glb`, `Elmia.glb`, `Musikverein.glb`, `Pleyel.glb`), du catalogue des 69 matériaux (`materials.glb`) et du profil HRTF par défaut (`hrtfGardnerDiff.sofa`) directement dans `assets/` et dans le package Windows / Velopack.
  - Adaptation du seeder pour initialiser ces salles, matériaux et HRTF directement depuis `assets/`, et validation de leur présence dans `scripts/publish-win-x64.ps1`.
  - Mise à jour de la documentation (`docs/USER_GUIDE.md`, `README.md`) et des tests (`67/67` sous MTP dont `SeedAsyncFromBundledAssetsSeedsDefaultHrtfMaterialsAndFiveRooms`).

## [1.2.0] - 2026-12-03 — Installeur Windows Velopack, auto-update et affichage de version

### Ajouté
- **Installeur Windows & auto-update Velopack (`1.2.161`)** :
  - Intégration de `VelopackApp.Build().Run()` dans `Program.cs`, contrat `IAppUpdateService` / `VelopackAppUpdateService` vérifiant et téléchargeant les mises à jour différentielles en arrière-plan depuis les **GitHub Releases**, et bouton `Mettre à jour v...` en pied de fenêtre avec arrêt propre du moteur audio avant redémarrage.
  - Script [scripts/pack-velopack-win-x64.ps1](scripts/pack-velopack-win-x64.ps1) générant `Auralizer-win-Setup.exe` (`--runtime win-x64`, `--framework vcredist143-x64`), le package portable `.zip`, le `.nupkg` et les deltas, ainsi que le workflow automatique [`.github/workflows/release.yml`](.github/workflows/release.yml) déclenché sur les tags `v*.*.*`.
- **Affichage de la version dans l'interface (`Directory.Build.props`, `MainWindowViewModel`, `MainWindow.axaml`)** :
  - Version par défaut `<Version>1.2.0</Version>`, titre dynamique `Auralizer v...` et indicateur discret en bas du rail latéral gauche avec infobulle moteur/ABI.

### Modifié
- **Packaging & Documentation (`scripts/publish-win-x64.ps1`, `docs/USER_GUIDE.md`, `README.md`, `docs/architecture/rendering-and-mvvm.md`)** :
  - Copie complète de `assets/rooms/*.glb` et support du paramètre `-Version` dans `publish-win-x64.ps1`, documentation de l'installeur/auto-update Velopack et ajout des liens directs HRTF **SADIE II / SOFA Acoustics** dans le guide utilisateur.

### Tests
- `Auralizer.Tests` (66/66 sous MTP) : ajout de `CheckForUpdatesExposesPendingUpdateAndStopsAudioOnApply` vérifiant `AppVersion`, `WindowTitle`, l'état de mise à jour prête et l'arrêt audio avant redémarrage.

## [1.1.0] - 2026-12-03 — Studio 3D immersif, maquettes architecturales GLB, documentation DocFX et CI/Sécurité

### Ajouté
- **Maquettes architecturales GLB & placement scénique (`assets/rooms/*_visual.glb`, `RoomStageResolver`, `ProceduralMeshFactory`)** :
  - Génération et packaging des maquettes visuelles dédiées pour les grandes salles (`Amphitheater`, `BeauxArts`, `Elmia`, `Musikverein`, `Pleyel`) avec bascule à chaud (`M`) vers la maquette acoustique Embree.
  - Placement scénique automatique en arc symphonique selon la scène détectée, modèles procéduraux détaillés d'instruments orientés vers le public, et caméra **Orbite (`V`)** bornée à l'intérieur de la salle.
- **Studio 3D immersif & ergonomie (`Scene3DView`, `MainWindow`, `CameraController`, `SceneViewportControl`)** :
  - Navigation souris à la molette (**Molette** pour avancer/reculer en 1re personne ou zoomer en Orbite ; **Clic droit + Molette** pour monter/descendre en altitude).
  - Interface pilotée par icônes, sélecteur unifié Concert / Source anéchoïque, chargement asynchrone avec barre de progression, étiquettes 3D par pupitre, et mode **plein écran immersif (`F11` / `Échap`)**.
  - Logo applicatif et icône Windows personnalisée (`assets/auralizer-logo.png`, `src/Auralizer.UI/Assets/auralizer.ico`).
- **Documentation DocFX, GitHub Pages & Guides (`docs/`)** :
  - Portail de documentation **DocFX** (`docs/docfx.json`, guides d'architecture, référence API XML) déployé automatiquement sur GitHub Pages (`.github/workflows/docs.yml`).
  - Guide utilisateur complet ([docs/USER_GUIDE.md](docs/USER_GUIDE.md)) documentant le studio, le workflow de modélisation externe **Blender → `.glb`** et les liens de téléchargement d'enregistrements anéchoïques libres (Aalto University, Zenodo PHENICX-Anechoic).
- **Sécurité & automatisation des dépendances (`.github/dependabot.yml`)** :
  - Surveillance hebdomadaire Dependabot pour les paquets NuGet (alignée sur `.NET 10` et `xunit.v3 3.x`) et les GitHub Actions.
- **Navigation clavier complète aux flèches (`CameraController`, `SceneViewportControl`)** :
  - `↑` / `↓` / `←` / `→` pour avancer, reculer et se déplacer latéralement ;
  - `Maj + ↑` / `Maj + ↓` pour monter / descendre ;
  - `Ctrl + ←` / `Ctrl + →` pour tourner la tête à gauche / droite et `Ctrl + ↑` / `Ctrl + ↓` pour lever / baisser la tête (`ApplyKeyboardRotation`).

### Corrigé
- **Silence acoustique hors salle (`audio_engine.cpp`, `BoundingBox3D`)** : détection géométrique d'appartenance à la salle par lancer de 6 rayons orthogonaux (`RoomContainmentMesh`, transition *lock-free*) et atténuation douce vers zéro (champ direct + envoi et mix réverbération) dès que l'auditeur sort du volume de la salle.
- **Test de localisation HRTF et pré-écoute (`UsersViewModel`, `SourcesViewModel`, `MainWindowViewModel`)** : ancrage relatif à la position et à l'orientation actives de l'auditeur (Gauche `-2 m`, Avant `+2 m`, Droite `+2 m`), signal multi-harmonique (`440/880/1760/3520 Hz`), coupure temporaire de la réverbération avec restauration à la fin du test et recentrage temporaire si l'auditeur se trouve hors salle pendant `Test G / C / D`.
- **Viewport 3D (`SceneViewportControl`)** : implémentation de `ICustomHitTest` et d'un `Render` transparent pour corriger le *hit-testing* Avalonia 12 (clics, glissés, molette et focus clavier), prise de focus automatique à l'affichage, et rotation de caméra au clic gauche glissé dans le vide.
- **Moteur audio & plugins de réverbération (`audio_engine.cpp`, `steamaudio_reverb_plugin.cpp`, `fdn_light_plugin.cpp`)** : suppression de la double atténuation en distance (`1 / sqrt(distance)` pour l'envoi réverb), préservation de la position de source lors des changements de plugin/mode, calibrage de `Steam Audio · Hybrid` (transition `0.25 s`, normalisation de queue dans les grandes salles, durée `3.0 s` / 12 rebonds, fallback Eyring pour l'affichage $RT_{60}$) et de `FDN Light` (gain `0.50`).
- **Géométrie & cadrage des salles (`SharpGltfRoomGeometryLoader`, `CameraController`)** : correction de l'estimation de volume des `.glb` à normales mixtes et hauteur d'écoute ajustée dans les salles avec sous-sol (`Pleyel`, `BeauxArts`).

### Modifié
- **Interface Studio 3D simplifiée** : ouverture directe sur `Studio 3D (Écoute)` en mode `1re pers.` par défaut avec `Musikverein` chargée, démarrage automatique WASAPI, barre directe **Salle / Réverb ON-OFF / Mode / Niveau / RT60** dans la vue 3D, et lecture immédiate sur `+ Placer` et `Charger concert`.
- **Tests & CI/CD** : migration de `Auralizer.Tests` vers le runner natif **Microsoft.Testing.Platform (MTP)** sous `.NET 10` (`global.json`, `.github/workflows/ci.yml`, `README.md`), mise à niveau vers **CodeQL Action v4** avec filtrage SARIF de `native/third_party/`, et mise à jour des GitHub Actions vers Node 24 (`#1`).

### Tests
- `Auralizer.Native.Tests` (11/11) et `Auralizer.Tests` (65/65 sous MTP), dont `ListenerOutsideRoomProducesSilenceAndReEnteringRestoresAudio`, `ListenerOutsideRoomIsSilentAndInsideRoomIsAudible`, `PlayLocalizationTestPositionsSourceRelativeToListenerAndRestoresReverb`, `SceneViewportReceivesMouseDragWheelAndKeyboardInput`, `SceneViewportSupportsArrowShiftAndCtrlNavigation` et `AllReverbModesProduceAudibleTailAfterHotSwapOnHallGeometry`.

## [1.0.0] - 2026-12-02 — Sprint 7 : Performance 39 sources, dégradation gracieuse, sécurité CodeQL, packaging Windows et documentation

### Ajouté
- **Dégradation gracieuse automatique du DSP (`DspLoadGuard`)** :
  - Surveillance continue en temps réel (seuil par défaut 75 %, hystérésis sur 3 mesures consécutives) avec bascule automatique par paliers (`Convolution` → `Hybrid` → `Parametric` → `fdn_light`) dans `AudioSettingsViewModel` et bandeau d'alerte ambre non bloquant dans `AudioSettingsView`.
- **Optimisations temps réel C++20 (`reverb_steamaudio.dll`)** :
  - Lecture lock-free via atomiques de la transformation auditeur sur le thread audio (`steamaudio_process_block`), dimensionnement des threads Embree adapté aux architectures hybrides P/E (`hardware_concurrency / 4`, borné `[2, 4]`), cadencement minimum `45 ms` entre passes interactives, et budget adaptatif des rayons (`2048` → `512`) signalé via `degraded_mode`.
- **Sécurité & Durcissement CodeQL** :
  - Protection stricte contre la traversée de chemin (`cs/zipslip`) lors de l'extraction de `PHENICX-Anechoic_1.zip` dans le seeder.
- **Packaging Windows autonome & Documentation complète** :
  - Script [scripts/publish-win-x64.ps1](scripts/publish-win-x64.ps1) produisant un package autonome (`Auralizer.UI.exe`, `AuralizerEngine.dll`, `phonon.dll`, `plugins/reverb/*.dll`, `assets/hrtf/catalog.json`, et option `-IncludeSeededData` / `-CreateZip`).
  - Guide développeur externe [docs/REVERB_PLUGIN_SDK.md](docs/REVERB_PLUGIN_SDK.md) pour compiler et charger à chaud un plugin ABI C externe sans recompiler l'application, et mise à jour complète de [README.md](README.md).

### Modifié
- Centralisation de toutes les sorties de compilation (`bin`, `obj`, natif et `.NET 10`) sous le répertoire racine unique `bin/` (`UseArtifactsOutput=true`) et ajout direct de `CommunityToolkit.Mvvm` dans `Auralizer.Tests`.

### Tests
- `Auralizer.Native.Tests` (10/10) : ajout du benchmark soutenu 39 pistes simultanées (`Bruckner39SourcesRealTimeBudgetSustained`, 1,71 s audio rendus sous budget temps réel avec Steam Audio Embree `Hybrid`).
- `Auralizer.Tests` (45/45) : ajout des tests d'hystérésis et cascade `DspLoadGuardTests` et du test E2E orchestral 39 pistes sur géométrie réelle `Musikverein.glb` (`Concert39SourcesBenchmarkTests`).

## [0.7.0] - 2026-12-02 — Sprint 6 : Mode Concert, presets d'orchestre PHENICX, sauvegarde de scènes et export binaural WAV

### Ajouté
- **Mode « Concert » & Contrôles par pupitre (`Scene3DView` / `Scene3DViewModel` / `SceneSourceItemViewModel`)** :
  - Barre de transport globale dédiée (`▶ Concert`, `⏸ Pause`, `⏹ Stop`), curseur de progression interactif (*Seek*) synchronisant l'horloge maître `ConcertSeek` et rafraîchissement temps réel `mm:ss / mm:ss`.
  - Liste des pupitres avec pastille couleur par famille d'instruments et contrôles directs par source (`▶/⏸`, `M` muet, `S` solo) en plus du panneau d'inspection.
- **Presets d'orchestre PHENICX (`OrchestraPresetService`)** :
  - Découverte automatique des œuvres multi-pistes du catalogue (`Mozart`, `Beethoven`, `Mahler`, `Bruckner`, etc.) et déploiement symphonique en arc de cercle face à l'auditeur (cordes devant, bois au centre, cuivres/percussions au fond), adapté et borné aux dimensions de la salle active.
- **Persistance complète `.auralscene.json` (`SceneDocument`, `ISceneFileStore`, `JsonSceneFileStore`)** :
  - Sauvegarde et rechargement complets d'une scène (salle, profil utilisateur / HRTF, plugin et mode de réverbération, position/orientation de l'auditeur, pupitres et états audio), avec raccordement `MainWindowViewModel` et `AvaloniaFilePickerService`.
- **Export Binaural WAV (`IBinauralWavExporter`, `BinauralWavExporter`)** :
  - Rendu *offline* déterministe sur une instance isolée de `NativeEngineBridge` produisant un fichier `.wav` stéréo RIFF/WAVE sans interrompre l'écoute WASAPI active.

### Tests
- `Auralizer.Native.Tests` (9/9) : non-régression complète du moteur C++20 et des plugins de réverbération.
- `Auralizer.Tests` (42/42) : ajout des tests de presets symphoniques et sérialisation JSON (`OrchestraPresetAndScenePersistenceTests`), test E2E réel de rendu et export binaural WAV avec vérification ILD (`BinauralWavExportTests`), et tests complets `Scene3DViewModelTests` (preset, seek, sauvegarde/chargement et export WAV).

## [0.6.0] - 2026-12-02 — Sprint 5 : Viewport 3D Silk.NET OpenGL, navigation temps réel et ray picking

### Ajouté
- **Chargement visuel 3D glTF (`IVisualMeshLoader` / `SharpGltfVisualMeshLoader`)** :
  - Extraction des sous-maillages GPU (sommets entrelacés position/normale/couleur), calcul des normales par face en l'absence d'accesseur `NORMAL`, résolution des couleurs catalogue `material_id` / PBR et normalisation optionnelle à `0.9 m` des modèles `.glb` d'instruments.
- **Renderer Silk.NET OpenGL (`2.23.0`) & Contrôle Avalonia (`OpenGlSceneRenderer`, `SceneViewportControl`)** :
  - Shaders adaptatifs GLSL (`#version 300 es` pour ANGLE Windows / `#version 330 core` pour OpenGL desktop) avec éclairage hémisphérique + Blinn-Phong, mode murs translucides en vue Orbite, grille métrique 1 m / 5 m et repère XYZ.
  - Kit procédural (`ProceduralMeshFactory`) d'archétypes d'instruments (`Strings`, `Brass`, `Woodwind`, `Percussion`, `Voice`, `Generic`) et avatar binaural d'auditeur, en plus des `.glb` personnalisés.
- **Navigation temps réel & Manipulation de sources (`CameraController`, `CoordinateSystemConverter`, `RayPicking`)** :
  - Modes caméra **1re personne** (`WASD`/`ZQSD`, `Espace`/`Ctrl`, `Shift`, rotation clic droit, hauteur à la molette) et **Orbite** (rotation, pan clic milieu, zoom), synchronisés en direct vers `IAudioEnginePort.SetListenerTransform`.
  - *Ray picking* à la souris pour sélectionner une source, la déplacer sur le plan du sol ou le long d'un axe du gizmo `(X, Y, Z)` avec mise à jour immédiate de la spatialisation.
- **Vue `Scène 3D interactive` (`Scene3DView` / `Scene3DViewModel` / `SceneSourceItemViewModel`)** :
  - Placement direct de sources depuis le catalogue filtrable, inspecteur X/Y/Z/Gain/Lecture/Muet/Solo/Boucle, barre Concert (`Play`, `Pause`, `Stop`) et connexion automatique à la salle active (`MainWindowViewModel` / `AppRuntimeHost`).

### Tests
- `Auralizer.Native.Tests` (9/9) : non-régression complète du moteur C++20 et des plugins de réverbération.
- `Auralizer.Tests` (38/38) : ajout des tests mathématiques 3D et *ray picking* (`Scene3DMathTests`), chargeur glTF visuel et usine procédurale (`VisualMeshLoaderAndProceduralTests`), interactions scène (`Scene3DViewModelTests`), et navigation headless vers la vue 3D (`MainWindowHeadlessTests`).

## [0.5.0] - 2026-12-02 — Sprint 4 : Interface Avalonia MVVM, écrans CRUD et panneau Audio/Réverbération

### Ajouté
- **Shell Avalonia 12 + MVVM (`CommunityToolkit.Mvvm`) et DI (`AppRuntimeHost`)** :
  - Conteneur `Microsoft.Extensions.DependencyInjection` initialisant SQLite, le seeder du catalogue initial, les services applicatifs et `NativeEngineBridge`, avec copie de `assets/hrtf/catalog.json` vers le répertoire d'exécution.
  - Navigation latérale entre 4 vues métier (`Utilisateurs`, `Salles`, `Sources`, `Audio / Réverbération`), barre de transport globale en mode **Concert** et barre d'état temps réel.
  - Abstraction `IFilePickerService` / `AvaloniaFilePickerService` (sélection `.sofa`, `.glb`, `.wav`, `.obj`) et convertisseur `HexToBrushConverter`.
- **Écrans CRUD complets** :
  - **Utilisateurs (`UsersView` / `UsersViewModel`)** : liste, création, renommage, sélection d'une HRTF prédéfinie (`catalog.json`) ou d'un `.sofa` local, activation du profil par défaut et suppression.
  - **Salles (`RoomsView` / `RoomsViewModel`)** : catalogue des salles, filtrage par recherche, import `.glb`, inspection métrique (volume, surface, absorption moyenne, matériaux), renommage, chargement acoustique dans le moteur et suppression.
  - **Sources (`SourcesView` / `SourcesViewModel`)** : bibliothèque des sources anéchoïques (filtrage par texte et par groupe `PHENICX`/`Instrument`), import `.wav` + modèle visuel 3D `.glb`/`.obj`, gain par défaut, boucle, lecture/arrêt d'aperçu temps réel dans le moteur et suppression.
  - **Audio / Réverbération (`AudioSettingsView` / `AudioSettingsViewModel`)** : sélection du périphérique de sortie WASAPI, sélection dynamique du plugin de réverbération et du mode (`Parametric`, `Hybrid`, `Convolution`), gain wet, et télémétrie temps réel (CPU %, XRuns, pic dB, $RT_{60}$, rayons/bounces Embree).

### Modifié
- Migration des tests gérés vers `xunit.v3` (`3.2.2`) pour compatibilité avec `Avalonia.Headless.XUnit` (`12.2.1`) et remplacement de `TextBox.Watermark` par `PlaceholderText` (Avalonia 12).

### Tests
- `Auralizer.Native.Tests` (9/9) : non-régression complète du moteur C++20 et des plugins de réverbération.
- `Auralizer.Tests` (31/31) : ajout des tests unitaires MVVM (`UsersViewModelTests`, `RoomsViewModelTests`, `SourcesViewModelTests`, `AudioSettingsViewModelTests`) et du test UI headless Avalonia (`MainWindowHeadlessTests`).

## [0.4.0] - 2026-12-01 — Sprint 3 : Plugins de réverbération ABI C, Steam Audio Embree et FDN Light

### Ajouté
- **Contrat ABI C plugins (`reverb_plugin_api.h`)** : ajout de la géométrie acoustique 3D, matériaux 3 bandes, transformation auditeur, centroïde source, HRTF SOFA, modes (`Parametric`, `Hybrid`, `Convolution`) et télémétrie temps réel (`AuralizerReverbStats`).
- **Chargeur dynamique de plugins (`ReverbPluginManager`)** : découverte automatique des `plugins/reverb/*.dll` au runtime, bascule à chaud via file SPSC avec fondu anti-clic et fallback automatique sans recompilation.
- **Plugin `reverb_steamaudio.dll`** :
  - Accélération **Intel Embree** (CPU multi-thread), `IPLScene` + `IPLStaticMesh`, `IPLSimulator` asynchrone sur thread dédié, **Ambisonics** (ordre 1) et décodage binaural sur l'HRTF active.
  - Prise en charge des modes `Parametric`, `Hybrid` (recommandé temps réel) et `Convolution`.
- **Plugin `reverb_fdn_light.dll`** :
  - Réverbération autonome sans dépendance externe : calcul Sabine/Eyring des $RT_{60}$ par bande à partir des surfaces et matériaux + **FDN 8 canaux** avec matrice orthogonale de Householder et filtres d'absorption haute fréquence.
- **Pont C# (`IAudioEnginePort` / `NativeEngineBridge`)** : exposition complète des plugins, injection directe de `AcousticRoomGeometry` et `AcousticMaterial`, sélection de mode à chaud et statistiques.

### Tests
- `Auralizer.Native.Tests` (9/9) : vérification physique Sabine/Eyring (`Hall` vs `Studio`), simulation Embree `Hybrid` avec déplacements rapides, et commutation à chaud entre `fdn_light` et `steamaudio` (`Parametric`/`Hybrid`/`Convolution`).
- `Auralizer.Tests` (26/26) : interop complète des plugins et test réel de `Musikverein.glb` + `materials.glb` dans Steam Audio Embree.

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
  - **Seeder idempotent** prenant en charge le catalogue initial (`hrtfGardnerDiff.sofa`, salles `.glb`, 69 matériaux), l'extraction/indexation des 99 pistes de `PHENICX-Anechoic_1.zip` (Mozart, Beethoven, Mahler, Bruckner) et les sources solo.
- **Catalogue HRTF modernes** : manifeste [assets/hrtf/catalog.json](assets/hrtf/catalog.json) et script [scripts/fetch-hrtf-assets.ps1](scripts/fetch-hrtf-assets.ps1) pour télécharger les jeux **SADIE II** (`KEMAR D1` et `Neumann KU100 D2`).

### Tests
- Extension de `Auralizer.Tests` à 22 tests unitaires et d'intégration xUnit (Domaine, Services, EF Core SQLite, lecteurs GLB/SOFA/WAV, Seeder idempotent et validation sur les assets réels).

## [0.1.0] - 2026-12-01 — Sprint 0 : Socle Visual Studio, ABI native, tests et CI/CodeQL

### Ajouté
- Solution Visual Studio unifiée [Auralizer.sln](Auralizer.sln) (`Debug|x64` et `Release|x64`) combinant `.NET 10` (C#) et `C++20` (MSVC).
- Squelette hexagonal C# : `Auralizer.Domain` (`Vector3D`), `Auralizer.Application` (`IAudioEnginePort`), `Auralizer.Infrastructure` (`NativeEngineBridge` via `[LibraryImport]`), `Auralizer.UI` (fenêtre Avalonia).
- Squelette natif C++20 :
  - Contrat ABI C stable dans `native/reverb_api/include/auralizer/reverb_plugin_api.h` (+ `CMakeLists.txt` pour SDK plugins externes).
  - `Auralizer.Native.Engine` (`AuralizerEngine.dll`) et plugin dynamique initial `Auralizer.Reverb.FdnLight` (`plugins/reverb/reverb_fdn_light.dll`).
- Feuille de route complète ([ROADMAP.md](ROADMAP.md)) et documentation initiale ([README.md](README.md)).

### Infrastructure / CI
- Configuration du dépôt : `.gitignore` (exclusion de `data/`, archives et artefacts de build), `.editorconfig`, `.clang-format`, `Directory.Build.props`, `Directory.Packages.props`.
- Workflows GitHub Actions : build + tests C#/C++ (`ci.yml`) et analyse statique CodeQL C# + C++ (`codeql.yml`).

### Tests
- Suite C++ (`Auralizer.Native.Tests`) vérifiant les versions ABI du moteur et le chargement dynamique (`LoadLibraryW`) de `reverb_fdn_light.dll`.
- Suite C# xUnit (`Auralizer.Tests`) vérifiant `Vector3D` et l'interop P/Invoke avec `AuralizerEngine.dll`.

[Unreleased]: https://github.com/JustVNRR/auralizer/compare/v1.2.2...HEAD
[1.2.2]: https://github.com/JustVNRR/auralizer/compare/v1.2.1...v1.2.2
[1.2.1]: https://github.com/JustVNRR/auralizer/compare/v1.2.0...v1.2.1
[1.2.0]: https://github.com/JustVNRR/auralizer/compare/v1.1.0...v1.2.0
[1.1.0]: https://github.com/JustVNRR/auralizer/compare/v1.0.0...v1.1.0
[1.0.0]: https://github.com/JustVNRR/auralizer/compare/v0.7.0...v1.0.0
[0.7.0]: https://github.com/JustVNRR/auralizer/compare/v0.6.0...v0.7.0
[0.6.0]: https://github.com/JustVNRR/auralizer/compare/v0.5.0...v0.6.0
[0.5.0]: https://github.com/JustVNRR/auralizer/compare/v0.4.0...v0.5.0
[0.4.0]: https://github.com/JustVNRR/auralizer/compare/v0.3.0...v0.4.0
[0.3.0]: https://github.com/JustVNRR/auralizer/compare/v0.2.0...v0.3.0
[0.2.0]: https://github.com/JustVNRR/auralizer/compare/v0.1.0...v0.2.0
[0.1.0]: https://github.com/JustVNRR/auralizer/releases/tag/v0.1.0
