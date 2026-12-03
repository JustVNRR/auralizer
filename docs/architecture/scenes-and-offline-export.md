# Concerts, persistance & export WAV offline

Ce document détaille les trois flux transverses entre la couche UI, les services applicatifs et le moteur natif : chargement orchestral, persistance JSON de scène et rendu WAV binaural hors ligne.

---

## 1. Catalogue unifié & Chargement asynchrone de concert

<xref:Auralizer.Application.Services.OrchestraPresetService> regroupe les sources du catalogue par `WorkGroup` pour construire les presets **PHENICX** (`Mozart` 10 pistes, `Beethoven` 20 pistes, `Mahler` 30 pistes, `Bruckner` 39 pistes) et répartit chaque pupitre en arc symphonique (`BuildOrchestraLayoutOnStage`) sur la zone détectée par <xref:Auralizer.Application.Services.RoomStageResolver>.

Dans <xref:Auralizer.UI.ViewModels.Scene3DViewModel> (`LoadSelectedStageCatalogItemAsync` / `LoadOrchestraPresetAsync`) :

* Le calcul de disposition et les chargements WAV natifs (`AddSourceFromWav`, `SetSourceGainDb`, `SetSourcePlayback`) sont exécutés **séquentiellement en tâche de fond (`Task.Run`)** afin d'éviter toute contention concurrente sur l'état contrôle de `NativeEngineBridge`.
* Entre chaque piste, le thread UI met à jour `LoadingProgress` (0–100 %), le statut textuel et maintient `IsBusy == true` (curseur sablier fenêtre entière + barre de progression).

---

## 2. Persistance des scènes (`.auralscene.json`)

<xref:Auralizer.Application.Scenes.SceneDocument> (`CurrentSchemaVersion = 1`) capture l'état complet d'une session via <xref:Auralizer.Infrastructure.Persistence.JsonSceneFileStore> :

* Référence salle (`SceneRoomReference`), auditeur/HRTF (`SceneUserReference`) et réglages réverbération (`SceneReverbSettings`).
* Pose auditeur complète (<xref:Auralizer.Application.Scenes.SceneListenerSnapshot> en repère normalisé).
* Liste des pupitres (<xref:Auralizer.Application.Scenes.SceneSourceDocument>) incluant coordonnées `(X, Y, Z)`, gain en dB, état lecture/muet/solo/boucle et couleur d'affichage.

Au rechargement, le contexte externe (auditeur HRTF, plugin et mode de réverbération) est restauré avant le redéploiement des sources et l'alignement du curseur de concert.

---

## 3. Export WAV binaural déterministe *offline*

```mermaid
sequenceDiagram
    participant UI as Scene3DViewModel
    participant Exp as BinauralWavExporter
    participant Eng as IAudioEnginePort isolé
    participant Disk as Fichier WAV (48 kHz / 16 bits)

    Note over UI,Eng: N'interrompt jamais l'écoute WASAPI active
    UI->>Exp: ExportSceneOfflineAsync(scene, roomGeometry, materials, options)
    Exp->>Eng: Crée et initialise une instance moteur dédiée (sans StartAudio)
    Exp->>Eng: Charge HRTF, géométrie, réverbération, sources et lecture
    Exp->>Eng: FlushReverbSimulation()
    loop Par blocs de FrameSize échantillons
        Exp->>Eng: RenderOffline(buffer, frameCount)
    end
    Exp->>Disk: Écrit l'en-tête RIFF/WAVE + PCM stéréo 16 bits et PeakLinear
```

<xref:Auralizer.Infrastructure.Audio.BinauralWavExporter> instancie un moteur natif indépendant via sa fabrique `engineFactory` sans ouvrir de périphérique WASAPI, force la convergence initiale de la simulation (`FlushReverbSimulation()`) et extrait bloc par bloc un fichier RIFF/WAVE stéréo 16 bits reproductible.
