#ifndef AURALIZER_ENGINE_API_H
#define AURALIZER_ENGINE_API_H

#include "auralizer/reverb_plugin_api.h"
#include <stdint.h>

#ifdef __cplusplus
extern "C" {
#endif

#if defined(_WIN32)
#    if defined(AURALIZER_ENGINE_EXPORTS)
#        define AURALIZER_ENGINE_API __declspec(dllexport)
#    else
#        define AURALIZER_ENGINE_API __declspec(dllimport)
#    endif
#else
#    define AURALIZER_ENGINE_API __attribute__((visibility("default")))
#endif

typedef struct AuralizerEngineInstance* AuralizerEngineHandle;

typedef struct AuralizerEngineConfig
{
    uint32_t sample_rate;
    uint32_t frame_size;
} AuralizerEngineConfig;

typedef struct AuralizerAudioDeviceInfo
{
    uint32_t index;
    uint32_t is_default;
    char name[256];
} AuralizerAudioDeviceInfo;

typedef struct AuralizerEngineStats
{
    uint32_t active_voices;
    uint32_t playing_voices;
    uint64_t concert_frame_cursor;
    float dsp_load_percent;
} AuralizerEngineStats;

typedef struct AuralizerReverbPluginInfo
{
    uint32_t index;
    uint32_t supports_gpu;
    uint32_t supports_raytracing;
    uint32_t supports_ambisonics;
    uint32_t supported_modes_mask;
    char plugin_id[64];
    char plugin_name[128];
    char plugin_version[32];
} AuralizerReverbPluginInfo;

AURALIZER_ENGINE_API uint32_t auralizer_engine_get_api_version(void);
AURALIZER_ENGINE_API uint32_t auralizer_engine_get_reverb_abi_version(void);
AURALIZER_ENGINE_API const char* auralizer_engine_get_build_name(void);

AURALIZER_ENGINE_API int32_t auralizer_engine_create(
    const AuralizerEngineConfig* config,
    AuralizerEngineHandle* out_engine);
AURALIZER_ENGINE_API void auralizer_engine_destroy(AuralizerEngineHandle engine);

AURALIZER_ENGINE_API uint32_t auralizer_engine_get_device_count(AuralizerEngineHandle engine);
AURALIZER_ENGINE_API int32_t auralizer_engine_get_device_info(
    AuralizerEngineHandle engine,
    uint32_t index,
    AuralizerAudioDeviceInfo* out_info);

AURALIZER_ENGINE_API int32_t auralizer_engine_start_audio(
    AuralizerEngineHandle engine,
    int32_t device_index);
AURALIZER_ENGINE_API void auralizer_engine_stop_audio(AuralizerEngineHandle engine);

AURALIZER_ENGINE_API int32_t auralizer_engine_load_hrtf_sofa(
    AuralizerEngineHandle engine,
    const char* sofa_file_path_utf8);

AURALIZER_ENGINE_API int32_t auralizer_engine_set_listener_transform(
    AuralizerEngineHandle engine,
    float px,
    float py,
    float pz,
    float fx,
    float fy,
    float fz,
    float ux,
    float uy,
    float uz);

AURALIZER_ENGINE_API int32_t auralizer_engine_add_source_from_wav(
    AuralizerEngineHandle engine,
    uint32_t source_id,
    const char* wav_path_utf8,
    float px,
    float py,
    float pz);

AURALIZER_ENGINE_API int32_t auralizer_engine_add_source_from_pcm(
    AuralizerEngineHandle engine,
    uint32_t source_id,
    const float* mono_samples,
    uint64_t frame_count,
    uint32_t sample_rate,
    float px,
    float py,
    float pz);

AURALIZER_ENGINE_API int32_t auralizer_engine_remove_source(
    AuralizerEngineHandle engine,
    uint32_t source_id);

AURALIZER_ENGINE_API int32_t auralizer_engine_set_source_position(
    AuralizerEngineHandle engine,
    uint32_t source_id,
    float px,
    float py,
    float pz);

AURALIZER_ENGINE_API int32_t auralizer_engine_set_source_gain_db(
    AuralizerEngineHandle engine,
    uint32_t source_id,
    float gain_db);

AURALIZER_ENGINE_API int32_t auralizer_engine_set_source_playback(
    AuralizerEngineHandle engine,
    uint32_t source_id,
    uint32_t is_playing,
    uint32_t is_muted,
    uint32_t is_solo,
    uint32_t loop);

AURALIZER_ENGINE_API int32_t auralizer_engine_concert_play(AuralizerEngineHandle engine);
AURALIZER_ENGINE_API int32_t auralizer_engine_concert_pause(AuralizerEngineHandle engine);
AURALIZER_ENGINE_API int32_t auralizer_engine_concert_stop(AuralizerEngineHandle engine);
AURALIZER_ENGINE_API int32_t auralizer_engine_concert_seek(
    AuralizerEngineHandle engine,
    uint64_t frame_index);

AURALIZER_ENGINE_API uint32_t auralizer_engine_get_reverb_plugin_count(AuralizerEngineHandle engine);
AURALIZER_ENGINE_API int32_t auralizer_engine_get_reverb_plugin_info(
    AuralizerEngineHandle engine,
    uint32_t index,
    AuralizerReverbPluginInfo* out_info);
AURALIZER_ENGINE_API int32_t auralizer_engine_select_reverb_plugin(
    AuralizerEngineHandle engine,
    const char* plugin_id_utf8,
    uint32_t mode);
AURALIZER_ENGINE_API int32_t auralizer_engine_set_reverb_wet_mix(
    AuralizerEngineHandle engine,
    float wet_gain);
AURALIZER_ENGINE_API int32_t auralizer_engine_set_room_geometry(
    AuralizerEngineHandle engine,
    const AuralizerReverbGeometry* geometry);
AURALIZER_ENGINE_API int32_t auralizer_engine_flush_reverb_simulation(AuralizerEngineHandle engine);
AURALIZER_ENGINE_API int32_t auralizer_engine_get_reverb_stats(
    AuralizerEngineHandle engine,
    AuralizerReverbStats* out_stats);

AURALIZER_ENGINE_API int32_t auralizer_engine_render_offline(
    AuralizerEngineHandle engine,
    float* out_stereo_interleaved,
    uint32_t frame_count);

AURALIZER_ENGINE_API int32_t auralizer_engine_get_stats(
    AuralizerEngineHandle engine,
    AuralizerEngineStats* out_stats);

#ifdef __cplusplus
}
#endif

#endif // AURALIZER_ENGINE_API_H
