#include "auralizer/reverb_plugin_api.h"

#ifdef _MSC_VER
#    pragma warning(push, 0)
#endif
#include "phonon.h"
#ifdef _MSC_VER
#    pragma warning(pop)
#endif

#ifndef WIN32_LEAN_AND_MEAN
#    define WIN32_LEAN_AND_MEAN
#endif
#ifndef NOMINMAX
#    define NOMINMAX
#endif
#include <Windows.h>

#include <algorithm>
#include <array>
#include <atomic>
#include <chrono>
#include <cmath>
#include <condition_variable>
#include <cstdint>
#include <cstring>
#include <filesystem>
#include <mutex>
#include <new>
#include <thread>
#include <vector>

namespace {

constexpr int32_t kMaxAmbisonicOrder = 1;
constexpr int32_t kAmbisonicChannels = 4; // (order + 1)^2 for order 1
constexpr float kMaxReverbDurationSec = 3.0f;
constexpr int32_t kDefaultRays = 2048;
constexpr int32_t kParametricRays = 1024;
constexpr int32_t kMinRays = 512;
constexpr int32_t kDefaultBounces = 12;
constexpr int32_t kMinInteractiveSimIntervalMs = 45;
constexpr double kAdaptiveSimHighMs = 45.0;
constexpr double kAdaptiveSimLowMs = 20.0;

std::wstring utf8_to_wide(const char* utf8)
{
    if (utf8 == nullptr || utf8[0] == '\0')
    {
        return {};
    }

    const int needed = MultiByteToWideChar(CP_UTF8, 0, utf8, -1, nullptr, 0);
    if (needed <= 1)
    {
        return {};
    }

    std::wstring result(static_cast<std::size_t>(needed - 1), L'\0');
    MultiByteToWideChar(CP_UTF8, 0, utf8, -1, result.data(), needed);
    return result;
}

IPLVector3 normalize_vec(IPLVector3 v, IPLVector3 fallback) noexcept
{
    const float lenSq = (v.x * v.x) + (v.y * v.y) + (v.z * v.z);
    if (!std::isfinite(lenSq) || lenSq <= 1e-12f)
    {
        return fallback;
    }

    const float invLen = 1.0f / std::sqrt(lenSq);
    return IPLVector3{ v.x * invLen, v.y * invLen, v.z * invLen };
}

IPLVector3 cross_vec(IPLVector3 a, IPLVector3 b) noexcept
{
    return IPLVector3{
        (a.y * b.z) - (a.z * b.y),
        (a.z * b.x) - (a.x * b.z),
        (a.x * b.y) - (a.y * b.x)
    };
}

IPLCoordinateSpace3 build_coordinate_space(
    IPLVector3 origin,
    IPLVector3 ahead_in,
    IPLVector3 up_in) noexcept
{
    const IPLVector3 ahead = normalize_vec(ahead_in, IPLVector3{ 0.0f, 0.0f, -1.0f });
    IPLVector3 right = normalize_vec(cross_vec(ahead, up_in), IPLVector3{ 1.0f, 0.0f, 0.0f });
    const IPLVector3 up = normalize_vec(cross_vec(right, ahead), IPLVector3{ 0.0f, 1.0f, 0.0f });
    right = normalize_vec(cross_vec(ahead, up), IPLVector3{ 1.0f, 0.0f, 0.0f });

    return IPLCoordinateSpace3{ right, up, ahead, origin };
}

IPLReflectionEffectType to_ipl_reflection_type(uint32_t mode) noexcept
{
    switch (mode)
    {
        case AURALIZER_REVERB_MODE_PARAMETRIC:
            return IPL_REFLECTIONEFFECTTYPE_PARAMETRIC;
        case AURALIZER_REVERB_MODE_CONVOLUTION:
            return IPL_REFLECTIONEFFECTTYPE_CONVOLUTION;
        case AURALIZER_REVERB_MODE_HYBRID:
        default:
            return IPL_REFLECTIONEFFECTTYPE_HYBRID;
    }
}

} // namespace

struct AuralizerReverbInstance
{
    uint32_t sample_rate = 48000;
    uint32_t frame_size = 512;
    uint32_t active_mode = AURALIZER_REVERB_MODE_HYBRID;
    bool using_embree = false;

    IPLContext context = nullptr;
    IPLAudioSettings audio_settings{};
    IPLEmbreeDevice embree_device = nullptr;
    IPLHRTF hrtf = nullptr;
    IPLAmbisonicsDecodeEffect ambisonics_decode = nullptr;

    IPLScene scene = nullptr;
    IPLStaticMesh static_mesh = nullptr;
    IPLSimulator simulator = nullptr;
    IPLSource sim_source = nullptr;
    IPLReflectionEffect reflection_effect = nullptr;
    IPLReflectionEffectParams reflection_params{};
    bool has_valid_simulation = false;

    std::vector<float> in_scratch;
    std::array<std::vector<float>, kAmbisonicChannels> ambi_channels;
    std::vector<float> out_left;
    std::vector<float> out_right;
    std::vector<float> prev_out_left;
    std::vector<float> prev_out_right;
    bool crossfade_next_block = false;

    std::mutex audio_mutex;
    std::mutex sim_state_mutex;
    std::condition_variable sim_cv;
    std::thread sim_thread;
    bool stop_requested = false;
    bool sim_dirty = false;
    bool flush_requested = false;
    bool sim_in_progress = false;
    uint64_t sim_generation = 0;
    uint64_t completed_generation = 0;
    std::condition_variable sim_done_cv;

