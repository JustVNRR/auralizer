#include "audio_engine.h"

#ifndef WIN32_LEAN_AND_MEAN
#    define WIN32_LEAN_AND_MEAN
#endif
#ifndef NOMINMAX
#    define NOMINMAX
#endif
#include <Windows.h>

#include <algorithm>
#include <chrono>
#include <cmath>
#include <cstring>
#include <filesystem>
#include <utility>

namespace auralizer {
namespace {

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

float db_to_linear(float gain_db) noexcept
{
    const float clamped = std::clamp(gain_db, -80.0f, 12.0f);
    if (clamped <= -79.9f)
    {
        return 0.0f;
    }

    return std::pow(10.0f, clamped / 20.0f);
}

bool ray_hits_triangle(
    const IPLVector3& origin,
    const IPLVector3& dir,
    const RoomTriangle& tri) noexcept
{
    const float e1x = tri.v1.x - tri.v0.x;
    const float e1y = tri.v1.y - tri.v0.y;
    const float e1z = tri.v1.z - tri.v0.z;
    const float e2x = tri.v2.x - tri.v0.x;
    const float e2y = tri.v2.y - tri.v0.y;
    const float e2z = tri.v2.z - tri.v0.z;

    const float px = dir.y * e2z - dir.z * e2y;
    const float py = dir.z * e2x - dir.x * e2z;
    const float pz = dir.x * e2y - dir.y * e2x;

    const float det = e1x * px + e1y * py + e1z * pz;
    if (std::fabs(det) < 1e-8f)
    {
        return false;
    }

    const float invDet = 1.0f / det;
    const float tx = origin.x - tri.v0.x;
    const float ty = origin.y - tri.v0.y;
    const float tz = origin.z - tri.v0.z;

    const float u = (tx * px + ty * py + tz * pz) * invDet;
    if (u < 0.0f || u > 1.0f)
    {
        return false;
    }

    const float qx = ty * e1z - tz * e1y;
    const float qy = tz * e1x - tx * e1z;
    const float qz = tx * e1y - ty * e1x;

    const float v = (dir.x * qx + dir.y * qy + dir.z * qz) * invDet;
    if (v < 0.0f || u + v > 1.0f)
    {
        return false;
    }

    const float t = (e2x * qx + e2y * qy + e2z * qz) * invDet;
    return t > 1e-4f;
}

bool is_point_inside_room(const RoomContainmentMesh* mesh, const IPLVector3& point) noexcept
{
    if (mesh == nullptr || mesh->triangles.empty())
    {
        return true;
    }

    constexpr float kBoundsEps = 0.02f;
    if (point.x < mesh->min_bounds.x - kBoundsEps || point.x > mesh->max_bounds.x + kBoundsEps ||
        point.y < mesh->min_bounds.y - kBoundsEps || point.y > mesh->max_bounds.y + kBoundsEps ||
        point.z < mesh->min_bounds.z - kBoundsEps || point.z > mesh->max_bounds.z + kBoundsEps)
    {
        return false;
    }

    static constexpr std::array<IPLVector3, 6> kCardinalDirs{{
        { 1.0f, 0.0f, 0.0f },
        { -1.0f, 0.0f, 0.0f },
        { 0.0f, 1.0f, 0.0f },
        { 0.0f, -1.0f, 0.0f },
        { 0.0f, 0.0f, 1.0f },
        { 0.0f, 0.0f, -1.0f },
    }};

    int hits = 0;
    for (const auto& dir : kCardinalDirs)
    {
        for (const auto& tri : mesh->triangles)
        {
            if (ray_hits_triangle(point, dir, tri))
            {
                ++hits;
                break;
            }
        }
    }

    return hits >= 5;
}

} // namespace

AudioEngine::~AudioEngine()
{
    shutdown();
}

int32_t AudioEngine::initialize(uint32_t sample_rate, uint32_t frame_size)
{
    shutdown();

    sample_rate_ = sample_rate > 0 ? sample_rate : 48000u;
    frame_size_ = frame_size > 0 ? frame_size : 512u;

    IPLContextSettings ctxSettings{};
    ctxSettings.version = STEAMAUDIO_VERSION;
    if (iplContextCreate(&ctxSettings, &ipl_context_) != IPL_STATUS_SUCCESS)
    {
        return -1;
    }

    ipl_audio_settings_.samplingRate = static_cast<IPLint32>(sample_rate_);
    ipl_audio_settings_.frameSize = static_cast<IPLint32>(frame_size_);

    IPLHRTFSettings hrtfSettings{};
    hrtfSettings.type = IPL_HRTFTYPE_DEFAULT;
    hrtfSettings.volume = 1.0f;
    hrtfSettings.normType = IPL_HRTFNORMTYPE_NONE;

    if (iplHRTFCreate(ipl_context_, &ipl_audio_settings_, &hrtfSettings, &active_hrtf_) != IPL_STATUS_SUCCESS)
    {
        shutdown();
        return -2;
    }

    control_hrtf_ref_ = iplHRTFRetain(active_hrtf_);

    mono_scratch_.assign(frame_size_, 0.0f);
    left_scratch_.assign(frame_size_, 0.0f);
    right_scratch_.assign(frame_size_, 0.0f);
    mix_left_.assign(frame_size_, 0.0f);
    mix_right_.assign(frame_size_, 0.0f);
    reverb_send_mono_.assign(frame_size_, 0.0f);
    reverb_out_stereo_.assign(static_cast<std::size_t>(frame_size_) * 2u, 0.0f);
    pending_stereo_.assign(static_cast<std::size_t>(frame_size_) * 8u * 2u, 0.0f);
    pending_read_pos_ = 0;
    pending_write_pos_ = 0;
    reverb_wet_gain_ = 0.0f;
    has_explicit_wet_mix_ = false;
    has_control_source_pos_ = false;
    control_source_pos_[0] = 0.0f;
    control_source_pos_[1] = 1.5f;
    control_source_pos_[2] = -2.0f;
    cached_room_center_[0] = 0.0f;
    cached_room_center_[1] = 1.5f;
    cached_room_center_[2] = -2.0f;
    active_sofa_path_.clear();
    cached_geometry_ = CachedRoomGeometry{};
    listener_inside_room_ = true;
    smoothed_room_gate_ = 1.0f;

    plugin_manager_.discover_near_engine();
    if (const auto* preferred = plugin_manager_.find_preferred(); preferred != nullptr)
    {
        const uint32_t defaultMode =
            (preferred->capabilities.supported_modes_mask & AURALIZER_REVERB_MODE_BIT_HYBRID) != 0u
                ? AURALIZER_REVERB_MODE_HYBRID
                : AURALIZER_REVERB_MODE_PARAMETRIC;
        ReverbBinding binding{};
        if (create_reverb_binding(*preferred, defaultMode, binding) == 0)
        {
            active_reverb_ = binding;
            control_reverb_ref_ = binding;
            active_reverb_mode_ = defaultMode;
        }
    }

    const ma_backend backends[] = { ma_backend_wasapi, ma_backend_null };
    if (ma_context_init(backends, 2, nullptr, &ma_ctx_) == MA_SUCCESS)
    {
        ma_ctx_initialized_ = true;
        ma_device_info* playbackInfos = nullptr;
        ma_uint32 playbackCount = 0;
        if (ma_context_get_devices(&ma_ctx_, &playbackInfos, &playbackCount, nullptr, nullptr) == MA_SUCCESS &&
            playbackInfos != nullptr && playbackCount > 0)
        {
            playback_devices_.assign(playbackInfos, playbackInfos + playbackCount);
        }
    }

    return 0;
}

void AudioEngine::shutdown()
{
    stop_audio();

    AudioCommand cmd{};
    while (command_queue_.try_pop(cmd))
    {
        if (cmd.type == CommandType::AddVoice && cmd.voice_payload != nullptr)
        {
            if (cmd.voice_payload->binaural_effect != nullptr)
            {
                iplBinauralEffectRelease(&cmd.voice_payload->binaural_effect);
            }
            delete cmd.voice_payload;
        }
        else if (cmd.type == CommandType::SwapHrtf && cmd.new_hrtf != nullptr)
        {
            iplHRTFRelease(&cmd.new_hrtf);
        }
        else if (cmd.type == CommandType::SwapReverb && cmd.new_reverb.handle != nullptr &&
                 cmd.new_reverb.vtable != nullptr)
        {
            cmd.new_reverb.vtable->destroy(cmd.new_reverb.handle);
        }
        else if (cmd.type == CommandType::SwapRoomMesh)
        {
            delete cmd.new_room_mesh;
        }
    }

    drain_retired();

    delete active_room_mesh_;
    active_room_mesh_ = nullptr;

    if (active_reverb_.handle != nullptr && active_reverb_.vtable != nullptr)
    {
        active_reverb_.vtable->destroy(active_reverb_.handle);
    }
    active_reverb_ = ReverbBinding{};
    control_reverb_ref_ = ReverbBinding{};

    for (auto& slot : voices_)
    {
        if (slot.payload != nullptr)
        {
            if (slot.payload->binaural_effect != nullptr)
            {
                iplBinauralEffectRelease(&slot.payload->binaural_effect);
            }
            delete slot.payload;
            slot.payload = nullptr;
        }
        slot.active = false;
    }

    if (control_hrtf_ref_ != nullptr)
    {
        iplHRTFRelease(&control_hrtf_ref_);
        control_hrtf_ref_ = nullptr;
    }

    if (active_hrtf_ != nullptr)
    {
        iplHRTFRelease(&active_hrtf_);
        active_hrtf_ = nullptr;
    }

    if (ma_ctx_initialized_)
    {
        ma_context_uninit(&ma_ctx_);
        ma_ctx_initialized_ = false;
    }
    playback_devices_.clear();

    if (ipl_context_ != nullptr)
    {
        iplContextRelease(&ipl_context_);
        ipl_context_ = nullptr;
    }

    plugin_manager_.unload_all();
}

uint32_t AudioEngine::get_device_count() const
{
    return static_cast<uint32_t>(playback_devices_.size());
}

int32_t AudioEngine::get_device_info(uint32_t index, AuralizerAudioDeviceInfo* out_info) const
{
    if (out_info == nullptr || index >= playback_devices_.size())
    {
        return -1;
    }

    const auto& dev = playback_devices_[index];
    out_info->index = index;
    out_info->is_default = dev.isDefault ? 1u : 0u;
    std::memset(out_info->name, 0, sizeof(out_info->name));
    std::strncpy(out_info->name, dev.name, sizeof(out_info->name) - 1u);
    return 0;
}

int32_t AudioEngine::start_audio(int32_t device_index)
{
    if (!ma_ctx_initialized_)
    {
        return -1;
    }

    stop_audio();
    drain_retired();

    ma_device_config devConfig = ma_device_config_init(ma_device_type_playback);
    devConfig.playback.format = ma_format_f32;
    devConfig.playback.channels = 2;
    devConfig.sampleRate = sample_rate_;
    devConfig.periodSizeInFrames = frame_size_;
    devConfig.dataCallback = &AudioEngine::ma_data_callback;
    devConfig.pUserData = this;

    if (device_index >= 0 && static_cast<std::size_t>(device_index) < playback_devices_.size())
    {
        devConfig.playback.pDeviceID = &playback_devices_[static_cast<std::size_t>(device_index)].id;
    }

    if (ma_device_init(&ma_ctx_, &devConfig, &ma_dev_) != MA_SUCCESS)
    {
        return -2;
    }
    ma_dev_initialized_ = true;

    if (ma_device_start(&ma_dev_) != MA_SUCCESS)
    {
        ma_device_uninit(&ma_dev_);
        ma_dev_initialized_ = false;
        return -3;
    }

    audio_running_.store(true, std::memory_order_release);
    return 0;
}

void AudioEngine::stop_audio()
{
    audio_running_.store(false, std::memory_order_release);
    if (ma_dev_initialized_)
    {
        ma_device_uninit(&ma_dev_);
        ma_dev_initialized_ = false;
    }
    drain_retired();
}

int32_t AudioEngine::load_hrtf_sofa(const char* sofa_file_path_utf8)
{
    if (ipl_context_ == nullptr)
    {
        return -1;
    }

    drain_retired();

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
        active_sofa_path_ = sofa_file_path_utf8;
    }
    else
    {
        hrtfSettings.type = IPL_HRTFTYPE_DEFAULT;
        active_sofa_path_.clear();
    }

