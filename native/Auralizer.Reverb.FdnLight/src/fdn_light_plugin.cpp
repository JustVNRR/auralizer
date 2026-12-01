#include "auralizer/reverb_plugin_api.h"

#include <cstdint>
#include <new>

struct AuralizerReverbInstance
{
    uint32_t sample_rate = 48000;
    uint32_t max_frame_size = 1024;
};

namespace {

void fdn_get_capabilities(AuralizerReverbCapabilities* out_capabilities)
{
    if (out_capabilities == nullptr)
    {
        return;
    }

    out_capabilities->api_version = AURALIZER_REVERB_API_VERSION;
    out_capabilities->supports_gpu = 0u;
    out_capabilities->supports_raytracing = 0u;
    out_capabilities->supports_ambisonics = 0u;
    out_capabilities->plugin_name = "FDN Light";
    out_capabilities->plugin_version = "0.1.0";
}

int32_t fdn_create(const AuralizerReverbConfig* config, AuralizerReverbHandle* out_handle)
{
    if (config == nullptr || out_handle == nullptr || config->sample_rate == 0u ||
        config->max_frame_size == 0u)
    {
        return -1;
    }

    auto* instance = new (std::nothrow) AuralizerReverbInstance();
    if (instance == nullptr)
    {
        return -2;
    }

    instance->sample_rate = config->sample_rate;
    instance->max_frame_size = config->max_frame_size;
    *out_handle = instance;
    return 0;
}

void fdn_destroy(AuralizerReverbHandle handle)
{
    delete handle;
}

void fdn_reset(AuralizerReverbHandle handle)
{
    (void)handle;
}

int32_t fdn_process_block(
    AuralizerReverbHandle handle,
    const float* input_mono,
    float* output_stereo_interleaved,
    uint32_t frame_count)
{
    if (handle == nullptr || input_mono == nullptr || output_stereo_interleaved == nullptr)
    {
        return -1;
    }

    for (uint32_t i = 0; i < frame_count; ++i)
    {
        const float sample = input_mono[i];
        output_stereo_interleaved[i * 2u] = sample;
        output_stereo_interleaved[i * 2u + 1u] = sample;
    }

    return 0;
}

constexpr AuralizerReverbPluginV1 kPluginV1 = {
    &fdn_get_capabilities,
    &fdn_create,
    &fdn_destroy,
    &fdn_reset,
    &fdn_process_block,
};

} // namespace

extern "C" {

const AuralizerReverbPluginV1* auralizer_reverb_get_plugin_v1(void)
{
    return &kPluginV1;
}

}