    IPLVector3 listener_pos{ 0.0f, 1.7f, 0.0f };
    IPLVector3 listener_ahead{ 0.0f, 0.0f, -1.0f };
    IPLVector3 listener_up{ 0.0f, 1.0f, 0.0f };
    IPLVector3 source_pos{ 0.0f, 1.5f, -2.0f };
    bool has_source_pos = false;

    // Lock-free mirror of listener basis read on the real-time audio callback thread.
    std::atomic<float> rt_listener_pos_x{ 0.0f };
    std::atomic<float> rt_listener_pos_y{ 1.7f };
    std::atomic<float> rt_listener_pos_z{ 0.0f };
    std::atomic<float> rt_listener_ahead_x{ 0.0f };
    std::atomic<float> rt_listener_ahead_y{ 0.0f };
    std::atomic<float> rt_listener_ahead_z{ -1.0f };
    std::atomic<float> rt_listener_up_x{ 0.0f };
    std::atomic<float> rt_listener_up_y{ 1.0f };
    std::atomic<float> rt_listener_up_z{ 0.0f };

    std::atomic<float> cpu_load_percent{ 0.0f };
    std::atomic<int32_t> adaptive_ray_budget{ kDefaultRays };
    std::atomic<bool> budget_degraded{ false };
    std::atomic<uint32_t> active_rays{ 0 };
    std::atomic<float> estimated_rt60_mid{ 0.0f };
    float fallback_rt60_mid = 0.0f;
};