    IPLHRTF newHrtf = nullptr;
    if (iplHRTFCreate(ipl_context_, &ipl_audio_settings_, &hrtfSettings, &newHrtf) != IPL_STATUS_SUCCESS)
    {
        return -4;
    }

    if (control_hrtf_ref_ != nullptr)
    {
        iplHRTFRelease(&control_hrtf_ref_);
    }
    control_hrtf_ref_ = iplHRTFRetain(newHrtf);

    if (control_reverb_ref_.handle != nullptr && control_reverb_ref_.vtable != nullptr &&
        control_reverb_ref_.vtable->set_hrtf_sofa != nullptr)
    {
        control_reverb_ref_.vtable->set_hrtf_sofa(
            control_reverb_ref_.handle,
            active_sofa_path_.empty() ? nullptr : active_sofa_path_.c_str());
    }

    AudioCommand cmd{};
    cmd.type = CommandType::SwapHrtf;
    cmd.new_hrtf = newHrtf;
    if (enqueue_command(cmd) != 0)
    {
        iplHRTFRelease(&newHrtf);
        return -5;
    }

    return 0;
}

int32_t AudioEngine::set_listener_transform(
    float px, float py, float pz,
    float fx, float fy, float fz,
    float ux, float uy, float uz)
{
    control_listener_pos_[0] = px;
    control_listener_pos_[1] = py;
    control_listener_pos_[2] = pz;
    control_listener_ahead_[0] = fx;
    control_listener_ahead_[1] = fy;
    control_listener_ahead_[2] = fz;
    control_listener_up_[0] = ux;
    control_listener_up_[1] = uy;
    control_listener_up_[2] = uz;

    AudioCommand cmd{};
    cmd.type = CommandType::SetListenerTransform;
    cmd.v0 = px;
    cmd.v1 = py;
    cmd.v2 = pz;
    cmd.v3 = fx;
    cmd.v4 = fy;
    cmd.v5 = fz;
    cmd.v6 = ux;
    cmd.v7 = uy;
    cmd.v8 = uz;
    return enqueue_command(cmd);
}

