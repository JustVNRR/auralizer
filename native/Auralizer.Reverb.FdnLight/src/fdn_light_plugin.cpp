#include "auralizer/reverb_plugin_api.h"

#include <algorithm>
#include <array>
#include <atomic>
#include <chrono>
#include <cmath>
#include <cstdint>
#include <new>
#include <vector>

namespace {

constexpr std::size_t kFdnChannels = 8;
constexpr std::array<float, kFdnChannels> kBaseDelaysMs = {
    23.1f, 29.7f, 37.3f, 43.9f, 53.1f, 61.7f, 71.3f, 83.7f
};

float compute_eyring_rt60(float volume_m3, float area_m2, float alpha) noexcept
{
    const float v = std::max(10.0f, volume_m3);
    const float s = std::max(10.0f, area_m2);
    const float a = std::clamp(alpha, 0.01f, 0.99f);
    const float denom = -s * std::log(1.0f - a);
    if (denom <= 1e-4f)
    {
        return 1.5f;
    }

    return std::clamp((0.161f * v) / denom, 0.12f, 6.0f);
}

} // namespace

struct AuralizerReverbInstance
{
    uint32_t sample_rate = 48000;
    uint32_t max_frame_size = 512;

    std::array<std::vector<float>, kFdnChannels> delay_lines;
    std::array<std::size_t, kFdnChannels> delay_lengths{};
    std::array<std::size_t, kFdnChannels> write_indices{};
    std::array<float, kFdnChannels> lp_states{};

    std::atomic<float> target_rt60_low{ 0.9f };
    std::atomic<float> target_rt60_mid{ 0.75f };
    std::atomic<float> target_rt60_high{ 0.55f };
    std::atomic<float> target_delay_scale{ 1.0f };
    std::atomic<float> cpu_load_percent{ 0.0f };

    float active_rt60_mid = 0.75f;
    float active_damping = 0.35f;
    float active_delay_scale = 1.0f;
    bool has_processed_audio = false;
};

namespace {

void configure_delay_buffers(AuralizerReverbInstance* instance)
{
    // Allocate max 4x base delay so room-size scaling never reallocates in the audio thread.
    const float sr = static_cast<float>(instance->sample_rate);
    for (std::size_t ch = 0; ch < kFdnChannels; ++ch)
    {
        const std::size_t maxLen = static_cast<std::size_t>(std::ceil((kBaseDelaysMs[ch] * 3.0f * sr) / 1000.0f)) + 16u;
        instance->delay_lines[ch].assign(maxLen, 0.0f);
        instance->delay_lengths[ch] = std::clamp<std::size_t>(
            static_cast<std::size_t>((kBaseDelaysMs[ch] * sr) / 1000.0f),
            32u,
            maxLen - 1u);
        instance->write_indices[ch] = 0;
        instance->lp_states[ch] = 0.0f;
    }
}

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
    out_capabilities->supported_modes_mask = AURALIZER_REVERB_MODE_BIT_PARAMETRIC;
    out_capabilities->plugin_id = "fdn_light";
    out_capabilities->plugin_name = "FDN Light (Sabine/Eyring)";
    out_capabilities->plugin_version = "0.3.0";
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
    configure_delay_buffers(instance);

    *out_handle = instance;
    return 0;
}

void fdn_destroy(AuralizerReverbHandle handle)
{
    delete handle;
}

void fdn_reset(AuralizerReverbHandle handle)
{
    if (handle == nullptr)
    {
        return;
    }

    for (std::size_t ch = 0; ch < kFdnChannels; ++ch)
    {
        std::fill(handle->delay_lines[ch].begin(), handle->delay_lines[ch].end(), 0.0f);
        handle->write_indices[ch] = 0;
        handle->lp_states[ch] = 0.0f;
    }
    handle->has_processed_audio = false;
}

int32_t fdn_set_mode(AuralizerReverbHandle handle, uint32_t mode)
{
    if (handle == nullptr)
    {
        return -1;
    }
    return mode == AURALIZER_REVERB_MODE_PARAMETRIC ? 0 : -2;
}

int32_t fdn_set_hrtf_sofa(AuralizerReverbHandle handle, const char* sofa_file_path_utf8)
{
    (void)handle;
    (void)sofa_file_path_utf8;
    return 0;
}

