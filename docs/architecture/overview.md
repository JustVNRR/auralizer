# Architecture globale & séparation hexagonale

Auralizer est conçu selon une **architecture hexagonale (Ports & Adapters)** côté C# / `.NET 10` couplée à un moteur audio temps réel **C++20** isolé derrière une frontière ABI C stable.

---

## 1. Vue d'ensemble en 5 couches

```mermaid
flowchart TB
    UI["Auralizer.UI<br/>(Avalonia MVVM, Silk.NET OpenGL, Composition Root)"]
    App["Auralizer.Application<br/>(Ports, Services métier, Stage Resolver, DspLoadGuard)"]
    Domain["Auralizer.Domain<br/>(Entités, Objets-Valeurs, Modèles acoustiques)"]
    Infra["Auralizer.Infrastructure<br/>(SQLite/EF Core, SharpGLTF, JSON, WAV, P/Invoke)"]
    Native["native/Auralizer.Native.Engine<br/>(C++20 lock-free, miniaudio WASAPI, Steam Audio SOFA)"]
    Plugins["plugins/reverb/*.dll<br/>(reverb_steamaudio.dll / reverb_fdn_light.dll)"]

    UI --> App
    UI --> Infra
    App --> Domain
    Infra --> App
    Infra --> Domain
    Infra -->|P/Invoke ABI C| Native
    Native -->|ABI C AuralizerReverbPluginV1| Plugins
```

### Règle de dépendance

1. **`Auralizer.Domain`** ne dépend d'aucun package externe ni d'aucune couche technique. Il porte les invariants acoustiques et géométriques (`AcousticScene`, `Room`, `AudioSource`, `UserProfile`, `BoundingBox3D`, `Transform3D`).
2. **`Auralizer.Application`** définit les contrats d'entrée/sortie (**Ports**) et les services d'orchestration métier (`OrchestraPresetService`, `RoomStageResolver`, `DspLoadGuard`).
3. **`Auralizer.Infrastructure`** implémente les ports vers le système de fichiers, SQLite, glTF 2.0, SOFA, WAV et la DLL native C++20.
4. **`Auralizer.UI`** assemble l'application dans <xref:Auralizer.UI.Services.AppRuntimeHost>, héberge les ViewModels MVVM et pilote le viewport OpenGL 3D.

---

## 2. Racine de composition & table Ports ↔ Adaptateurs

<xref:Auralizer.UI.Services.AppRuntimeHost> résout les chemins locaux (`data/`, `assets/rooms/`, `hrtf/catalog.json`), enregistre les dépendances via `Microsoft.Extensions.DependencyInjection` et vérifie la création de <xref:Auralizer.Infrastructure.Persistence.AuralizerDbContext>.

| Port (`Auralizer.Application.Ports`) | Implémentation (`Auralizer.Infrastructure`) | Rôle |
| :--- | :--- | :--- |
| <xref:Auralizer.Application.Ports.IAudioEnginePort> | <xref:Auralizer.Infrastructure.Audio.NativeEngineBridge> | Pont P/Invoke vers `AuralizerEngine.dll` |
| <xref:Auralizer.Application.Ports.IBinauralWavExporter> | <xref:Auralizer.Infrastructure.Audio.BinauralWavExporter> | Rendu binaural WAV stéréo *offline* déterministe |
| <xref:Auralizer.Application.Ports.ISceneFileStore> | <xref:Auralizer.Infrastructure.Persistence.JsonSceneFileStore> | Sérialisation JSON `.auralscene.json` |
| <xref:Auralizer.Application.Ports.IRoomRepository> | <xref:Auralizer.Infrastructure.Persistence.SqliteRoomRepository> | Persistance des salles |
| <xref:Auralizer.Application.Ports.IAudioSourceRepository> | <xref:Auralizer.Infrastructure.Persistence.SqliteAudioSourceRepository> | Persistance des sources et œuvres PHENICX |
| <xref:Auralizer.Application.Ports.IUserProfileRepository> | <xref:Auralizer.Infrastructure.Persistence.SqliteUserProfileRepository> | Persistance des profils auditeurs |
| <xref:Auralizer.Application.Ports.IAcousticMaterialRepository> | <xref:Auralizer.Infrastructure.Persistence.SqliteAcousticMaterialRepository> | Catalogue des matériaux acoustiques |
| <xref:Auralizer.Application.Ports.IRoomGeometryLoader> | <xref:Auralizer.Infrastructure.Assets.SharpGltfRoomGeometryLoader> | Extraction géométrie acoustique + matériaux depuis `.glb` |
| <xref:Auralizer.Application.Ports.IVisualMeshLoader> | <xref:Auralizer.Infrastructure.Assets.SharpGltfVisualMeshLoader> | Chargement des maillages OpenGL `.glb` |
| <xref:Auralizer.Application.Ports.ISofaValidator> | <xref:Auralizer.Infrastructure.Assets.SofaFileValidator> | Validation HDF5 / SOFA des profils HRTF |
| <xref:Auralizer.Application.Ports.IWavMetadataReader> | <xref:Auralizer.Infrastructure.Assets.WavMetadataReader> | Lecture des en-têtes RIFF/WAVE |
| <xref:Auralizer.Application.Ports.IConcertArchiveImporter> | <xref:Auralizer.Infrastructure.Seeding.ConcertArchiveImporter> | Extraction et indexation d'archives de concert `.zip` |
| <xref:Auralizer.Application.Ports.IDataSeeder> | <xref:Auralizer.Infrastructure.Seeding.CatalogSeeder> | Seeding idempotent des 5 salles, HRTF et scan automatique de `data/anechoics/` |

---

## 3. Séparation `src/` vs `native/` et sorties unifiées `bin/`

* **`src/`** regroupe exclusivement les projets managés `.NET 10` (`net10.0`, nullable strict, `TreatWarningsAsErrors`, analyseurs Roslyn).
* **`native/`** regroupe les cibles C++20 MSVC (`Auralizer.Native.Engine`, plugins de réverbération, tests CppUnitTest, SDK CMake `native/reverb_api/`) ainsi que `native/third_party/` (`miniaudio`, `steamaudio`).
* **Sortie unifiée `bin/`** : `Directory.Build.props` redirige tous les binaires et intermédiaires managés (`bin/x64/<Projet>/<config>/`, `bin/obj/`) au même titre que les `.vcxproj` (`bin/x64/native/<Config>/`), en conservant `src/` et `native/` totalement exempts de artefacts de compilation.

---

## 4. Conventions de repères 3D

L'ensemble de la chaîne applicative et DSP travaille en **repère main droite Y-up** (identique à **glTF 2.0** et **Steam Audio** : `+X` droite, `+Y` haut, `-Z` avant).

<xref:Auralizer.UI.Rendering.CoordinateSystemConverter> fournit :
* la conversion des bases `(Forward, Right, Up)` depuis `(Yaw, Pitch)` pour les caméras et l'auditeur <xref:Auralizer.Domain.ValueObjects.Transform3D> ;
* la conversion depuis/vers le repère Blender Z-up (`FromBlenderZUp`, `ToBlenderZUp`) lors de l'exploitation des géométries historiques.