int32_t AudioEngine::add_source_from_wav(
    uint32_t source_id,
    const char* wav_path_utf8,
    float px,
    float py,
    float pz)
{
    if (wav_path_utf8 == nullptr || wav_path_utf8[0] == '\0')
    {
        return -1;
    }

    const std::wstring widePath = utf8_to_wide(wav_path_utf8);
    if (widePath.empty())
    {
        return -1;
    }

    ma_decoder_config decConfig = ma_decoder_config_init(ma_format_f32, 1, sample_rate_);
    ma_decoder decoder{};
    if (ma_decoder_init_file_w(widePath.c_str(), &decConfig, &decoder) != MA_SUCCESS)
    {
        return -2;
    }

    std::vector<float> samples;
    ma_uint64 totalFrames = 0;
    if (ma_decoder_get_length_in_pcm_frames(&decoder, &totalFrames) == MA_SUCCESS && totalFrames > 0)
    {
        samples.reserve(static_cast<std::size_t>(totalFrames));
    }

    std::array<float, 4096> chunk{};
    for (;;)
    {
        ma_uint64 framesRead = 0;
        const ma_result res = ma_decoder_read_pcm_frames(&decoder, chunk.data(), chunk.size(), &framesRead);
        if (framesRead > 0)
        {
            samples.insert(samples.end(), chunk.begin(), chunk.begin() + static_cast<std::ptrdiff_t>(framesRead));
        }
        if (res != MA_SUCCESS || framesRead == 0)
        {
            break;
        }
    }

    ma_decoder_uninit(&decoder);

    if (samples.empty())
    {
        return -3;
    }

    return add_voice_payload(source_id, std::move(samples), px, py, pz);
}

int32_t AudioEngine::add_source_from_pcm(
    uint32_t source_id,
    const float* mono_samples,
    uint64_t frame_count,
    uint32_t source_sample_rate,
    float px,
    float py,
    float pz)
{
    if (mono_samples == nullptr || frame_count == 0 || source_sample_rate == 0)
    {
        return -1;
    }

    std::vector<float> resampled;
    if (source_sample_rate == sample_rate_)
    {
        resampled.assign(mono_samples, mono_samples + static_cast<std::size_t>(frame_count));
    }
    else
    {
        ma_resampler_config resConfig = ma_resampler_config_init(
            ma_format_f32,
            1,
            source_sample_rate,
            sample_rate_,
            ma_resample_algorithm_linear);
        ma_resampler resampler{};
        if (ma_resampler_init(&resConfig, nullptr, &resampler) != MA_SUCCESS)
        {
            return -2;
        }

        const ma_uint64 expectedOut = (frame_count * sample_rate_) / source_sample_rate + 64u;
        resampled.resize(static_cast<std::size_t>(expectedOut));
        ma_uint64 inCount = frame_count;
        ma_uint64 outCount = expectedOut;
        const ma_result r = ma_resampler_process_pcm_frames(
            &resampler,
            mono_samples,
            &inCount,
            resampled.data(),
            &outCount);
        ma_resampler_uninit(&resampler, nullptr);
        if (r != MA_SUCCESS)
        {
            return -3;
        }
        resampled.resize(static_cast<std::size_t>(outCount));
    }

    return add_voice_payload(source_id, std::move(resampled), px, py, pz);
}

int32_t AudioEngine::add_voice_payload(
    uint32_t source_id,
    std::vector<float>&& samples,
    float px,
    float py,
    float pz)
{
    if (ipl_context_ == nullptr || control_hrtf_ref_ == nullptr || source_id == 0u)
    {
        return -1;
    }

    drain_retired();

    auto* payload = new (std::nothrow) VoicePayload();
    if (payload == nullptr)
    {
        return -2;
    }

    payload->source_id = source_id;
    payload->samples = std::move(samples);
    payload->px = px;
    payload->py = py;
    payload->pz = pz;

    control_source_pos_[0] = px;
    control_source_pos_[1] = py;
    control_source_pos_[2] = pz;
    has_control_source_pos_ = true;
    if (control_reverb_ref_.handle != nullptr && control_reverb_ref_.vtable != nullptr &&
        control_reverb_ref_.vtable->update_source_centroid != nullptr)
    {
        control_reverb_ref_.vtable->update_source_centroid(control_reverb_ref_.handle, px, py, pz);
    }

    IPLBinauralEffectSettings effectSettings{};
    effectSettings.hrtf = control_hrtf_ref_;
    if (iplBinauralEffectCreate(
            ipl_context_,
            &ipl_audio_settings_,
            &effectSettings,
            &payload->binaural_effect) != IPL_STATUS_SUCCESS)
    {
        delete payload;
        return -3;
    }

    AudioCommand cmd{};
    cmd.type = CommandType::AddVoice;
    cmd.source_id = source_id;
    cmd.voice_payload = payload;
    if (enqueue_command(cmd) != 0)
    {
        iplBinauralEffectRelease(&payload->binaural_effect);
        delete payload;
        return -4;
    }

    return 0;
}

int32_t AudioEngine::remove_source(uint32_t source_id)
{
    AudioCommand cmd{};
    cmd.type = CommandType::RemoveVoice;
    cmd.source_id = source_id;
    return enqueue_command(cmd);
}

int32_t AudioEngine::set_source_position(uint32_t source_id, float px, float py, float pz)
{
    control_source_pos_[0] = px;
    control_source_pos_[1] = py;
    control_source_pos_[2] = pz;
    has_control_source_pos_ = true;
    if (control_reverb_ref_.handle != nullptr && control_reverb_ref_.vtable != nullptr &&
        control_reverb_ref_.vtable->update_source_centroid != nullptr)
    {
        control_reverb_ref_.vtable->update_source_centroid(control_reverb_ref_.handle, px, py, pz);
    }

    AudioCommand cmd{};
    cmd.type = CommandType::SetVoicePosition;
    cmd.source_id = source_id;
    cmd.v0 = px;
    cmd.v1 = py;
    cmd.v2 = pz;
    return enqueue_command(cmd);
}

