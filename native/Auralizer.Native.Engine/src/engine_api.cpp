#include "auralizer_engine_api.h"
#include "audio_engine.h"

#include <new>

struct AuralizerEngineInstance
{
    auralizer::AudioEngine impl;
};

extern "C" {

uint32_t auralizer_engine_get_api_version(void)
{
    return 1u;
}

uint32_t auralizer_engine_get_reverb_abi_version(void)
{
    return AURALIZER_REVERB_API_VERSION;
}

const char* auralizer_engine_get_build_name(void)
{
    return "AuralizerEngine";
}

int32_t auralizer_engine_create(
    const AuralizerEngineConfig* config,
    AuralizerEngineHandle* out_engine)
{
    if (out_engine == nullptr)
    {
        return -1;
    }

    auto* instance = new (std::nothrow) AuralizerEngineInstance();
    if (instance == nullptr)
    {
        return -2;
    }

    const uint32_t sr = config != nullptr ? config->sample_rate : 48000u;
    const uint32_t fs = config != nullptr ? config->frame_size : 512u;
    const int32_t status = instance->impl.initialize(sr, fs);
    if (status != 0)
    {
        delete instance;
        return status;
    }

    *out_engine = instance;
    return 0;
}

void auralizer_engine_destroy(AuralizerEngineHandle engine)
{
    delete engine;
}

uint32_t auralizer_engine_get_device_count(AuralizerEngineHandle engine)
{
    return engine != nullptr ? engine->impl.get_device_count() : 0u;
}

int32_t auralizer_engine_get_device_info(
    AuralizerEngineHandle engine,
    uint32_t index,
    AuralizerAudioDeviceInfo* out_info)
{
    if (engine == nullptr)
    {
        return -1;
    }
    return engine->impl.get_device_info(index, out_info);
}

int32_t auralizer_engine_start_audio(AuralizerEngineHandle engine, int32_t device_index)
{
    if (engine == nullptr)
    {
        return -1;
    }
    return engine->impl.start_audio(device_index);
}

void auralizer_engine_stop_audio(AuralizerEngineHandle engine)
{
    if (engine != nullptr)
    {
        engine->impl.stop_audio();
    }
}

int32_t auralizer_engine_load_hrtf_sofa(
    AuralizerEngineHandle engine,
    const char* sofa_file_path_utf8)
{
    if (engine == nullptr)
    {
        return -1;
    }
    return engine->impl.load_hrtf_sofa(sofa_file_path_utf8);
}

int32_t auralizer_engine_set_listener_transform(
    AuralizerEngineHandle engine,
    float px,
    float py,
    float pz,
    float fx,
    float fy,
    float fz,
    float ux,
    float uy,
    float uz)
{
    if (engine == nullptr)
    {
        return -1;
    }
    return engine->impl.set_listener_transform(px, py, pz, fx, fy, fz, ux, uy, uz);
}

int32_t auralizer_engine_add_source_from_wav(
    AuralizerEngineHandle engine,
    uint32_t source_id,
    const char* wav_path_utf8,
    float px,
    float py,
    float pz)
{
    if (engine == nullptr)
    {
        return -1;
    }
    return engine->impl.add_source_from_wav(source_id, wav_path_utf8, px, py, pz);
}

int32_t auralizer_engine_add_source_from_pcm(
    AuralizerEngineHandle engine,
    uint32_t source_id,
    const float* mono_samples,
    uint64_t frame_count,
    uint32_t sample_rate,
    float px,
    float py,
    float pz)
{
    if (engine == nullptr)
    {
        return -1;
    }
    return engine->impl.add_source_from_pcm(
        source_id, mono_samples, frame_count, sample_rate, px, py, pz);
}

int32_t auralizer_engine_remove_source(AuralizerEngineHandle engine, uint32_t source_id)
{
    if (engine == nullptr)
    {
        return -1;
    }
    return engine->impl.remove_source(source_id);
}

int32_t auralizer_engine_set_source_position(
    AuralizerEngineHandle engine,
    uint32_t source_id,
    float px,
    float py,
    float pz)
{
    if (engine == nullptr)
    {
        return -1;
    }
    return engine->impl.set_source_position(source_id, px, py, pz);
}

int32_t auralizer_engine_set_source_gain_db(
    AuralizerEngineHandle engine,
    uint32_t source_id,
    float gain_db)
{
    if (engine == nullptr)
    {
        return -1;
    }
    return engine->impl.set_source_gain_db(source_id, gain_db);
}

int32_t auralizer_engine_set_source_playback(
    AuralizerEngineHandle engine,
    uint32_t source_id,
    uint32_t is_playing,
    uint32_t is_muted,
    uint32_t is_solo,
    uint32_t loop)
{
    if (engine == nullptr)
    {
        return -1;
    }
    return engine->impl.set_source_playback(source_id, is_playing, is_muted, is_solo, loop);
}

int32_t auralizer_engine_concert_play(AuralizerEngineHandle engine)
{
    return engine != nullptr ? engine->impl.concert_play() : -1;
}

int32_t auralizer_engine_concert_pause(AuralizerEngineHandle engine)
{
    return engine != nullptr ? engine->impl.concert_pause() : -1;
}

int32_t auralizer_engine_concert_stop(AuralizerEngineHandle engine)
{
    return engine != nullptr ? engine->impl.concert_stop() : -1;
}

int32_t auralizer_engine_concert_seek(AuralizerEngineHandle engine, uint64_t frame_index)
{
    return engine != nullptr ? engine->impl.concert_seek(frame_index) : -1;
}

uint32_t auralizer_engine_get_reverb_plugin_count(AuralizerEngineHandle engine)
{
    return engine != nullptr ? engine->impl.get_reverb_plugin_count() : 0u;
}

int32_t auralizer_engine_get_reverb_plugin_info(
    AuralizerEngineHandle engine,
    uint32_t index,
    AuralizerReverbPluginInfo* out_info)
{
    if (engine == nullptr)
    {
        return -1;
    }
    return engine->impl.get_reverb_plugin_info(index, out_info);
}

int32_t auralizer_engine_select_reverb_plugin(
    AuralizerEngineHandle engine,
    const char* plugin_id_utf8,
    uint32_t mode)
{
    if (engine == nullptr)
    {
        return -1;
    }
    return engine->impl.select_reverb_plugin(plugin_id_utf8, mode);
}

int32_t auralizer_engine_set_reverb_wet_mix(AuralizerEngineHandle engine, float wet_gain)
{
    if (engine == nullptr)
    {
        return -1;
    }
    return engine->impl.set_reverb_wet_mix(wet_gain);
}

int32_t auralizer_engine_set_room_geometry(
    AuralizerEngineHandle engine,
    const AuralizerReverbGeometry* geometry)
{
    if (engine == nullptr)
    {
        return -1;
    }
    return engine->impl.set_room_geometry(geometry);
}

int32_t auralizer_engine_flush_reverb_simulation(AuralizerEngineHandle engine)
{
    if (engine == nullptr)
    {
        return -1;
    }
    return engine->impl.flush_reverb_simulation();
}

int32_t auralizer_engine_get_reverb_stats(
    AuralizerEngineHandle engine,
    AuralizerReverbStats* out_stats)
{
    if (engine == nullptr)
    {
        return -1;
    }
    return engine->impl.get_reverb_stats(out_stats);
}

int32_t auralizer_engine_render_offline(
    AuralizerEngineHandle engine,
    float* out_stereo_interleaved,
    uint32_t frame_count)
{
    if (engine == nullptr)
    {
        return -1;
    }
    return engine->impl.render_offline(out_stereo_interleaved, frame_count);
}

int32_t auralizer_engine_get_stats(
    AuralizerEngineHandle engine,
    AuralizerEngineStats* out_stats)
{
    if (engine == nullptr)
    {
        return -1;
    }
    engine->impl.get_stats(out_stats);
    return 0;
}

}