int32_t fdn_set_geometry(AuralizerReverbHandle handle, const AuralizerReverbGeometry* geometry)
{
    if (handle == nullptr || geometry == nullptr)
    {
        return -1;
    }

    double weightedAlpha[3] = { 0.0, 0.0, 0.0 };
    double totalArea = 0.0;

    if (geometry->vertices_xyz != nullptr && geometry->triangle_indices != nullptr &&
        geometry->materials != nullptr && geometry->triangle_count > 0 && geometry->material_count > 0)
    {
        for (uint32_t t = 0; t < geometry->triangle_count; ++t)
        {
            const int32_t i0 = geometry->triangle_indices[t * 3u];
            const int32_t i1 = geometry->triangle_indices[t * 3u + 1u];
            const int32_t i2 = geometry->triangle_indices[t * 3u + 2u];
            if (i0 < 0 || i1 < 0 || i2 < 0 ||
                static_cast<uint32_t>(i0) >= geometry->vertex_count ||
                static_cast<uint32_t>(i1) >= geometry->vertex_count ||
                static_cast<uint32_t>(i2) >= geometry->vertex_count)
            {
                continue;
            }

            const float* v0 = &geometry->vertices_xyz[i0 * 3];
            const float* v1 = &geometry->vertices_xyz[i1 * 3];
            const float* v2 = &geometry->vertices_xyz[i2 * 3];

            const float ux = v1[0] - v0[0];
            const float uy = v1[1] - v0[1];
            const float uz = v1[2] - v0[2];
            const float vx = v2[0] - v0[0];
            const float vy = v2[1] - v0[1];
            const float vz = v2[2] - v0[2];

            const float cx = (uy * vz) - (uz * vy);
            const float cy = (uz * vx) - (ux * vz);
            const float cz = (ux * vy) - (uy * vx);
            const double area = 0.5 * std::sqrt((cx * cx) + (cy * cy) + (cz * cz));

            int32_t matIdx = geometry->triangle_material_indices != nullptr
                ? geometry->triangle_material_indices[t]
                : 0;
            if (matIdx < 0 || static_cast<uint32_t>(matIdx) >= geometry->material_count)
            {
                matIdx = 0;
            }

            const auto& mat = geometry->materials[matIdx];
            weightedAlpha[0] += area * std::clamp(mat.absorption[0], 0.01f, 0.99f);
            weightedAlpha[1] += area * std::clamp(mat.absorption[1], 0.01f, 0.99f);
            weightedAlpha[2] += area * std::clamp(mat.absorption[2], 0.01f, 0.99f);
            totalArea += area;
        }
    }

    const float surfaceArea = totalArea > 1.0 ? static_cast<float>(totalArea) : std::max(10.0f, geometry->room_surface_area_m2);
    const float volume = std::max(10.0f, geometry->room_volume_m3);

    float alphaLow = 0.15f;
    float alphaMid = 0.20f;
    float alphaHigh = 0.28f;
    if (totalArea > 1.0)
    {
        alphaLow = static_cast<float>(weightedAlpha[0] / totalArea);
        alphaMid = static_cast<float>(weightedAlpha[1] / totalArea);
        alphaHigh = static_cast<float>(weightedAlpha[2] / totalArea);
    }

    const float rt60Low = compute_eyring_rt60(volume, surfaceArea, alphaLow);
    const float rt60Mid = compute_eyring_rt60(volume, surfaceArea, alphaMid);
    const float rt60High = compute_eyring_rt60(volume, surfaceArea, alphaHigh);

    // Mean free path 4V/S relative to a medium 1000 m^3 / 600 m^2 room (~6.67 m).
    const float mfp = (4.0f * volume) / surfaceArea;
    const float scale = std::clamp(mfp / 6.67f, 0.4f, 2.5f);

    handle->target_rt60_low.store(rt60Low, std::memory_order_relaxed);
    handle->target_rt60_mid.store(rt60Mid, std::memory_order_relaxed);
    handle->target_rt60_high.store(rt60High, std::memory_order_relaxed);
    handle->target_delay_scale.store(scale, std::memory_order_relaxed);
    return 0;
}

void fdn_update_listener(
    AuralizerReverbHandle handle,
    float px, float py, float pz,
    float fx, float fy, float fz,
    float ux, float uy, float uz)
{
    (void)handle;
    (void)px; (void)py; (void)pz;
    (void)fx; (void)fy; (void)fz;
    (void)ux; (void)uy; (void)uz;
}

void fdn_update_source_centroid(AuralizerReverbHandle handle, float px, float py, float pz)
{
    (void)handle;
    (void)px; (void)py; (void)pz;
}