int32_t AudioEngine::set_source_gain_db(uint32_t source_id, float gain_db)
{
    AudioCommand cmd{};
    cmd.type = CommandType::SetVoiceGain;
    cmd.source_id = source_id;
    cmd.v0 = db_to_linear(gain_db);
    return enqueue_command(cmd);
}

int32_t AudioEngine::set_source_playback(
    uint32_t source_id,
    uint32_t is_playing,
    uint32_t is_muted,
    uint32_t is_solo,
    uint32_t loop)
{
    AudioCommand cmd{};
    cmd.type = CommandType::SetVoicePlayback;
    cmd.source_id = source_id;
    cmd.flags = (is_playing ? 1u : 0u) |
                (is_muted ? 2u : 0u) |
                (is_solo ? 4u : 0u) |
                (loop ? 8u : 0u);
    return enqueue_command(cmd);
}

int32_t AudioEngine::concert_play()
{
    AudioCommand cmd{};
    cmd.type = CommandType::ConcertPlay;
    return enqueue_command(cmd);
}

int32_t AudioEngine::concert_pause()
{
    AudioCommand cmd{};
    cmd.type = CommandType::ConcertPause;
    return enqueue_command(cmd);
}

int32_t AudioEngine::concert_stop()
{
    AudioCommand cmd{};
    cmd.type = CommandType::ConcertStop;
    return enqueue_command(cmd);
}

int32_t AudioEngine::concert_seek(uint64_t frame_index)
{
    AudioCommand cmd{};
    cmd.type = CommandType::ConcertSeek;
    cmd.u64 = frame_index;
    return enqueue_command(cmd);
}

uint32_t AudioEngine::get_reverb_plugin_count() const
{
    return static_cast<uint32_t>(plugin_manager_.count());
}

int32_t AudioEngine::get_reverb_plugin_info(uint32_t index, AuralizerReverbPluginInfo* out_info) const
{
    const auto* plugin = plugin_manager_.get(index);
    if (out_info == nullptr || plugin == nullptr)
    {
        return -1;
    }

    out_info->index = index;
    out_info->supports_gpu = plugin->capabilities.supports_gpu;
    out_info->supports_raytracing = plugin->capabilities.supports_raytracing;
    out_info->supports_ambisonics = plugin->capabilities.supports_ambisonics;
    out_info->supported_modes_mask = plugin->capabilities.supported_modes_mask;

    std::memset(out_info->plugin_id, 0, sizeof(out_info->plugin_id));
    std::memset(out_info->plugin_name, 0, sizeof(out_info->plugin_name));
    std::memset(out_info->plugin_version, 0, sizeof(out_info->plugin_version));

    std::strncpy(out_info->plugin_id, plugin->id.c_str(), sizeof(out_info->plugin_id) - 1u);
    std::strncpy(out_info->plugin_name, plugin->name.c_str(), sizeof(out_info->plugin_name) - 1u);
    std::strncpy(out_info->plugin_version, plugin->version.c_str(), sizeof(out_info->plugin_version) - 1u);
    return 0;
}

int32_t AudioEngine::create_reverb_binding(
    const LoadedReverbPlugin& plugin,
    uint32_t mode,
    ReverbBinding& out_binding)
{
    if (plugin.vtable == nullptr)
    {
        return -1;
    }

    const uint32_t modeBit = 1u << mode;
    uint32_t selectedMode = mode;
    if ((plugin.capabilities.supported_modes_mask & modeBit) == 0u)
    {
        selectedMode = AURALIZER_REVERB_MODE_PARAMETRIC;
    }

    const AuralizerReverbConfig cfg{
        sample_rate_,
        frame_size_,
        1u,
        selectedMode
    };

    AuralizerReverbHandle handle = nullptr;
    if (plugin.vtable->create(&cfg, &handle) != 0 || handle == nullptr)
    {
        return -2;
    }

    if (!active_sofa_path_.empty() && plugin.vtable->set_hrtf_sofa != nullptr)
    {
        plugin.vtable->set_hrtf_sofa(handle, active_sofa_path_.c_str());
    }

    if (plugin.vtable->update_listener != nullptr)
    {
        plugin.vtable->update_listener(
            handle,
            control_listener_pos_[0], control_listener_pos_[1], control_listener_pos_[2],
            control_listener_ahead_[0], control_listener_ahead_[1], control_listener_ahead_[2],
            control_listener_up_[0], control_listener_up_[1], control_listener_up_[2]);
    }

    if (cached_geometry_.valid && plugin.vtable->set_geometry != nullptr)
    {
        const AuralizerReverbGeometry geomView = build_cached_geometry_view();
        plugin.vtable->set_geometry(handle, &geomView);
    }

    if (plugin.vtable->update_source_centroid != nullptr)
    {
        const float* src = has_control_source_pos_ ? control_source_pos_ : cached_room_center_;
        plugin.vtable->update_source_centroid(handle, src[0], src[1], src[2]);
    }

    out_binding.vtable = plugin.vtable;
    out_binding.handle = handle;
    return 0;
}

AuralizerReverbGeometry AudioEngine::build_cached_geometry_view() const noexcept
{
    AuralizerReverbGeometry view{};
    view.vertices_xyz = cached_geometry_.vertices_xyz.data();
    view.vertex_count = static_cast<uint32_t>(cached_geometry_.vertices_xyz.size() / 3u);
    view.triangle_indices = cached_geometry_.triangle_indices.data();
    view.triangle_material_indices = cached_geometry_.triangle_material_indices.data();
    view.triangle_count = static_cast<uint32_t>(cached_geometry_.triangle_indices.size() / 3u);
    view.materials = cached_geometry_.materials.data();
    view.material_count = static_cast<uint32_t>(cached_geometry_.materials.size());
    view.room_volume_m3 = cached_geometry_.room_volume_m3;
    view.room_surface_area_m2 = cached_geometry_.room_surface_area_m2;
    return view;
}

int32_t AudioEngine::select_reverb_plugin(const char* plugin_id_utf8, uint32_t mode)
{
    if (plugin_id_utf8 == nullptr || plugin_id_utf8[0] == '\0')
    {
        return -1;
    }

    const auto* plugin = plugin_manager_.find_by_id(plugin_id_utf8);
    if (plugin == nullptr)
    {
        return -2;
    }

    drain_retired();

    ReverbBinding binding{};
    const int32_t createStatus = create_reverb_binding(*plugin, mode, binding);
    if (createStatus != 0)
    {
        return createStatus;
    }

    active_reverb_mode_ = mode;
    control_reverb_ref_ = binding;

    AudioCommand cmd{};
    cmd.type = CommandType::SwapReverb;
    cmd.new_reverb = binding;
    if (enqueue_command(cmd) != 0)
    {
        binding.vtable->destroy(binding.handle);
        return -3;
    }

    return 0;
}

