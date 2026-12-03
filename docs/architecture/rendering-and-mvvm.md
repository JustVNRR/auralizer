# Studio 3D (Silk.NET OpenGL) & UI Avalonia MVVM

La couche interface sépare strictement la logique de présentation (**ViewModels MVVM**), les **contrôles de rendu OpenGL / superposition** et les **moteurs mathématiques 3D**.

---

## 1. Hiérarchie MVVM

```mermaid
flowchart TB
    Main["MainWindowViewModel"] --> Users["UsersViewModel"]
    Main --> Sources["SourcesViewModel"]
    Main --> Scene["Scene3DViewModel"]
    Main --> Rooms["RoomsViewModel"]
    Main --> Audio["AudioSettingsViewModel"]
    Scene --> Items["SceneSourceItemViewModel (0..N)"]
    Scene -.->|Synchronise salle| Rooms
    Scene -.->|Lit réverbération & sortie| Audio
```

* <xref:Auralizer.UI.ViewModels.MainWindowViewModel> gère le cycle d'initialisation (`InitializeAsync`), la navigation entre les 4 sections, le thème sombre/clair, le mode plein écran immersif (`IsFullScreen`), l'affichage de la version (`AppVersion`) et la télémétrie en pied de fenêtre. Il reçoit également <xref:Auralizer.UI.Services.IAppUpdateService> (<xref:Auralizer.UI.Services.VelopackAppUpdateService>), couplé au hook de démarrage `VelopackApp.Build().Run()` dans `Program.cs`, pour vérifier et télécharger les mises à jour en arrière-plan depuis les GitHub Releases.
* <xref:Auralizer.UI.ViewModels.Scene3DViewModel> centralise la scène active, le catalogue unifié concert/source, le chargement asynchrone (`LoadSelectedStageCatalogItemAsync`), le mixage par pupitre (<xref:Auralizer.UI.ViewModels.SceneSourceItemViewModel>) et les raccourcis du studio.

---

## 2. Double maillage & Résolution automatique de scène

Lors du chargement d'une salle (<xref:Auralizer.Domain.Entities.Room>) dans <xref:Auralizer.UI.ViewModels.Scene3DViewModel> :

1. **Maillage visuel** (`VisualModelPath`, ex. `assets/rooms/*_visual.glb`) : modèle architectural détaillé affiché par défaut.
2. **Maillage acoustique** (`AcousticModelPath`) : utilisé par Embree et rendu visible à la demande via `ShowAcousticModel` (`M`), avec coloration par absorption moyenne `α` et extraction d'arêtes (`BuildAcousticSurfaceEdgeLines`).
3. **Détection de la scène & du public** (<xref:Auralizer.Application.Services.RoomStageResolver>) :
   * Salles seedées connues (`IsKnownSeededHall`) : plateau pré-calibré (`RoomStageZone`).
   * Salles importées : détection géométrique depuis <xref:Auralizer.Domain.Acoustics.AcousticRoomGeometry> ou inférence depuis <xref:Auralizer.Domain.ValueObjects.BoundingBox3D>.

---

## 3. Pipeline OpenGL, Caméras & Picking

* <xref:Auralizer.UI.Controls.SceneViewportControl> héberge le contexte OpenGL (`OpenGlControlBase`), la boucle clavier 60 Hz (`DispatcherTimer`), le pilotage souris (`RotateCamera`, `PanOrbit`, `DragFloorPlane`, `DragGizmoAxis`, molette avancer/reculer et clic droit + molette pour l'altitude).
* <xref:Auralizer.UI.Rendering.OpenGlSceneRenderer> dessine en passe unique : grille métrique (mode Orbite), instruments détaillés (<xref:Auralizer.UI.Rendering.ProceduralMeshFactory>) orientés selon `StageSourceYawRadians`, avatar auditeur, salle opaque ou translucide (Orbite), arêtes et gizmo XYZ.
* <xref:Auralizer.UI.Controls.SceneLabelsOverlayControl> projette les coordonnées monde des sources avec `ShowLabel == true` vers l'espace écran via <xref:Auralizer.UI.Rendering.CameraController>.
* <xref:Auralizer.UI.Rendering.CameraController> implémente la caméra **1re personne** (aux oreilles de l'auditeur) et la vue **Orbite** (`FrameOrbitOverListener`) qui calcule le recul arrière maximal dans les bornes de la salle (ramené à 80 % pour un cadrage immersif en surplomb).
* <xref:Auralizer.UI.Rendering.RayPicking> gère le lancer de rayon souris vers les sphères de sélection des sources, le plancher horizontal et les axes du gizmo `(X, Y, Z)`.