int32_t fdn_flush_simulation(AuralizerReverbHandle handle)
{
    return handle != nullptr ? 0 : -1;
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

    const auto tStart = std::chrono::steady_clock::now();

    const float targetMid = handle->target_rt60_mid.load(std::memory_order_relaxed);
    const float targetHigh = handle->target_rt60_high.load(std::memory_order_relaxed);
    const float targetScale = handle->target_delay_scale.load(std::memory_order_relaxed);

    const float hfRatio = std::clamp(targetHigh / std::max(0.1f, targetMid), 0.2f, 1.0f);
    const float targetDamping = std::clamp(1.0f - hfRatio, 0.05f, 0.75f);

    if (!handle->has_processed_audio)
    {
        handle->active_rt60_mid = targetMid;
        handle->active_damping = targetDamping;
        handle->has_processed_audio = true;
    }
    else
    {
        handle->active_rt60_mid += (targetMid - handle->active_rt60_mid) * 0.5f;
        handle->active_damping += (targetDamping - handle->active_damping) * 0.5f;
    }

    if (std::abs(targetScale - handle->active_delay_scale) > 0.05f)
    {
        handle->active_delay_scale = targetScale;
        const float sr = static_cast<float>(handle->sample_rate);
        for (std::size_t ch = 0; ch < kFdnChannels; ++ch)
        {
            const std::size_t maxLen = handle->delay_lines[ch].size() - 1u;
            handle->delay_lengths[ch] = std::clamp<std::size_t>(
                static_cast<std::size_t>((kBaseDelaysMs[ch] * handle->active_delay_scale * sr) / 1000.0f),
                32u,
                maxLen);
        }
    }

    std::array<float, kFdnChannels> loopGains{};
    const float sr = static_cast<float>(handle->sample_rate);
    for (std::size_t ch = 0; ch < kFdnChannels; ++ch)
    {
        const float delaySec = static_cast<float>(handle->delay_lengths[ch]) / sr;
        loopGains[ch] = std::pow(10.0f, (-3.0f * delaySec) / std::max(0.12f, handle->active_rt60_mid));
    }

    const float damp = handle->active_damping;
    const float oneMinusDamp = 1.0f - damp;
    constexpr float inputScale = 1.0f / 2.8284271f; // 1 / sqrt(8)
    constexpr float matrixScale = 2.0f / static_cast<float>(kFdnChannels);

    for (uint32_t i = 0; i < frame_count; ++i)
    {
        const float inSample = std::isfinite(input_mono[i]) ? input_mono[i] : 0.0f;

        std::array<float, kFdnChannels> taps{};
        float sumTaps = 0.0f;

        for (std::size_t ch = 0; ch < kFdnChannels; ++ch)
        {
            auto& line = handle->delay_lines[ch];
            const std::size_t len = handle->delay_lengths[ch];
            const std::size_t writeIdx = handle->write_indices[ch];
            const std::size_t readIdx = (writeIdx + line.size() - len) % line.size();

            const float rawTap = line[readIdx];
            handle->lp_states[ch] = (rawTap * oneMinusDamp) + (handle->lp_states[ch] * damp);
            const float filtered = handle->lp_states[ch] * loopGains[ch];
            taps[ch] = filtered;
            sumTaps += filtered;
        }

        const float householderTerm = sumTaps * matrixScale;
        float outLeft = 0.0f;
        float outRight = 0.0f;

        for (std::size_t ch = 0; ch < kFdnChannels; ++ch)
        {
            const float feedback = householderTerm - taps[ch];
            const float injected = (inSample * inputScale) + feedback;

            auto& line = handle->delay_lines[ch];
            const std::size_t writeIdx = handle->write_indices[ch];
            line[writeIdx] = std::isfinite(injected) ? injected : 0.0f;
            handle->write_indices[ch] = (writeIdx + 1u) % line.size();

            if ((ch % 2u) == 0u)
            {
                outLeft += taps[ch];
                outRight += taps[ch] * 0.25f;
            }
            else
            {
                outRight += taps[ch];
                outLeft += taps[ch] * 0.25f;
            }
        }

        output_stereo_interleaved[i * 2u] = std::clamp(outLeft * 0.35f, -1.0f, 1.0f);
        output_stereo_interleaved[i * 2u + 1u] = std::clamp(outRight * 0.35f, -1.0f, 1.0f);
    }

    const auto tEnd = std::chrono::steady_clock::now();
    const double elapsedUs = std::chrono::duration<double, std::micro>(tEnd - tStart).count();
    const double budgetUs = (static_cast<double>(frame_count) / static_cast<double>(handle->sample_rate)) * 1'000'000.0;
    handle->cpu_load_percent.store(
        budgetUs > 0.0 ? static_cast<float>((elapsedUs / budgetUs) * 100.0) : 0.0f,
        std::memory_order_relaxed);

    return 0;
}

void fdn_get_stats(AuralizerReverbHandle handle, AuralizerReverbStats* out_stats)
{
    if (handle == nullptr || out_stats == nullptr)
    {
        return;
    }

    out_stats->cpu_usage_percent = handle->cpu_load_percent.load(std::memory_order_relaxed);
    out_stats->active_rays = 0u;
    out_stats->degraded_mode = 0u;
    out_stats->active_mode = AURALIZER_REVERB_MODE_PARAMETRIC;
    out_stats->estimated_rt60_mid = handle->target_rt60_mid.load(std::memory_order_relaxed);
}

constexpr AuralizerReverbPluginV1 kPluginV1 = {
    &fdn_get_capabilities,
    &fdn_create,
    &fdn_destroy,
    &fdn_reset,
    &fdn_set_mode,
    &fdn_set_hrtf_sofa,
    &fdn_set_geometry,
    &fdn_update_listener,
    &fdn_update_source_centroid,
    &fdn_flush_simulation,
    &fdn_process_block,
    &fdn_get_stats,
};

} // namespace

extern "C" {

const AuralizerReverbPluginV1* auralizer_reverb_get_plugin_v1(void)
{
    return &kPluginV1;
}

}