int32_t AudioEngine::set_reverb_wet_mix(float wet_gain)
{
    has_explicit_wet_mix_ = true;
    AudioCommand cmd{};
    cmd.type = CommandType::SetReverbWetMix;
    cmd.v0 = std::clamp(wet_gain, 0.0f, 2.0f);
    return enqueue_command(cmd);
}

int32_t AudioEngine::set_room_geometry(const AuralizerReverbGeometry* geometry)
{
    if (geometry == nullptr || geometry->vertices_xyz == nullptr || geometry->vertex_count == 0u ||
        geometry->triangle_indices == nullptr || geometry->triangle_count == 0u ||
        geometry->materials == nullptr || geometry->material_count == 0u)
    {
        return -1;
    }

    cached_geometry_.vertices_xyz.assign(
        geometry->vertices_xyz,
        geometry->vertices_xyz + static_cast<std::size_t>(geometry->vertex_count) * 3u);
    cached_geometry_.triangle_indices.assign(
        geometry->triangle_indices,
        geometry->triangle_indices + static_cast<std::size_t>(geometry->triangle_count) * 3u);
    if (geometry->triangle_material_indices != nullptr)
    {
        cached_geometry_.triangle_material_indices.assign(
            geometry->triangle_material_indices,
            geometry->triangle_material_indices + geometry->triangle_count);
    }
    else
    {
        cached_geometry_.triangle_material_indices.assign(geometry->triangle_count, 0);
    }
    cached_geometry_.materials.assign(geometry->materials, geometry->materials + geometry->material_count);
    cached_geometry_.room_volume_m3 = geometry->room_volume_m3;
    cached_geometry_.room_surface_area_m2 = geometry->room_surface_area_m2;
    cached_geometry_.valid = true;

    if (geometry->vertex_count > 0u)
    {
        float minX = geometry->vertices_xyz[0];
        float minY = geometry->vertices_xyz[1];
        float minZ = geometry->vertices_xyz[2];
        float maxX = minX;
        float maxY = minY;
        float maxZ = minZ;
        for (uint32_t i = 1u; i < geometry->vertex_count; ++i)
        {
            const float x = geometry->vertices_xyz[i * 3u];
            const float y = geometry->vertices_xyz[i * 3u + 1u];
            const float z = geometry->vertices_xyz[i * 3u + 2u];
            minX = std::min(minX, x);
            minY = std::min(minY, y);
            minZ = std::min(minZ, z);
            maxX = std::max(maxX, x);
            maxY = std::max(maxY, y);
            maxZ = std::max(maxZ, z);
        }
        cached_room_center_[0] = 0.5f * (minX + maxX);
        cached_room_center_[1] = std::clamp(minY + 1.5f, minY, maxY);
        cached_room_center_[2] = 0.5f * (minZ + maxZ);
        if (!has_control_source_pos_)
        {
            control_source_pos_[0] = cached_room_center_[0];
            control_source_pos_[1] = cached_room_center_[1];
            control_source_pos_[2] = cached_room_center_[2];
        }

        if (geometry->triangle_count > 0u)
        {
            auto* roomMesh = new RoomContainmentMesh();
            roomMesh->min_bounds = IPLVector3{ minX, minY, minZ };
            roomMesh->max_bounds = IPLVector3{ maxX, maxY, maxZ };
            roomMesh->triangles.reserve(geometry->triangle_count);
            for (uint32_t t = 0u; t < geometry->triangle_count; ++t)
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

                const uint32_t v0 = static_cast<uint32_t>(i0) * 3u;
                const uint32_t v1 = static_cast<uint32_t>(i1) * 3u;
                const uint32_t v2 = static_cast<uint32_t>(i2) * 3u;
                roomMesh->triangles.push_back(RoomTriangle{
                    IPLVector3{ geometry->vertices_xyz[v0], geometry->vertices_xyz[v0 + 1u], geometry->vertices_xyz[v0 + 2u] },
                    IPLVector3{ geometry->vertices_xyz[v1], geometry->vertices_xyz[v1 + 1u], geometry->vertices_xyz[v1 + 2u] },
                    IPLVector3{ geometry->vertices_xyz[v2], geometry->vertices_xyz[v2 + 1u], geometry->vertices_xyz[v2 + 2u] },
                });
            }

            AudioCommand meshCmd{};
            meshCmd.type = CommandType::SwapRoomMesh;
            meshCmd.new_room_mesh = roomMesh;
            enqueue_command(meshCmd);
        }
    }

    if (!has_explicit_wet_mix_)
    {
        AudioCommand wetCmd{};
        wetCmd.type = CommandType::SetReverbWetMix;
        wetCmd.v0 = 0.50f;
        enqueue_command(wetCmd);
    }

    if (control_reverb_ref_.handle != nullptr && control_reverb_ref_.vtable != nullptr &&
        control_reverb_ref_.vtable->set_geometry != nullptr)
    {
        const AuralizerReverbGeometry view = build_cached_geometry_view();
        const int32_t status = control_reverb_ref_.vtable->set_geometry(control_reverb_ref_.handle, &view);
        if (control_reverb_ref_.vtable->update_source_centroid != nullptr)
        {
            control_reverb_ref_.vtable->update_source_centroid(
                control_reverb_ref_.handle,
                control_source_pos_[0],
                control_source_pos_[1],
                control_source_pos_[2]);
        }
        return status;
    }

    return 0;
}

int32_t AudioEngine::flush_reverb_simulation()
{
    if (control_reverb_ref_.handle == nullptr || control_reverb_ref_.vtable == nullptr ||
        control_reverb_ref_.vtable->flush_simulation == nullptr)
    {
        return 0;
    }

    const int32_t status = control_reverb_ref_.vtable->flush_simulation(control_reverb_ref_.handle);
    if (control_reverb_ref_.vtable->get_stats != nullptr)
    {
        AuralizerReverbStats stats{};
        control_reverb_ref_.vtable->get_stats(control_reverb_ref_.handle, &stats);
        stat_reverb_cpu_.store(stats.cpu_usage_percent, std::memory_order_relaxed);
        stat_reverb_rays_.store(stats.active_rays, std::memory_order_relaxed);
        stat_reverb_degraded_.store(stats.degraded_mode, std::memory_order_relaxed);
        stat_reverb_mode_.store(stats.active_mode, std::memory_order_relaxed);
        stat_reverb_rt60_.store(stats.estimated_rt60_mid, std::memory_order_relaxed);
    }
    return status;
}

