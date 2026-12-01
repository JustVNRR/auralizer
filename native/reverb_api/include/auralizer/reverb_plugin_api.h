#ifndef AURALIZER_REVERB_PLUGIN_API_H
#define AURALIZER_REVERB_PLUGIN_API_H

#include <stdint.h>

#ifdef __cplusplus
extern "C" {
#endif

#define AURALIZER_REVERB_API_VERSION 1u

#if defined(_WIN32)
#    if defined(AURALIZER_REVERB_PLUGIN_EXPORTS)
#        define AURALIZER_REVERB_EXPORT __declspec(dllexport)
#    else
#        define AURALIZER_REVERB_EXPORT __declspec(dllimport)
#    endif
#else
#    define AURALIZER_REVERB_EXPORT __attribute__((visibility("default")))
#endif

typedef struct AuralizerReverbInstance* AuralizerReverbHandle;

typedef struct AuralizerReverbCapabilities
{
    uint32_t api_version;
    uint32_t supports_gpu;
    uint32_t supports_raytracing;
    uint32_t supports_ambisonics;
    const char* plugin_name;
    const char* plugin_version;
} AuralizerReverbCapabilities;

typedef struct AuralizerReverbConfig
{
    uint32_t sample_rate;
    uint32_t max_frame_size;
    uint32_t ambisonic_order;
} AuralizerReverbConfig;

typedef struct AuralizerReverbPluginV1
{
    void (*get_capabilities)(AuralizerReverbCapabilities* out_capabilities);
    int32_t (*create)(const AuralizerReverbConfig* config, AuralizerReverbHandle* out_handle);
    void (*destroy)(AuralizerReverbHandle handle);
    void (*reset)(AuralizerReverbHandle handle);
    int32_t (*process_block)(
        AuralizerReverbHandle handle,
        const float* input_mono,
        float* output_stereo_interleaved,
        uint32_t frame_count);
} AuralizerReverbPluginV1;

typedef const AuralizerReverbPluginV1* (*AuralizerReverbGetPluginV1Fn)(void);

AURALIZER_REVERB_EXPORT const AuralizerReverbPluginV1* auralizer_reverb_get_plugin_v1(void);

#ifdef __cplusplus
}
#endif

#endif // AURALIZER_REVERB_PLUGIN_API_H
