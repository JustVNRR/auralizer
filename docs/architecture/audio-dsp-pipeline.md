# Moteur audio C++20 & Pipeline DSP

Le moteur natif (`native/Auralizer.Native.Engine`) exécute le mixage binaural jusqu'à **64 voix** (`kMaxVoices = 64`) à **48 kHz / 512 échantillons par bloc** en respectant un strict confinement sans verrou côté thread audio.

---

## 1. Communication lock-free Contrôle ↔ Audio

```mermaid
sequenceDiagram
    participant UI as Thread Contrôle (.NET / UI)
    participant Q as SpscQueue&lt;AudioCommand, 1024&gt;
    participant RT as Callback WASAPI Temps Réel
    participant RQ as SpscQueue&lt;RetireItem, 256&gt;

    Note over UI,RT: Aucune allocation ni std::mutex dans le thread audio
    UI->>UI: Prépare VoicePayload / IPLHRTF / ReverbBinding / RoomContainmentMesh
    UI->>Q: try_push(AudioCommand)
    UI->>RQ: try_pop(RetireItem) puis libère les anciennes ressources
    RT->>Q: try_pop(AudioCommand) en début de bloc
    RT->>RT: Applique commandes & swap pointeurs
    RT->>RQ: try_push(RetireItem) si ressource remplacée/supprimée
    RT->>RT: Mixage direct + envoi réverb + sortie stéréo
```

### Garanties temps réel dans `AudioEngine`

* **File de commandes SPSC (`spsc_queue.h`)** : `SpscQueue<AudioCommand, 1024>` avec alignement ligne de cache (`alignas(64)`) séparant `head_` et `tail_` (`memory_order_acquire` / `release`).
* **File de retraite (`SpscQueue<RetireItem, 256>`)** : lorsqu'une voix est retirée ou qu'un profil HRTF, un plugin de réverbération ou un maillage de salle est remplacé (`SwapHrtf`, `SwapReverb`, `SwapRoomMesh`), l'ancien pointeur est renvoyé au thread contrôle via `retire_queue_` pour y être libéré sans jamais appeler `delete` dans le callback WASAPI.
* **Tampons préalloués** : tous les vecteurs de travail (`mono_scratch_`, `left_scratch_`, `right_scratch_`, `mix_left_`, `mix_right_`, `reverb_send_mono_`, `reverb_out_stereo_`, `pending_stereo_`) sont dimensionnés à l'initialisation.

---

## 2. Chaîne de traitement par bloc

À chaque bloc interne (`render_internal_block()`), le thread audio exécute les étapes suivantes :

1. **Drain des commandes** : `process_commands()` dépile `command_queue_` et met à jour les `VoiceSlot`, l'état global concert (`concert_playing_`, `concert_frame_cursor_`), la transformation auditeur et les ressources actives.
2. **Spatialisation directe par source** :
   * Gestion des états individuels (`is_playing`, `is_muted`, `is_solo`, `loop`) et lissage progressif des gains (`smoothed_gain`, `smoothed_reverb_gain`) pour éviter tout clic.
   * Rendu binaural direct via `IPLBinauralEffect` (Steam Audio) avec le profil `IPLHRTF` actif issu du fichier `.sofa`.
3. **Accumulation d'envoi réverbération & traitement plugin** :
   * Somme pondérée vers `reverb_send_mono_`, passée à `active_reverb_.vtable->process_block(...)`.
4. **Coupure acoustique hors salle (`RoomContainmentMesh`)** :
   * Le test d'appartenance au maillage `active_room_mesh_` met à jour `listener_inside_room_` et fait glisser `smoothed_room_gate_` vers `0` si l'auditeur quitte le volume de la salle (coupant proprement champ direct et réverbération).
5. **Télémétrie atomique** : mise à jour de `stat_active_voices_`, `stat_playing_voices_`, `stat_concert_cursor_`, `stat_dsp_load_` et des statistiques du plugin réverbération actif.

---

## 3. Pont managé & Dégradation gracieuse DSP

* Côté `.NET`, <xref:Auralizer.Infrastructure.Audio.NativeEngineBridge> expose ces primitives via `[LibraryImport]` vers <xref:Auralizer.Application.Ports.IAudioEnginePort>.
* Côté interface, <xref:Auralizer.UI.ViewModels.AudioSettingsViewModel> interroge périodiquement `GetStats()` et `GetReverbStats()` puis soumet la charge DSP à <xref:Auralizer.Application.Services.DspLoadGuard> :

```mermaid
flowchart LR
    Load["Charge DSP >= 75 %<br/>pendant 3 ticks consécutifs"] --> CheckPlugin{"Plugin == steamaudio ?"}
    CheckPlugin -->|Oui| Mode{"Mode actuel"}
    Mode -->|Convolution| Hybrid["Bascule vers Hybrid"]
    Mode -->|Hybrid| Parametric["Bascule vers Parametric"]
    Mode -->|Parametric| Fdn["Bascule vers fallback CPU<br/>fdn_light (Parametric)"]
```

Cette politique à hystérésis (`DefaultOverloadThresholdPercent = 75 %`, `DefaultConsecutiveOverloadTicks = 3`) évite les bascules intempestives sur des pics transitoires et garantit la continuité audio sur des scènes orchestrales jusqu'à 39–64 pistes.