int32_t AudioEngine::get_reverb_stats(AuralizerReverbStats* out_stats) const
{
    if (out_stats == nullptr)
    {
        return -1;
    }

    out_stats->cpu_usage_percent = stat_reverb_cpu_.load(std::memory_order_relaxed);
    out_stats->active_rays = stat_reverb_rays_.load(std::memory_order_relaxed);
    out_stats->degraded_mode = stat_reverb_degraded_.load(std::memory_order_relaxed);
    out_stats->active_mode = stat_reverb_mode_.load(std::memory_order_relaxed);
    out_stats->estimated_rt60_mid = stat_reverb_rt60_.load(std::memory_order_relaxed);
    return 0;
}

int32_t AudioEngine::render_offline(float* out_stereo_interleaved, uint32_t frame_count)
{
    if (out_stereo_interleaved == nullptr || frame_count == 0u || ipl_context_ == nullptr)
    {
        return -1;
    }

    if (audio_running_.load(std::memory_order_acquire))
    {
        return -2;
    }

    render_frames(out_stereo_interleaved, frame_count);
    drain_retired();
    return 0;
}

void AudioEngine::get_stats(AuralizerEngineStats* out_stats) const
{
    if (out_stats == nullptr)
    {
        return;
    }

    out_stats->active_voices = stat_active_voices_.load(std::memory_order_relaxed);
    out_stats->playing_voices = stat_playing_voices_.load(std::memory_order_relaxed);
    out_stats->concert_frame_cursor = stat_concert_cursor_.load(std::memory_order_relaxed);
    out_stats->dsp_load_percent = stat_dsp_load_.load(std::memory_order_relaxed);
}

int32_t AudioEngine::enqueue_command(const AudioCommand& cmd)
{
    drain_retired();
    return command_queue_.try_push(cmd) ? 0 : -10;
}

void AudioEngine::drain_retired()
{
    RetireItem item{};
    while (retire_queue_.try_pop(item))
    {
        if (item.kind == RetireItem::Kind::Voice && item.voice_payload != nullptr)
        {
            if (item.voice_payload->binaural_effect != nullptr)
            {
                iplBinauralEffectRelease(&item.voice_payload->binaural_effect);
            }
            delete item.voice_payload;
        }
        else if (item.kind == RetireItem::Kind::Hrtf && item.hrtf != nullptr)
        {
            iplHRTFRelease(&item.hrtf);
        }
        else if (item.kind == RetireItem::Kind::Reverb &&
                 item.reverb.handle != nullptr && item.reverb.vtable != nullptr)
        {
            item.reverb.vtable->destroy(item.reverb.handle);
        }
        else if (item.kind == RetireItem::Kind::RoomMesh)
        {
            delete item.room_mesh;
        }
    }
}

void AudioEngine::ma_data_callback(ma_device* device, void* output, const void* input, ma_uint32 frame_count)
{
    (void)input;
    if (device == nullptr || output == nullptr)
    {
        return;
    }

    auto* engine = static_cast<AudioEngine*>(device->pUserData);
    auto* out = static_cast<float*>(output);
    if (engine == nullptr || !engine->audio_running_.load(std::memory_order_acquire))
    {
        std::memset(out, 0, static_cast<std::size_t>(frame_count) * 2u * sizeof(float));
        return;
    }

    engine->render_frames(out, frame_count);
}

void AudioEngine::render_frames(float* out_stereo_interleaved, uint32_t frame_count)
{
    const auto tStart = std::chrono::steady_clock::now();

    std::size_t framesRemaining = frame_count;
    std::size_t outOffset = 0;

    while (framesRemaining > 0)
    {
        if (pending_read_pos_ >= pending_write_pos_)
        {
            pending_read_pos_ = 0;
            pending_write_pos_ = 0;
            render_internal_block();
            pending_write_pos_ = static_cast<std::size_t>(frame_size_);
        }

        const std::size_t available = pending_write_pos_ - pending_read_pos_;
        const std::size_t toCopy = std::min(framesRemaining, available);

        std::memcpy(
            out_stereo_interleaved + (outOffset * 2u),
            pending_stereo_.data() + (pending_read_pos_ * 2u),
            toCopy * 2u * sizeof(float));

        pending_read_pos_ += toCopy;
        outOffset += toCopy;
        framesRemaining -= toCopy;
    }

    const auto tEnd = std::chrono::steady_clock::now();
    const double elapsedUs = std::chrono::duration<double, std::micro>(tEnd - tStart).count();
    const double budgetUs = (static_cast<double>(frame_count) / static_cast<double>(sample_rate_)) * 1'000'000.0;
    const float load = budgetUs > 0.0 ? static_cast<float>((elapsedUs / budgetUs) * 100.0) : 0.0f;
    stat_dsp_load_.store(load, std::memory_order_relaxed);
}

VoiceSlot* AudioEngine::find_voice_slot(uint32_t source_id)
{
    for (auto& slot : voices_)
    {
        if (slot.active && slot.source_id == source_id)
        {
            return &slot;
        }
    }
    return nullptr;
}

