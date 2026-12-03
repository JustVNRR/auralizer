# Plugins de réverbération (`ABI C`)

Les algorithmes de réverbération sont totalement découplés du moteur audio et compilés sous forme de bibliothèques dynamiques découvertes au démarrage dans `plugins/reverb/*.dll`.

---

## 1. Découverte dynamique & Cycle de vie

`ReverbPluginManager` (dans `native/Auralizer.Native.Engine/src/reverb_plugin_manager.h`) inspecte les DLL voisines du moteur et résout l'unique symbole exporté :

```c
AURALIZER_REVERB_EXPORT const AuralizerReverbPluginV1* auralizer_reverb_get_plugin_v1(void);
```

Chaque plugin valide la version d'ABI (`AURALIZER_REVERB_API_VERSION = 1`) et renseigne `AuralizerReverbCapabilities` :
* identifiant (`plugin_id`), nom et version ;
* capacités matérielles/acoustiques (`supports_gpu`, `supports_raytracing`, `supports_ambisonics`) ;
* masque des modes supportés (`AURALIZER_REVERB_MODE_BIT_PARAMETRIC`, `HYBRID`, `CONVOLUTION`).

### Remplacement à chaud sans coupure

Lors d'un changement de plugin ou de mode depuis <xref:Auralizer.UI.ViewModels.AudioSettingsViewModel> :

1. Le thread contrôle crée la nouvelle instance `ReverbBinding`, configure sa HRTF `.sofa` et réinjecte `CachedRoomGeometry`.
2. La commande `CommandType::SwapReverb` remplace atomiquement `active_reverb_` dans le thread audio.
3. L'ancienne instance est renvoyée par `retire_queue_` puis détruite hors thread temps réel.

---

## 2. Implémentations fournies

| Plugin | Identifiant | Technologie interne | Modes supportés |
| :--- | :--- | :--- | :--- |
| **`reverb_steamaudio.dll`** | `steamaudio` | **Intel Embree** ray tracing + encodage **Ambisonics** + décodage binaural | `Parametric`, `Hybrid`, `Convolution` |
| **`reverb_fdn_light.dll`** | `fdn_light` | Estimation **Sabine/Eyring** + matrice **FDN 8 canaux** sans dépendance externe | `Parametric` |

---

## 3. Injection de géométrie et matériaux 3 bandes

Les matériaux 10 bandes du domaine (<xref:Auralizer.Domain.Entities.AcousticMaterial>, portés par <xref:Auralizer.Domain.ValueObjects.AcousticSpectrum>) sont projetés vers le modèle 3 bandes (`ToThreeBandAbsorption()`) attendu par `AuralizerReverbMaterial` :
* `absorption[3]` (graves / médiums / aigus),
* `scattering`,
* `transmission[3]`.

Pour développer un plugin externe (par exemple **CUDA / NVIDIA OptiX** ou convolution FIR personnalisée) avec CMake sans recompiler Auralizer, consultez le [Guide SDK Plugins de réverbération](../REVERB_PLUGIN_SDK.md).
