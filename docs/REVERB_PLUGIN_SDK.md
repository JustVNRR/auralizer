# Guide SDK — Plugins de réverbération externes (`ABI C`)

L'architecture d'Auralizer découple entièrement le moteur audio temps réel (`AuralizerEngine.dll`) des algorithmes de réverbération via une interface **ABI C stable** chargée dynamiquement au démarrage depuis le dossier `plugins/reverb/*.dll`.

Vous pouvez ainsi développer, optimiser ou remplacer un algorithme de réverbération (par exemple une implémentation **CUDA / NVIDIA OptiX**, une convolution FIR partitionnée GPU, ou un modèle FDN sur mesure) **sans recompiler** l'application C# ni le moteur C++.

---

## 1. En-tête & CMake SDK

Le contrat complet est défini dans [native/reverb_api/include/auralizer/reverb_plugin_api.h](https://github.com/JustVNRR/auralizer/blob/main/native/reverb_api/include/auralizer/reverb_plugin_api.h) et exposé par le package CMake [native/reverb_api/CMakeLists.txt](https://github.com/JustVNRR/auralizer/blob/main/native/reverb_api/CMakeLists.txt) (cible `Auralizer::ReverbApi`, standard `C++20`).

Point d'entrée unique à exporter depuis votre DLL :

```c
AURALIZER_REVERB_EXPORT const AuralizerReverbPluginV1* auralizer_reverb_get_plugin_v1(void);
```

---

## 2. Contrat `AuralizerReverbPluginV1` (`AURALIZER_REVERB_API_VERSION = 1`)

| Fonction | Thread appelant | Rôle et contraintes |
| :--- | :--- | :--- |
| `get_capabilities` | Contrôle | Retourne l'identifiant (`plugin_id`), nom, version, drapeaux (`supports_gpu`, `supports_raytracing`, `supports_ambisonics`) et masque `supported_modes_mask` (`PARAMETRIC \| HYBRID \| CONVOLUTION`). |
| `create` / `destroy` | Contrôle | Instancie et libère l'état du plugin pour une fréquence d'échantillonnage (`sample_rate`) et une taille de bloc (`max_frame_size`). |
| `reset` | Contrôle | Remet les lignes à retard / buffers d'état à zéro. |
| `set_mode` | Contrôle | Change dynamiquement de mode (`0 = Parametric`, `1 = Hybrid`, `2 = Convolution`). |
| `set_hrtf_sofa` | Contrôle | Fournit le chemin UTF-8 du fichier `.sofa` actif (ou `NULL` pour la HRTF par défaut) afin de décoder un éventuel bus Ambisonics en binaural. |
| `set_geometry` | Contrôle | Injecte les sommets 3D glTF Y-up (`vertices_xyz`), triangles (`triangle_indices`), matériaux 3 bandes (`absorption`, `scattering`, `transmission`), volume ($m^3$) et surface totale ($m^2$). |
| `update_listener` | Contrôle | Met à jour position `(px,py,pz)` et repère `(forward, up)` de l'auditeur. |
| `update_source_centroid` | Contrôle | Fournit le centroïde pondéré en énergie des sources actives. |
| `flush_simulation` | Contrôle / Test | Force l'achèvement synchrone de la passe de simulation en attente (utile en test et en export *offline*). |
| `process_block` | **Audio Temps Réel** | Reçoit un bus d'envoi mono (`input_mono`, `frame_count` échantillons) et écrit une sortie stéréo binaurale entrelacée (`output_stereo_interleaved`, `2 * frame_count` flottants). |
| `get_stats` | Contrôle / UI | Renseigne `cpu_usage_percent`, `active_rays`, `degraded_mode`, `active_mode` et `estimated_rt60_mid`. |

> **Règle d'or temps réel (`process_block`)** : aucune allocation dynamique (`new`/`vector::push_back`), aucun appel système bloquant, aucun `std::mutex::lock()` susceptible d'attendre une passe de ray tracing. Utilisez des atomiques ou `std::unique_lock(..., std::try_to_lock)` avec mise à zéro ou fondu doux si la géométrie est en cours de remplacement.

---

## 3. Exemple pas à pas : créer un plugin externe avec CMake

### Arborescence de votre projet externe

```text
mon_plugin_reverb/
├── CMakeLists.txt
└── src/
    └── custom_reverb_plugin.cpp
```

### `CMakeLists.txt`

```cmake
cmake_minimum_required(VERSION 3.24)
project(MonPluginReverb LANGUAGES CXX)

add_subdirectory("D:/repositories/auralizer/native/reverb_api" reverb_api_build)

add_library(reverb_custom SHARED src/custom_reverb_plugin.cpp)
target_link_libraries(reverb_custom PRIVATE Auralizer::ReverbApi)
target_compile_definitions(reverb_custom PRIVATE AURALIZER_REVERB_PLUGIN_EXPORTS)
set_target_properties(reverb_custom PROPERTIES OUTPUT_NAME "reverb_custom")
```

### Squelette C++20 (`src/custom_reverb_plugin.cpp`)

```cpp
#include "auralizer/reverb_plugin_api.h"
#include <algorithm>
#include <cstring>
#include <new>

struct AuralizerReverbInstance
{
    uint32_t sample_rate = 48000;
    uint32_t active_mode = AURALIZER_REVERB_MODE_PARAMETRIC;
    float rt60_mid = 1.1f;
};

namespace {

void custom_get_capabilities(AuralizerReverbCapabilities* out)
{
    if (!out) return;
    out->api_version = AURALIZER_REVERB_API_VERSION;
    out->supports_gpu = 0u; // Mettre à 1u si détection CUDA / GPU réussie
    out->supports_raytracing = 0u;
    out->supports_ambisonics = 0u;
    out->supported_modes_mask = AURALIZER_REVERB_MODE_BIT_PARAMETRIC;
    out->plugin_id = "custom_reverb";
    out->plugin_name = "Mon Plugin Réverb Externe";
    out->plugin_version = "1.0.0";
}

int32_t custom_create(const AuralizerReverbConfig* cfg, AuralizerReverbHandle* out_handle)
{
    if (!cfg || !out_handle) return -1;
    auto* inst = new (std::nothrow) AuralizerReverbInstance();
    if (!inst) return -2;
    inst->sample_rate = cfg->sample_rate;
    *out_handle = inst;
    return 0;
}

void custom_destroy(AuralizerReverbHandle handle) { delete handle; }
void custom_reset(AuralizerReverbHandle) {}
int32_t custom_set_mode(AuralizerReverbHandle handle, uint32_t mode) { handle->active_mode = mode; return 0; }
int32_t custom_set_hrtf(AuralizerReverbHandle, const char*) { return 0; }
int32_t custom_set_geometry(AuralizerReverbHandle, const AuralizerReverbGeometry*) { return 0; }
void custom_update_listener(AuralizerReverbHandle, float, float, float, float, float, float, float, float, float) {}
void custom_update_centroid(AuralizerReverbHandle, float, float, float) {}
int32_t custom_flush(AuralizerReverbHandle) { return 0; }

int32_t custom_process(AuralizerReverbHandle, const float* input_mono, float* out_stereo, uint32_t frames)
{
    if (!input_mono || !out_stereo) return -1;
    for (uint32_t i = 0; i < frames; ++i)
    {
        out_stereo[i * 2u] = input_mono[i] * 0.25f;
        out_stereo[i * 2u + 1u] = input_mono[i] * 0.25f;
    }
    return 0;
}

void custom_get_stats(AuralizerReverbHandle handle, AuralizerReverbStats* stats)
{
    if (!handle || !stats) return;
    stats->cpu_usage_percent = 1.0f;
    stats->active_rays = 0u;
    stats->degraded_mode = 0u;
    stats->active_mode = handle->active_mode;
    stats->estimated_rt60_mid = handle->rt60_mid;
}

constexpr AuralizerReverbPluginV1 kVtable = {
    &custom_get_capabilities,
    &custom_create,
    &custom_destroy,
    &custom_reset,
    &custom_set_mode,
    &custom_set_hrtf,
    &custom_set_geometry,
    &custom_update_listener,
    &custom_update_centroid,
    &custom_flush,
    &custom_process,
    &custom_get_stats,
};

} // namespace

extern "C" {
const AuralizerReverbPluginV1* auralizer_reverb_get_plugin_v1(void)
{
    return &kVtable;
}
}
```

---

## 4. Déploiement à chaud (sans recompiler Auralizer)

1. Compilez votre DLL x64 :
   ```powershell
   cmake -S . -B build -A x64
   cmake --build build --config Release
   ```
2. Copiez `build/Release/reverb_custom.dll` dans le dossier `plugins/reverb/` situé à côté de `Auralizer.UI.exe` (ou dans `bin/x64/Auralizer.UI/release/plugins/reverb/`).
3. Lancez Auralizer puis ouvrez l'onglet **Audio & Réverbération** → cliquez sur **Rafraîchir** : votre plugin apparaît immédiatement dans la liste et peut être basculé à chaud pendant la lecture.

> **Cas d'un plugin GPU CUDA / OptiX** : exposez `supports_gpu = 1u`, vérifiez `cudaGetDeviceCount` / l'initialisation OptiX dans `create(...)`, et retournez un code non nul si aucun GPU compatible n'est détecté : `ReverbPluginManager` basculera automatiquement sur `reverb_steamaudio.dll` ou `reverb_fdn_light.dll` sans crasher.