void AudioEngine::process_commands()
{
    AudioCommand cmd{};
    while (command_queue_.try_pop(cmd))
    {
        switch (cmd.type)
        {
            case CommandType::AddVoice:
            {
                if (cmd.voice_payload == nullptr)
                {
                    break;
                }

                if (VoiceSlot* existing = find_voice_slot(cmd.source_id); existing != nullptr)
                {
                    RetireItem retired{};
                    retired.kind = RetireItem::Kind::Voice;
                    retired.voice_payload = existing->payload;
                    retire_queue_.try_push(retired);
                    existing->payload = cmd.voice_payload;
                    existing->cursor = concert_playing_ ? concert_frame_cursor_ : 0u;
                    existing->px = cmd.voice_payload->px;
                    existing->py = cmd.voice_payload->py;
                    existing->pz = cmd.voice_payload->pz;
                    existing->target_gain = 1.0f;
                    existing->smoothed_gain = 0.0f;
                    existing->smoothed_reverb_gain = 0.0f;
                    existing->is_playing = concert_playing_;
                    break;
                }

                bool placed = false;
                for (auto& slot : voices_)
                {
                    if (!slot.active)
                    {
                        slot.payload = cmd.voice_payload;
                        slot.source_id = cmd.source_id;
                        slot.cursor = concert_playing_ ? concert_frame_cursor_ : 0u;
                        slot.px = cmd.voice_payload->px;
                        slot.py = cmd.voice_payload->py;
                        slot.pz = cmd.voice_payload->pz;
                        slot.target_gain = 1.0f;
                        slot.smoothed_gain = 0.0f;
                        slot.smoothed_reverb_gain = 0.0f;
                        slot.active = true;
                        slot.is_playing = concert_playing_;
                        slot.is_muted = false;
                        slot.is_solo = false;
                        slot.loop = false;
                        placed = true;
                        break;
                    }
                }

                if (!placed)
                {
                    RetireItem retired{};
                    retired.kind = RetireItem::Kind::Voice;
                    retired.voice_payload = cmd.voice_payload;
                    retire_queue_.try_push(retired);
                }
                break;
            }
            case CommandType::RemoveVoice:
            {
                if (VoiceSlot* slot = find_voice_slot(cmd.source_id); slot != nullptr)
                {
                    RetireItem retired{};
                    retired.kind = RetireItem::Kind::Voice;
                    retired.voice_payload = slot->payload;
                    retire_queue_.try_push(retired);
                    *slot = VoiceSlot{};
                }
                break;
            }
            case CommandType::SetVoicePosition:
            {
                if (VoiceSlot* slot = find_voice_slot(cmd.source_id); slot != nullptr)
                {
                    slot->px = cmd.v0;
                    slot->py = cmd.v1;
                    slot->pz = cmd.v2;
                }
                break;
            }
            case CommandType::SetVoiceGain:
            {
                if (VoiceSlot* slot = find_voice_slot(cmd.source_id); slot != nullptr)
                {
                    slot->target_gain = cmd.v0;
                }
                break;
            }
            case CommandType::SetVoicePlayback:
            {
                if (VoiceSlot* slot = find_voice_slot(cmd.source_id); slot != nullptr)
                {
                    slot->is_playing = (cmd.flags & 1u) != 0u;
                    slot->is_muted = (cmd.flags & 2u) != 0u;
                    slot->is_solo = (cmd.flags & 4u) != 0u;
                    slot->loop = (cmd.flags & 8u) != 0u;
                }
                break;
            }
            case CommandType::SetListenerTransform:
            {
                listener_pos_ = IPLVector3{ cmd.v0, cmd.v1, cmd.v2 };
                listener_ahead_ = normalize_vec(
                    IPLVector3{ cmd.v3, cmd.v4, cmd.v5 },
                    IPLVector3{ 0.0f, 0.0f, -1.0f });
                listener_up_ = normalize_vec(
                    IPLVector3{ cmd.v6, cmd.v7, cmd.v8 },
                    IPLVector3{ 0.0f, 1.0f, 0.0f });

                listener_inside_room_ = is_point_inside_room(active_room_mesh_, listener_pos_);

                if (active_reverb_.handle != nullptr && active_reverb_.vtable != nullptr &&
                    active_reverb_.vtable->update_listener != nullptr)
                {
                    active_reverb_.vtable->update_listener(
                        active_reverb_.handle,
                        listener_pos_.x, listener_pos_.y, listener_pos_.z,
                        listener_ahead_.x, listener_ahead_.y, listener_ahead_.z,
                        listener_up_.x, listener_up_.y, listener_up_.z);
                }
                break;
            }
            case CommandType::SwapHrtf:
            {
                if (cmd.new_hrtf != nullptr)
                {
                    RetireItem retired{};
                    retired.kind = RetireItem::Kind::Hrtf;
                    retired.hrtf = active_hrtf_;
                    retire_queue_.try_push(retired);
                    active_hrtf_ = cmd.new_hrtf;
                }
                break;
            }
            case CommandType::SwapReverb:
            {
                if (cmd.new_reverb.handle != nullptr && cmd.new_reverb.vtable != nullptr)
                {
                    RetireItem retired{};
                    retired.kind = RetireItem::Kind::Reverb;
                    retired.reverb = active_reverb_;
                    retire_queue_.try_push(retired);
                    active_reverb_ = cmd.new_reverb;
                }
                break;
            }
            case CommandType::SwapRoomMesh:
            {
                if (active_room_mesh_ != nullptr)
                {
                    RetireItem retired{};
                    retired.kind = RetireItem::Kind::RoomMesh;
                    retired.room_mesh = active_room_mesh_;
                    retire_queue_.try_push(retired);
                }
                active_room_mesh_ = cmd.new_room_mesh;
                listener_inside_room_ = is_point_inside_room(active_room_mesh_, listener_pos_);
                break;
            }
            case CommandType::SetReverbWetMix:
            {
                reverb_wet_gain_ = cmd.v0;
                break;
            }
            case CommandType::ConcertPlay:
            {
                concert_playing_ = true;
                for (auto& slot : voices_)
                {
                    if (slot.active)
                    {
                        slot.cursor = concert_frame_cursor_;
                        slot.is_playing = true;
                    }
                }
                break;
            }
            case CommandType::ConcertPause:
            {
                concert_playing_ = false;
                for (auto& slot : voices_)
                {
                    if (slot.active)
                    {
                        slot.is_playing = false;
                    }
                }
                break;
            }
            case CommandType::ConcertStop:
            {
                concert_playing_ = false;
                concert_frame_cursor_ = 0;
                for (auto& slot : voices_)
                {
                    if (slot.active)
                    {
                        slot.is_playing = false;
                        slot.cursor = 0;
                        slot.smoothed_gain = 0.0f;
                        slot.smoothed_reverb_gain = 0.0f;
                        if (slot.payload != nullptr && slot.payload->binaural_effect != nullptr)
                        {
                            iplBinauralEffectReset(slot.payload->binaural_effect);
                        }
                    }
                }
                if (active_reverb_.handle != nullptr && active_reverb_.vtable != nullptr &&
                    active_reverb_.vtable->reset != nullptr)
                {
                    active_reverb_.vtable->reset(active_reverb_.handle);
                }
                break;
            }
            case CommandType::ConcertSeek:
            {
                concert_frame_cursor_ = cmd.u64;
                for (auto& slot : voices_)
                {
                    if (slot.active)
                    {
                        slot.cursor = cmd.u64;
                    }
                }
                break;
            }
        }
    }
}