namespace {

void release_simulation_objects(AuralizerReverbInstance* inst)
{
    if (inst->reflection_effect != nullptr)
    {
        iplReflectionEffectRelease(&inst->reflection_effect);
        inst->reflection_effect = nullptr;
    }
    if (inst->sim_source != nullptr)
    {
        if (inst->simulator != nullptr)
        {
            iplSourceRemove(inst->sim_source, inst->simulator);
            iplSimulatorCommit(inst->simulator);
        }
        iplSourceRelease(&inst->sim_source);
        inst->sim_source = nullptr;
    }
    if (inst->simulator != nullptr)
    {
        iplSimulatorRelease(&inst->simulator);
        inst->simulator = nullptr;
    }
    if (inst->static_mesh != nullptr)
    {
        if (inst->scene != nullptr)
        {
            iplStaticMeshRemove(inst->static_mesh, inst->scene);
            iplSceneCommit(inst->scene);
        }
        iplStaticMeshRelease(&inst->static_mesh);
        inst->static_mesh = nullptr;
    }
    if (inst->scene != nullptr)
    {
        iplSceneRelease(&inst->scene);
        inst->scene = nullptr;
    }

    inst->reflection_params = IPLReflectionEffectParams{};
    inst->has_valid_simulation = false;
}

int32_t rebuild_simulator_for_current_mode(AuralizerReverbInstance* inst)
{
    if (inst->scene == nullptr)
    {
        return 0;
    }

    if (inst->reflection_effect != nullptr)
    {
        iplReflectionEffectRelease(&inst->reflection_effect);
        inst->reflection_effect = nullptr;
    }
    if (inst->sim_source != nullptr)
    {
        if (inst->simulator != nullptr)
        {
            iplSourceRemove(inst->sim_source, inst->simulator);
            iplSimulatorCommit(inst->simulator);
        }
        iplSourceRelease(&inst->sim_source);
        inst->sim_source = nullptr;
    }
    if (inst->simulator != nullptr)
    {
        iplSimulatorRelease(&inst->simulator);
        inst->simulator = nullptr;
    }

    const IPLReflectionEffectType reflType = to_ipl_reflection_type(inst->active_mode);
    const int32_t numChannels = (reflType == IPL_REFLECTIONEFFECTTYPE_PARAMETRIC) ? 1 : kAmbisonicChannels;
    const int32_t irSize = static_cast<int32_t>(std::ceil(kMaxReverbDurationSec * static_cast<float>(inst->sample_rate)));
    const int32_t numRays = (reflType == IPL_REFLECTIONEFFECTTYPE_PARAMETRIC) ? kParametricRays : kDefaultRays;

    const unsigned int hwThreads = std::thread::hardware_concurrency();
    const int32_t simThreads = std::clamp<int32_t>(static_cast<int32_t>(hwThreads / 4u), 2, 4);

    IPLSimulationSettings simSettings{};
    simSettings.flags = IPL_SIMULATIONFLAGS_REFLECTIONS;
    simSettings.sceneType = inst->using_embree ? IPL_SCENETYPE_EMBREE : IPL_SCENETYPE_DEFAULT;
    simSettings.reflectionType = reflType;
    simSettings.maxNumOcclusionSamples = 1;
    simSettings.maxNumRays = numRays;
    simSettings.numDiffuseSamples = 32;
    simSettings.maxDuration = kMaxReverbDurationSec;
    simSettings.maxOrder = kMaxAmbisonicOrder;
    simSettings.maxNumSources = 1;
    simSettings.numThreads = simThreads;
    simSettings.rayBatchSize = 1;
    simSettings.numVisSamples = 0;
    simSettings.samplingRate = static_cast<IPLint32>(inst->sample_rate);
    simSettings.frameSize = static_cast<IPLint32>(inst->frame_size);

    inst->adaptive_ray_budget.store(numRays, std::memory_order_relaxed);
    inst->budget_degraded.store(false, std::memory_order_relaxed);

    if (iplSimulatorCreate(inst->context, &simSettings, &inst->simulator) != IPL_STATUS_SUCCESS)
    {
        return -1;
    }

    iplSimulatorSetScene(inst->simulator, inst->scene);
    iplSimulatorCommit(inst->simulator);

    IPLSourceSettings sourceSettings{};
    sourceSettings.flags = IPL_SIMULATIONFLAGS_REFLECTIONS;
    if (iplSourceCreate(inst->simulator, &sourceSettings, &inst->sim_source) != IPL_STATUS_SUCCESS)
    {
        return -2;
    }

    iplSourceAdd(inst->sim_source, inst->simulator);
    iplSimulatorCommit(inst->simulator);

    IPLReflectionEffectSettings reflSettings{};
    reflSettings.type = reflType;
    reflSettings.irSize = irSize;
    reflSettings.numChannels = numChannels;

    if (iplReflectionEffectCreate(
            inst->context,
            &inst->audio_settings,
            &reflSettings,
            &inst->reflection_effect) != IPL_STATUS_SUCCESS)
    {
        return -3;
    }

    inst->reflection_params = IPLReflectionEffectParams{};
    inst->has_valid_simulation = false;
    inst->crossfade_next_block = true;
    return 0;
}

void run_one_simulation_step(AuralizerReverbInstance* inst)
{
    IPLVector3 listenerPos{};
    IPLVector3 listenerAhead{};
    IPLVector3 listenerUp{};
    IPLVector3 sourcePos{};
    uint32_t mode = AURALIZER_REVERB_MODE_HYBRID;

    {
        std::lock_guard<std::mutex> lock(inst->sim_state_mutex);
        listenerPos = inst->listener_pos;
        listenerAhead = inst->listener_ahead;
        listenerUp = inst->listener_up;
        sourcePos = inst->source_pos;
        mode = inst->active_mode;
        inst->sim_dirty = false;
    }

    // Hold audio_mutex only for reading simulator handles safely; release during ray tracing.
    IPLSimulator simulator = nullptr;
    IPLSource simSource = nullptr;
    {
        std::lock_guard<std::mutex> audioLock(inst->audio_mutex);
        simulator = inst->simulator;
        simSource = inst->sim_source;
        if (simulator == nullptr || simSource == nullptr)
        {
            return;
        }
        iplSimulatorRetain(simulator);
        iplSourceRetain(simSource);
    }

    const int32_t nominalRays = (mode == AURALIZER_REVERB_MODE_PARAMETRIC) ? kParametricRays : kDefaultRays;
    const int32_t numRays = std::clamp(
        inst->adaptive_ray_budget.load(std::memory_order_relaxed),
        kMinRays,
        nominalRays);

    IPLSimulationInputs inputs{};
    inputs.flags = IPL_SIMULATIONFLAGS_REFLECTIONS;
    inputs.source = build_coordinate_space(
        sourcePos,
        IPLVector3{ 0.0f, 0.0f, -1.0f },
        IPLVector3{ 0.0f, 1.0f, 0.0f });
    inputs.reverbScale[0] = 1.0f;
    inputs.reverbScale[1] = 1.0f;
    inputs.reverbScale[2] = 1.0f;
    inputs.hybridReverbTransitionTime = 0.25f;
    inputs.hybridReverbOverlapPercent = 0.25f;
    inputs.baked = IPL_FALSE;

    IPLSimulationSharedInputs shared{};
    shared.listener = build_coordinate_space(listenerPos, listenerAhead, listenerUp);
    shared.numRays = numRays;
    shared.numBounces = kDefaultBounces;
    shared.duration = kMaxReverbDurationSec;
    shared.order = kMaxAmbisonicOrder;
    shared.irradianceMinDistance = 1.0f;

    const auto simStart = std::chrono::steady_clock::now();
    iplSourceSetInputs(simSource, IPL_SIMULATIONFLAGS_REFLECTIONS, &inputs);
    iplSimulatorSetSharedInputs(simulator, IPL_SIMULATIONFLAGS_REFLECTIONS, &shared);
    iplSimulatorRunReflections(simulator);
    const auto simEnd = std::chrono::steady_clock::now();
    const double simMs = std::chrono::duration<double, std::milli>(simEnd - simStart).count();

    const float audioCpu = inst->cpu_load_percent.load(std::memory_order_relaxed);
    int32_t nextBudget = numRays;
    if ((simMs > kAdaptiveSimHighMs || audioCpu > 55.0f) && numRays > kMinRays)
    {
        nextBudget = std::max(kMinRays, numRays / 2);
    }
    else if (simMs < kAdaptiveSimLowMs && audioCpu < 20.0f && numRays < nominalRays)
    {
        nextBudget = std::min(nominalRays, numRays * 2);
    }
    inst->adaptive_ray_budget.store(nextBudget, std::memory_order_relaxed);
    inst->budget_degraded.store(nextBudget < nominalRays, std::memory_order_relaxed);

    {
        std::lock_guard<std::mutex> audioLock(inst->audio_mutex);
        if (inst->simulator == simulator && inst->sim_source == simSource)
        {
            IPLSimulationOutputs outputs{};
            iplSourceGetOutputs(simSource, IPL_SIMULATIONFLAGS_REFLECTIONS, &outputs);
            inst->reflection_params = outputs.reflections;
            inst->has_valid_simulation = true;
            inst->active_rays.store(static_cast<uint32_t>(numRays), std::memory_order_relaxed);
            const float rt60 = outputs.reflections.reverbTimes[1] > 0.01f
                ? outputs.reflections.reverbTimes[1]
                : inst->fallback_rt60_mid;
            inst->estimated_rt60_mid.store(rt60, std::memory_order_relaxed);
        }
    }

    iplSourceRelease(&simSource);
    iplSimulatorRelease(&simulator);
}

void simulation_worker_loop(AuralizerReverbInstance* inst)
{
    auto lastSimCompleted = std::chrono::steady_clock::now() - std::chrono::milliseconds(kMinInteractiveSimIntervalMs);

    for (;;)
    {
        uint64_t targetGen = 0;
        {
            std::unique_lock<std::mutex> lock(inst->sim_state_mutex);
            inst->sim_cv.wait(lock, [inst]() {
                return inst->stop_requested || inst->sim_dirty;
            });

            if (inst->stop_requested)
            {
                break;
            }

            if (!inst->flush_requested)
            {
                const auto nextAllowed = lastSimCompleted + std::chrono::milliseconds(kMinInteractiveSimIntervalMs);
                if (std::chrono::steady_clock::now() < nextAllowed)
                {
                    inst->sim_cv.wait_until(lock, nextAllowed, [inst]() {
                        return inst->stop_requested || inst->flush_requested;
                    });
                }

                if (inst->stop_requested)
                {
                    break;
                }
            }

            inst->flush_requested = false;
            targetGen = inst->sim_generation;
            inst->sim_in_progress = true;
        }

        run_one_simulation_step(inst);
        lastSimCompleted = std::chrono::steady_clock::now();

        {
            std::lock_guard<std::mutex> lock(inst->sim_state_mutex);
            inst->sim_in_progress = false;
            if (targetGen > inst->completed_generation)
            {
                inst->completed_generation = targetGen;
            }
        }
        inst->sim_done_cv.notify_all();
    }
}

void mark_simulation_dirty(AuralizerReverbInstance* inst)
{
    {
        std::lock_guard<std::mutex> lock(inst->sim_state_mutex);
        inst->sim_dirty = true;
        ++inst->sim_generation;
    }
    inst->sim_cv.notify_one();
}

void steamaudio_get_capabilities(AuralizerReverbCapabilities* out_capabilities)
{
    if (out_capabilities == nullptr)
    {
        return;
    }

    out_capabilities->api_version = AURALIZER_REVERB_API_VERSION;
    out_capabilities->supports_gpu = 0u;
    out_capabilities->supports_raytracing = 1u;
    out_capabilities->supports_ambisonics = 1u;
    out_capabilities->supported_modes_mask =
        AURALIZER_REVERB_MODE_BIT_PARAMETRIC |
        AURALIZER_REVERB_MODE_BIT_HYBRID |
        AURALIZER_REVERB_MODE_BIT_CONVOLUTION;
    out_capabilities->plugin_id = "steamaudio";
    out_capabilities->plugin_name = "Steam Audio (Embree)";
    out_capabilities->plugin_version = "4.8.1";
}

int32_t steamaudio_create(const AuralizerReverbConfig* config, AuralizerReverbHandle* out_handle)
{
    if (config == nullptr || out_handle == nullptr || config->sample_rate == 0u ||
        config->max_frame_size == 0u)
    {
        return -1;
    }

    auto* inst = new (std::nothrow) AuralizerReverbInstance();
    if (inst == nullptr)
    {
        return -2;
    }

    inst->sample_rate = config->sample_rate;
    inst->frame_size = config->max_frame_size;
    inst->active_mode = config->initial_mode <= AURALIZER_REVERB_MODE_CONVOLUTION
        ? config->initial_mode
        : AURALIZER_REVERB_MODE_HYBRID;

    IPLContextSettings ctxSettings{};
    ctxSettings.version = STEAMAUDIO_VERSION;
    if (iplContextCreate(&ctxSettings, &inst->context) != IPL_STATUS_SUCCESS)
    {
        delete inst;
        return -3;
    }

    inst->audio_settings.samplingRate = static_cast<IPLint32>(inst->sample_rate);
    inst->audio_settings.frameSize = static_cast<IPLint32>(inst->frame_size);

    IPLEmbreeDeviceSettings embreeSettings{};
    if (iplEmbreeDeviceCreate(inst->context, &embreeSettings, &inst->embree_device) == IPL_STATUS_SUCCESS)
    {
        inst->using_embree = true;
    }
    else
    {
        inst->embree_device = nullptr;
        inst->using_embree = false;
    }

    IPLHRTFSettings hrtfSettings{};
    hrtfSettings.type = IPL_HRTFTYPE_DEFAULT;
    hrtfSettings.volume = 1.0f;
    hrtfSettings.normType = IPL_HRTFNORMTYPE_NONE;
    if (iplHRTFCreate(inst->context, &inst->audio_settings, &hrtfSettings, &inst->hrtf) != IPL_STATUS_SUCCESS)
    {
        if (inst->embree_device != nullptr)
        {
            iplEmbreeDeviceRelease(&inst->embree_device);
        }
        iplContextRelease(&inst->context);
        delete inst;
        return -4;
    }

    IPLAmbisonicsDecodeEffectSettings decodeSettings{};
    decodeSettings.speakerLayout.type = IPL_SPEAKERLAYOUTTYPE_STEREO;
    decodeSettings.hrtf = inst->hrtf;
    decodeSettings.maxOrder = kMaxAmbisonicOrder;
    if (iplAmbisonicsDecodeEffectCreate(
            inst->context,
            &inst->audio_settings,
            &decodeSettings,
            &inst->ambisonics_decode) != IPL_STATUS_SUCCESS)
    {
        iplHRTFRelease(&inst->hrtf);
        if (inst->embree_device != nullptr)
        {
            iplEmbreeDeviceRelease(&inst->embree_device);
        }
        iplContextRelease(&inst->context);
        delete inst;
        return -5;
    }

    inst->in_scratch.assign(inst->frame_size, 0.0f);
    for (auto& ch : inst->ambi_channels)
    {
        ch.assign(inst->frame_size, 0.0f);
    }
    inst->out_left.assign(inst->frame_size, 0.0f);
    inst->out_right.assign(inst->frame_size, 0.0f);
    inst->prev_out_left.assign(inst->frame_size, 0.0f);
    inst->prev_out_right.assign(inst->frame_size, 0.0f);

    inst->sim_thread = std::thread(&simulation_worker_loop, inst);

    *out_handle = inst;
    return 0;
}

void steamaudio_destroy(AuralizerReverbHandle handle)
{
    if (handle == nullptr)
    {
        return;
    }

    {
        std::lock_guard<std::mutex> lock(handle->sim_state_mutex);
        handle->stop_requested = true;
    }
    handle->sim_cv.notify_all();
    if (handle->sim_thread.joinable())
    {
        handle->sim_thread.join();
    }

    {
        std::lock_guard<std::mutex> audioLock(handle->audio_mutex);
        release_simulation_objects(handle);

        if (handle->ambisonics_decode != nullptr)
        {
            iplAmbisonicsDecodeEffectRelease(&handle->ambisonics_decode);
            handle->ambisonics_decode = nullptr;
        }
        if (handle->hrtf != nullptr)
        {
            iplHRTFRelease(&handle->hrtf);
            handle->hrtf = nullptr;
        }
        if (handle->embree_device != nullptr)
        {
            iplEmbreeDeviceRelease(&handle->embree_device);
            handle->embree_device = nullptr;
        }
        if (handle->context != nullptr)
        {
            iplContextRelease(&handle->context);
            handle->context = nullptr;
        }
    }

    delete handle;
}

void steamaudio_reset(AuralizerReverbHandle handle)
{
    if (handle == nullptr)
    {
        return;
    }

    std::lock_guard<std::mutex> audioLock(handle->audio_mutex);
    if (handle->reflection_effect != nullptr)
    {
        iplReflectionEffectReset(handle->reflection_effect);
    }
    if (handle->ambisonics_decode != nullptr)
    {
        iplAmbisonicsDecodeEffectReset(handle->ambisonics_decode);
    }
}

int32_t steamaudio_set_mode(AuralizerReverbHandle handle, uint32_t mode)
{
    if (handle == nullptr || mode > AURALIZER_REVERB_MODE_CONVOLUTION)
    {
        return -1;
    }

    {
        std::lock_guard<std::mutex> audioLock(handle->audio_mutex);
        if (handle->active_mode == mode)
        {
            return 0;
        }
        handle->active_mode = mode;
        if (rebuild_simulator_for_current_mode(handle) != 0)
        {
            return -2;
        }
    }

    mark_simulation_dirty(handle);
    return 0;
}

int32_t steamaudio_set_hrtf_sofa(AuralizerReverbHandle handle, const char* sofa_file_path_utf8)
{
    if (handle == nullptr || handle->context == nullptr)
    {
        return -1;
    }

    IPLHRTFSettings hrtfSettings{};
    hrtfSettings.volume = 1.0f;
    hrtfSettings.normType = IPL_HRTFNORMTYPE_NONE;

    std::vector<uint8_t> sofaBytes;
    if (sofa_file_path_utf8 != nullptr && sofa_file_path_utf8[0] != '\0')
    {
        const std::wstring widePath = utf8_to_wide(sofa_file_path_utf8);
        if (widePath.empty() || !std::filesystem::exists(widePath))
        {
            return -2;
        }

        HANDLE file = CreateFileW(
            widePath.c_str(),
            GENERIC_READ,
            FILE_SHARE_READ,
            nullptr,
            OPEN_EXISTING,
            FILE_ATTRIBUTE_NORMAL,
            nullptr);
        if (file == INVALID_HANDLE_VALUE)
        {
            return -2;
        }

        LARGE_INTEGER fileSize{};
        if (!GetFileSizeEx(file, &fileSize) || fileSize.QuadPart <= 0 || fileSize.QuadPart > 256LL * 1024 * 1024)
        {
            CloseHandle(file);
            return -3;
        }

        sofaBytes.resize(static_cast<std::size_t>(fileSize.QuadPart));
        DWORD bytesRead = 0;
        const BOOL ok = ReadFile(file, sofaBytes.data(), static_cast<DWORD>(sofaBytes.size()), &bytesRead, nullptr);
        CloseHandle(file);
        if (!ok || bytesRead != sofaBytes.size())
        {
            return -3;
        }

        hrtfSettings.type = IPL_HRTFTYPE_SOFA;
        hrtfSettings.sofaData = sofaBytes.data();
        hrtfSettings.sofaDataSize = static_cast<int>(sofaBytes.size());
    }
    else
    {
        hrtfSettings.type = IPL_HRTFTYPE_DEFAULT;
    }

    IPLHRTF newHrtf = nullptr;
    if (iplHRTFCreate(handle->context, &handle->audio_settings, &hrtfSettings, &newHrtf) != IPL_STATUS_SUCCESS)
    {
        return -4;
    }

    {
        std::lock_guard<std::mutex> audioLock(handle->audio_mutex);
        if (handle->hrtf != nullptr)
        {
            iplHRTFRelease(&handle->hrtf);
        }
        handle->hrtf = newHrtf;
    }

    return 0;
}

int32_t steamaudio_set_geometry(AuralizerReverbHandle handle, const AuralizerReverbGeometry* geometry)
{
    if (handle == nullptr || geometry == nullptr || handle->context == nullptr ||
        geometry->vertices_xyz == nullptr || geometry->vertex_count == 0u ||
        geometry->triangle_indices == nullptr || geometry->triangle_count == 0u ||
        geometry->materials == nullptr || geometry->material_count == 0u)
    {
        return -1;
    }

    std::vector<IPLVector3> vertices(geometry->vertex_count);
    for (uint32_t i = 0; i < geometry->vertex_count; ++i)
    {
        vertices[i] = IPLVector3{
            geometry->vertices_xyz[i * 3u],
            geometry->vertices_xyz[i * 3u + 1u],
            geometry->vertices_xyz[i * 3u + 2u]
        };
    }

    std::vector<IPLTriangle> triangles(geometry->triangle_count);
    std::vector<IPLint32> materialIndices(geometry->triangle_count);
    for (uint32_t t = 0; t < geometry->triangle_count; ++t)
    {
        triangles[t] = IPLTriangle{ {
            geometry->triangle_indices[t * 3u],
            geometry->triangle_indices[t * 3u + 1u],
            geometry->triangle_indices[t * 3u + 2u]
        } };
        int32_t matIdx = geometry->triangle_material_indices != nullptr
            ? geometry->triangle_material_indices[t]
            : 0;
        if (matIdx < 0 || static_cast<uint32_t>(matIdx) >= geometry->material_count)
        {
            matIdx = 0;
        }
        materialIndices[t] = matIdx;
    }

    std::vector<IPLMaterial> materials(geometry->material_count);
    for (uint32_t m = 0; m < geometry->material_count; ++m)
    {
        const auto& src = geometry->materials[m];
        materials[m] = IPLMaterial{
            { std::clamp(src.absorption[0], 0.01f, 0.99f),
              std::clamp(src.absorption[1], 0.01f, 0.99f),
              std::clamp(src.absorption[2], 0.01f, 0.99f) },
            std::clamp(src.scattering, 0.0f, 1.0f),
            { std::clamp(src.transmission[0], 0.0f, 1.0f),
              std::clamp(src.transmission[1], 0.0f, 1.0f),
              std::clamp(src.transmission[2], 0.0f, 1.0f) }
        };
    }

    double sumAlphaMid = 0.0;
    for (uint32_t t = 0; t < geometry->triangle_count; ++t)
    {
        sumAlphaMid += materials[materialIndices[t]].absorption[1];
    }
    const float avgAlphaMid = std::clamp(static_cast<float>(sumAlphaMid / std::max(1u, geometry->triangle_count)), 0.02f, 0.98f);
    const float vol = std::max(10.0f, geometry->room_volume_m3);
    const float area = std::max(10.0f, geometry->room_surface_area_m2);
    const float eyringDenom = -area * std::log(1.0f - avgAlphaMid);
    const float fallbackRt60 = eyringDenom > 1e-4f ? std::clamp((0.161f * vol) / eyringDenom, 0.12f, 6.0f) : 1.0f;

    {
        std::lock_guard<std::mutex> audioLock(handle->audio_mutex);
        handle->fallback_rt60_mid = fallbackRt60;
        release_simulation_objects(handle);

        IPLSceneSettings sceneSettings{};
        sceneSettings.type = handle->using_embree ? IPL_SCENETYPE_EMBREE : IPL_SCENETYPE_DEFAULT;
        sceneSettings.embreeDevice = handle->embree_device;

        if (iplSceneCreate(handle->context, &sceneSettings, &handle->scene) != IPL_STATUS_SUCCESS)
        {
            return -2;
        }

        IPLStaticMeshSettings meshSettings{};
        meshSettings.numVertices = static_cast<IPLint32>(vertices.size());
        meshSettings.numTriangles = static_cast<IPLint32>(triangles.size());
        meshSettings.numMaterials = static_cast<IPLint32>(materials.size());
        meshSettings.vertices = vertices.data();
        meshSettings.triangles = triangles.data();
        meshSettings.materialIndices = materialIndices.data();
        meshSettings.materials = materials.data();

        if (iplStaticMeshCreate(handle->scene, &meshSettings, &handle->static_mesh) != IPL_STATUS_SUCCESS)
        {
            release_simulation_objects(handle);
            return -3;
        }

        iplStaticMeshAdd(handle->static_mesh, handle->scene);
        iplSceneCommit(handle->scene);

        if (rebuild_simulator_for_current_mode(handle) != 0)
        {
            release_simulation_objects(handle);
            return -4;
        }
    }

    mark_simulation_dirty(handle);
    return 0;
}

void steamaudio_update_listener(
    AuralizerReverbHandle handle,
    float px, float py, float pz,
    float fx, float fy, float fz,
    float ux, float uy, float uz)
{
    if (handle == nullptr)
    {
        return;
    }

    bool changed = false;
    {
        std::lock_guard<std::mutex> lock(handle->sim_state_mutex);
        const IPLVector3 nextPos{ px, py, pz };
        const IPLVector3 nextAhead = normalize_vec(IPLVector3{ fx, fy, fz }, IPLVector3{ 0.0f, 0.0f, -1.0f });
        const IPLVector3 nextUp = normalize_vec(IPLVector3{ ux, uy, uz }, IPLVector3{ 0.0f, 1.0f, 0.0f });

        const float dx = nextPos.x - handle->listener_pos.x;
        const float dy = nextPos.y - handle->listener_pos.y;
        const float dz = nextPos.z - handle->listener_pos.z;
        const float moveSq = (dx * dx) + (dy * dy) + (dz * dz);

        const float dotAhead = (nextAhead.x * handle->listener_ahead.x) +
                               (nextAhead.y * handle->listener_ahead.y) +
                               (nextAhead.z * handle->listener_ahead.z);

        if (moveSq > 1e-4f || dotAhead < 0.999f)
        {
            handle->listener_pos = nextPos;
            handle->listener_ahead = nextAhead;
            handle->listener_up = nextUp;
            handle->rt_listener_pos_x.store(nextPos.x, std::memory_order_relaxed);
            handle->rt_listener_pos_y.store(nextPos.y, std::memory_order_relaxed);
            handle->rt_listener_pos_z.store(nextPos.z, std::memory_order_relaxed);
            handle->rt_listener_ahead_x.store(nextAhead.x, std::memory_order_relaxed);
            handle->rt_listener_ahead_y.store(nextAhead.y, std::memory_order_relaxed);
            handle->rt_listener_ahead_z.store(nextAhead.z, std::memory_order_relaxed);
            handle->rt_listener_up_x.store(nextUp.x, std::memory_order_relaxed);
            handle->rt_listener_up_y.store(nextUp.y, std::memory_order_relaxed);
            handle->rt_listener_up_z.store(nextUp.z, std::memory_order_relaxed);
            changed = true;
        }
    }

    if (changed)
    {
        mark_simulation_dirty(handle);
    }
}

void steamaudio_update_source_centroid(AuralizerReverbHandle handle, float px, float py, float pz)
{
    if (handle == nullptr)
    {
        return;
    }

    bool changed = false;
    {
        std::lock_guard<std::mutex> lock(handle->sim_state_mutex);
        const float dx = px - handle->source_pos.x;
        const float dy = py - handle->source_pos.y;
        const float dz = pz - handle->source_pos.z;
        if (!handle->has_source_pos || ((dx * dx) + (dy * dy) + (dz * dz)) > 1e-4f)
        {
            handle->source_pos = IPLVector3{ px, py, pz };
            handle->has_source_pos = true;
            changed = true;
        }
    }

    if (changed)
    {
        mark_simulation_dirty(handle);
    }
}

int32_t steamaudio_flush_simulation(AuralizerReverbHandle handle)
{
    if (handle == nullptr)
    {
        return -1;
    }

    uint64_t targetGen = 0;
    {
        std::lock_guard<std::mutex> lock(handle->sim_state_mutex);
        handle->sim_dirty = true;
        handle->flush_requested = true;
        targetGen = ++handle->sim_generation;
    }
    handle->sim_cv.notify_one();

    std::unique_lock<std::mutex> lock(handle->sim_state_mutex);
    handle->sim_done_cv.wait(lock, [handle, targetGen]() {
        return handle->stop_requested || handle->completed_generation >= targetGen;
    });

    return 0;
}

int32_t steamaudio_process_block(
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

    std::unique_lock<std::mutex> audioLock(handle->audio_mutex, std::try_to_lock);
    if (!audioLock.owns_lock() || !handle->has_valid_simulation ||
        handle->reflection_effect == nullptr || handle->ambisonics_decode == nullptr ||
        handle->hrtf == nullptr)
    {
        std::memset(output_stereo_interleaved, 0, static_cast<std::size_t>(frame_count) * 2u * sizeof(float));
        return 0;
    }

    const IPLVector3 listenerPos{
        handle->rt_listener_pos_x.load(std::memory_order_relaxed),
        handle->rt_listener_pos_y.load(std::memory_order_relaxed),
        handle->rt_listener_pos_z.load(std::memory_order_relaxed)
    };
    const IPLVector3 listenerAhead{
        handle->rt_listener_ahead_x.load(std::memory_order_relaxed),
        handle->rt_listener_ahead_y.load(std::memory_order_relaxed),
        handle->rt_listener_ahead_z.load(std::memory_order_relaxed)
    };
    const IPLVector3 listenerUp{
        handle->rt_listener_up_x.load(std::memory_order_relaxed),
        handle->rt_listener_up_y.load(std::memory_order_relaxed),
        handle->rt_listener_up_z.load(std::memory_order_relaxed)
    };

    const IPLReflectionEffectType reflType = to_ipl_reflection_type(handle->active_mode);
    const int32_t reflChannels = (reflType == IPL_REFLECTIONEFFECTTYPE_PARAMETRIC) ? 1 : kAmbisonicChannels;

    uint32_t offset = 0;
    while (offset < frame_count)
    {
        const uint32_t chunk = std::min(handle->frame_size, frame_count - offset);
        std::fill(handle->in_scratch.begin(), handle->in_scratch.end(), 0.0f);
        for (uint32_t i = 0; i < chunk; ++i)
        {
            const float s = input_mono[offset + i];
            handle->in_scratch[i] = std::isfinite(s) ? s : 0.0f;
        }

        for (auto& ch : handle->ambi_channels)
        {
            std::fill(ch.begin(), ch.end(), 0.0f);
        }

        float* inPtr = handle->in_scratch.data();
        IPLAudioBuffer inBuf{ 1, static_cast<IPLint32>(handle->frame_size), &inPtr };

        std::array<float*, kAmbisonicChannels> ambiPtrs{
            handle->ambi_channels[0].data(),
            handle->ambi_channels[1].data(),
            handle->ambi_channels[2].data(),
            handle->ambi_channels[3].data()
        };
        IPLAudioBuffer reflOutBuf{ reflChannels, static_cast<IPLint32>(handle->frame_size), ambiPtrs.data() };

        IPLReflectionEffectParams params = handle->reflection_params;
        params.type = reflType;
        params.numChannels = reflChannels;
        if (reflType == IPL_REFLECTIONEFFECTTYPE_HYBRID)
        {
            const float maxEq = std::max({ params.eq[0], params.eq[1], params.eq[2] });
            if (maxEq > 1e-5f && maxEq < 0.28f)
            {
                const float boost = std::min(28.0f, 0.28f / maxEq);
                params.eq[0] = std::min(1.0f, params.eq[0] * boost);
                params.eq[1] = std::min(1.0f, params.eq[1] * boost);
                params.eq[2] = std::min(1.0f, params.eq[2] * boost);
            }
            else if (maxEq <= 1e-5f && params.reverbTimes[1] > 0.15f)
            {
                params.eq[0] = 0.18f;
                params.eq[1] = 0.18f;
                params.eq[2] = 0.14f;
            }
        }
        iplReflectionEffectApply(handle->reflection_effect, &params, &inBuf, &reflOutBuf, nullptr);

        IPLAudioBuffer ambiFullBuf{ kAmbisonicChannels, static_cast<IPLint32>(handle->frame_size), ambiPtrs.data() };
        float* stereoPtrs[2] = { handle->out_left.data(), handle->out_right.data() };
        IPLAudioBuffer stereoOutBuf{ 2, static_cast<IPLint32>(handle->frame_size), stereoPtrs };

        IPLAmbisonicsDecodeEffectParams decodeParams{};
        decodeParams.order = (reflType == IPL_REFLECTIONEFFECTTYPE_PARAMETRIC) ? 0 : kMaxAmbisonicOrder;
        decodeParams.hrtf = handle->hrtf;
        decodeParams.orientation = build_coordinate_space(listenerPos, listenerAhead, listenerUp);
        decodeParams.binaural = IPL_TRUE;

        iplAmbisonicsDecodeEffectApply(handle->ambisonics_decode, &decodeParams, &ambiFullBuf, &stereoOutBuf);

        for (uint32_t i = 0; i < chunk; ++i)
        {
            float l = std::isfinite(handle->out_left[i]) ? handle->out_left[i] : 0.0f;
            float r = std::isfinite(handle->out_right[i]) ? handle->out_right[i] : 0.0f;

            if (handle->crossfade_next_block)
            {
                const float alpha = static_cast<float>(i + 1u) / static_cast<float>(chunk);
                l = handle->prev_out_left[i] * (1.0f - alpha) + l * alpha;
                r = handle->prev_out_right[i] * (1.0f - alpha) + r * alpha;
            }

            output_stereo_interleaved[(offset + i) * 2u] = l;
            output_stereo_interleaved[(offset + i) * 2u + 1u] = r;
            handle->prev_out_left[i] = l;
            handle->prev_out_right[i] = r;
        }

        handle->crossfade_next_block = false;
        offset += chunk;
    }

    const auto tEnd = std::chrono::steady_clock::now();
    const double elapsedUs = std::chrono::duration<double, std::micro>(tEnd - tStart).count();
    const double budgetUs = (static_cast<double>(frame_count) / static_cast<double>(handle->sample_rate)) * 1'000'000.0;
    handle->cpu_load_percent.store(
        budgetUs > 0.0 ? static_cast<float>((elapsedUs / budgetUs) * 100.0) : 0.0f,
        std::memory_order_relaxed);

    return 0;
}

void steamaudio_get_stats(AuralizerReverbHandle handle, AuralizerReverbStats* out_stats)
{
    if (handle == nullptr || out_stats == nullptr)
    {
        return;
    }

    out_stats->cpu_usage_percent = handle->cpu_load_percent.load(std::memory_order_relaxed);
    out_stats->active_rays = handle->active_rays.load(std::memory_order_relaxed);
    out_stats->degraded_mode =
        (!handle->using_embree || handle->budget_degraded.load(std::memory_order_relaxed)) ? 1u : 0u;
    out_stats->active_mode = handle->active_mode;
    out_stats->estimated_rt60_mid = handle->estimated_rt60_mid.load(std::memory_order_relaxed);
}

constexpr AuralizerReverbPluginV1 kPluginV1 = {
    &steamaudio_get_capabilities,
    &steamaudio_create,
    &steamaudio_destroy,
    &steamaudio_reset,
    &steamaudio_set_mode,
    &steamaudio_set_hrtf_sofa,
    &steamaudio_set_geometry,
    &steamaudio_update_listener,
    &steamaudio_update_source_centroid,
    &steamaudio_flush_simulation,
    &steamaudio_process_block,
    &steamaudio_get_stats,
};

} // namespace

extern "C" {

const AuralizerReverbPluginV1* auralizer_reverb_get_plugin_v1(void)
{
    return &kPluginV1;
}

}
