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

typedef enum AuralizerReverbMode
{
    AURALIZER_REVERB_MODE_PARAMETRIC = 0,
    AURALIZER_REVERB_MODE_HYBRID = 1,
    AURALIZER_REVERB_MODE_CONVOLUTION = 2
} AuralizerReverbMode;

#define AURALIZER_REVERB_MODE_BIT_PARAMETRIC (1u << 0)
#define AURALIZER_REVERB_MODE_BIT_HYBRID (1u << 1)
#define AURALIZER_REVERB_MODE_BIT_CONVOLUTION (1u << 2)

typedef struct AuralizerReverbInstance* AuralizerReverbHandle;

typedef struct AuralizerReverbCapabilities
{
    uint32_t api_version;
    uint32_t supports_gpu;
    uint32_t supports_raytracing;
    uint32_t supports_ambisonics;
    uint32_t supported_modes_mask;
    const char* plugin_id;
    const char* plugin_name;
    const char* plugin_version;
} AuralizerReverbCapabilities;

typedef struct AuralizerReverbConfig
{
    uint32_t sample_rate;
    uint32_t max_frame_size;
    uint32_t ambisonic_order;
    uint32_t initial_mode;
} AuralizerReverbConfig;

typedef struct AuralizerReverbMaterial
{
    float absorption[3];
    float scattering;
    float transmission[3];
} AuralizerReverbMaterial;

typedef struct AuralizerReverbGeometry
{
    const float* vertices_xyz;
    uint32_t vertex_count;
    const int32_t* triangle_indices;
    const int32_t* triangle_material_indices;
    uint32_t triangle_count;
    const AuralizerReverbMaterial* materials;
    uint32_t material_count;
    float room_volume_m3;
    float room_surface_area_m2;
} AuralizerReverbGeometry;

typedef struct AuralizerReverbStats
{
    float cpu_usage_percent;
    uint32_t active_rays;
    uint32_t degraded_mode;
    uint32_t active_mode;
    float estimated_rt60_mid;
} AuralizerReverbStats;

typedef struct AuralizerReverbPluginV1
{
    void (*get_capabilities)(AuralizerReverbCapabilities* out_capabilities);
    int32_t (*create)(const AuralizerReverbConfig* config, AuralizerReverbHandle* out_handle);
    void (*destroy)(AuralizerReverbHandle handle);
    void (*reset)(AuralizerReverbHandle handle);
    int32_t (*set_mode)(AuralizerReverbHandle handle, uint32_t mode);
    int32_t (*set_hrtf_sofa)(AuralizerReverbHandle handle, const char* sofa_file_path_utf8);
    int32_t (*set_geometry)(AuralizerReverbHandle handle, const AuralizerReverbGeometry* geometry);
    void (*update_listener)(
        AuralizerReverbHandle handle,
        float px,
        float py,
        float pz,
        float fx,
        float fy,
        float fz,
        float ux,
        float uy,
        float uz);
    void (*update_source_centroid)(AuralizerReverbHandle handle, float px, float py, float pz);
    int32_t (*flush_simulation)(AuralizerReverbHandle handle);
    int32_t (*process_block)(
        AuralizerReverbHandle handle,
        const float* input_mono,
        float* output_stereo_interleaved,
        uint32_t frame_count);
    void (*get_stats)(AuralizerReverbHandle handle, AuralizerReverbStats* out_stats);
} AuralizerReverbPluginV1;

typedef const AuralizerReverbPluginV1* (*AuralizerReverbGetPluginV1Fn)(void);

AURALIZER_REVERB_EXPORT const AuralizerReverbPluginV1* auralizer_reverb_get_plugin_v1(void);

#ifdef __cplusplus
}
#endif

#endif // AURALIZER_REVERB_PLUGIN_API_H