void AudioEngine::render_internal_block()
{
    process_commands();

    std::fill(mix_left_.begin(), mix_left_.end(), 0.0f);
    std::fill(mix_right_.begin(), mix_right_.end(), 0.0f);
    std::fill(reverb_send_mono_.begin(), reverb_send_mono_.end(), 0.0f);

    bool anySolo = false;
    uint32_t activeCount = 0;
    uint32_t playingCount = 0;

    for (const auto& slot : voices_)
    {
        if (slot.active)
        {
            ++activeCount;
            if (slot.is_solo)
            {
                anySolo = true;
            }
            if (slot.is_playing)
            {
                ++playingCount;
            }
        }
    }

    float* inChannelPtr = mono_scratch_.data();
    IPLAudioBuffer inBuf{};
    inBuf.numChannels = 1;
    inBuf.numSamples = static_cast<IPLint32>(frame_size_);
    inBuf.data = &inChannelPtr;

    float* outChannelPtrs[2] = { left_scratch_.data(), right_scratch_.data() };
    IPLAudioBuffer outBuf{};
    outBuf.numChannels = 2;
    outBuf.numSamples = static_cast<IPLint32>(frame_size_);
    outBuf.data = outChannelPtrs;

    const float smoothingCoeff = 1.0f / static_cast<float>(std::min<uint32_t>(frame_size_, 128u));

    double centroidX = 0.0;
    double centroidY = 0.0;
    double centroidZ = 0.0;
    double centroidWeight = 0.0;

    for (auto& slot : voices_)
    {
        if (!slot.active || slot.payload == nullptr || slot.payload->binaural_effect == nullptr)
        {
            continue;
        }

        const bool audible = slot.is_playing && !slot.is_muted && (!anySolo || slot.is_solo);
        const auto& samples = slot.payload->samples;
        const uint64_t totalSamples = static_cast<uint64_t>(samples.size());

        if (!audible || totalSamples == 0 || (!slot.loop && slot.cursor >= totalSamples))
        {
            if (slot.is_playing && !slot.loop && slot.cursor >= totalSamples)
            {
                slot.is_playing = false;
            }
            continue;
        }

        const float dx = slot.px - listener_pos_.x;
        const float dy = slot.py - listener_pos_.y;
        const float dz = slot.pz - listener_pos_.z;
        const float dist = std::sqrt((dx * dx) + (dy * dy) + (dz * dz));
        const float distAtten = 1.0f / std::max(1.0f, dist);
        const float desiredGain = slot.target_gain * distAtten;

        centroidX += static_cast<double>(slot.px) * desiredGain;
        centroidY += static_cast<double>(slot.py) * desiredGain;
        centroidZ += static_cast<double>(slot.pz) * desiredGain;
        centroidWeight += desiredGain;

        for (uint32_t i = 0; i < frame_size_; ++i)
        {
            float s = 0.0f;
            if (slot.cursor < totalSamples)
            {
                s = samples[static_cast<std::size_t>(slot.cursor)];
                ++slot.cursor;
                if (slot.loop && slot.cursor >= totalSamples)
                {
                    slot.cursor = 0;
                }
            }

            const float roomSendScale = listener_inside_room_ ? 1.0f : 0.0f;
            const float reverbTargetGain = (slot.target_gain * roomSendScale) / std::sqrt(std::max(1.0f, dist));
            slot.smoothed_gain += (desiredGain - slot.smoothed_gain) * smoothingCoeff;
            slot.smoothed_reverb_gain += (reverbTargetGain - slot.smoothed_reverb_gain) * smoothingCoeff;
            mono_scratch_[i] = s * slot.smoothed_gain;
            reverb_send_mono_[i] += s * slot.smoothed_reverb_gain;
        }

        const IPLVector3 relDir = iplCalculateRelativeDirection(
            ipl_context_,
            IPLVector3{ slot.px, slot.py, slot.pz },
            listener_pos_,
            listener_ahead_,
            listener_up_);

        IPLBinauralEffectParams params{};
        params.direction = relDir;
        params.interpolation = IPL_HRTFINTERPOLATION_BILINEAR;
        params.spatialBlend = 1.0f;
        params.hrtf = active_hrtf_;
        params.peakDelays = nullptr;

        iplBinauralEffectApply(slot.payload->binaural_effect, &params, &inBuf, &outBuf);

        for (uint32_t i = 0; i < frame_size_; ++i)
        {
            mix_left_[i] += left_scratch_[i];
            mix_right_[i] += right_scratch_[i];
        }
    }

    if (active_reverb_.handle != nullptr && active_reverb_.vtable != nullptr && reverb_wet_gain_ > 1e-5f)
    {
        if (centroidWeight > 1e-6 && active_reverb_.vtable->update_source_centroid != nullptr)
        {
            active_reverb_.vtable->update_source_centroid(
                active_reverb_.handle,
                static_cast<float>(centroidX / centroidWeight),
                static_cast<float>(centroidY / centroidWeight),
                static_cast<float>(centroidZ / centroidWeight));
        }

        std::fill(reverb_out_stereo_.begin(), reverb_out_stereo_.end(), 0.0f);
        if (active_reverb_.vtable->process_block(
                active_reverb_.handle,
                reverb_send_mono_.data(),
                reverb_out_stereo_.data(),
                frame_size_) == 0)
        {
            for (uint32_t i = 0; i < frame_size_; ++i)
            {
                mix_left_[i] += reverb_out_stereo_[i * 2u] * reverb_wet_gain_;
                mix_right_[i] += reverb_out_stereo_[i * 2u + 1u] * reverb_wet_gain_;
            }
        }

        if (active_reverb_.vtable->get_stats != nullptr)
        {
            AuralizerReverbStats rStats{};
            active_reverb_.vtable->get_stats(active_reverb_.handle, &rStats);
            stat_reverb_cpu_.store(rStats.cpu_usage_percent, std::memory_order_relaxed);
            stat_reverb_rays_.store(rStats.active_rays, std::memory_order_relaxed);
            stat_reverb_degraded_.store(rStats.degraded_mode, std::memory_order_relaxed);
            stat_reverb_mode_.store(rStats.active_mode, std::memory_order_relaxed);
            stat_reverb_rt60_.store(rStats.estimated_rt60_mid, std::memory_order_relaxed);
        }
    }

    if (concert_playing_)
    {
        concert_frame_cursor_ += frame_size_;
    }

    const float roomGateTarget = listener_inside_room_ ? 1.0f : 0.0f;
    for (uint32_t i = 0; i < frame_size_; ++i)
    {
        smoothed_room_gate_ += (roomGateTarget - smoothed_room_gate_) * 0.02f;
        if (!listener_inside_room_ && smoothed_room_gate_ < 1e-5f)
        {
            smoothed_room_gate_ = 0.0f;
        }

        const float rawL = mix_left_[i] * smoothed_room_gate_;
        const float rawR = mix_right_[i] * smoothed_room_gate_;
        const float l = std::isfinite(rawL) ? std::tanh(rawL) : 0.0f;
        const float r = std::isfinite(rawR) ? std::tanh(rawR) : 0.0f;
        pending_stereo_[i * 2u] = l;
        pending_stereo_[i * 2u + 1u] = r;
    }

    stat_active_voices_.store(activeCount, std::memory_order_relaxed);
    stat_playing_voices_.store(playingCount, std::memory_order_relaxed);
    stat_concert_cursor_.store(concert_frame_cursor_, std::memory_order_relaxed);
}

} // namespace auralizer
