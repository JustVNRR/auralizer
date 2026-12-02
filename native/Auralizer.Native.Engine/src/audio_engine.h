#pragma once

#include "auralizer_engine_api.h"
#include "reverb_plugin_manager.h"
#include "spsc_queue.h"

#ifdef _MSC_VER
#    pragma warning(push, 0)
#endif
#include "miniaudio.h"
#include "phonon.h"
#ifdef _MSC_VER
#    pragma warning(pop)
#endif

#include <array>
#include <atomic>
#include <cstdint>
#include <string>
#include <vector>

namespace auralizer {

constexpr std::size_t kMaxVoices = 64;

struct VoicePayload
{
    uint32_t source_id = 0;
    std::vector<float> samples;
    IPLBinauralEffect binaural_effect = nullptr;
    float px = 0.0f;
    float py = 0.0f;
    float pz = -1.0f;
};

struct ReverbBinding
{
    const AuralizerReverbPluginV1* vtable = nullptr;
    AuralizerReverbHandle handle = nullptr;
};

struct CachedRoomGeometry
{
    std::vector<float> vertices_xyz;
    std::vector<int32_t> triangle_indices;
    std::vector<int32_t> triangle_material_indices;
    std::vector<AuralizerReverbMaterial> materials;
    float room_volume_m3 = 0.0f;
    float room_surface_area_m2 = 0.0f;
    bool valid = false;
};

struct RoomTriangle
{
    IPLVector3 v0{};
    IPLVector3 v1{};
    IPLVector3 v2{};
};

struct RoomContainmentMesh
{
    IPLVector3 min_bounds{};
    IPLVector3 max_bounds{};
    std::vector<RoomTriangle> triangles;
};

struct VoiceSlot
{
    VoicePayload* payload = nullptr;
    uint32_t source_id = 0;
    uint64_t cursor = 0;
    float px = 0.0f;
    float py = 0.0f;
    float pz = -1.0f;
    float target_gain = 1.0f;
    float smoothed_gain = 0.0f;
    float smoothed_reverb_gain = 0.0f;
    bool active = false;
    bool is_playing = false;
    bool is_muted = false;
    bool is_solo = false;
    bool loop = false;
};

enum class CommandType : uint8_t
{
    AddVoice = 0,
    RemoveVoice,
    SetVoicePosition,
    SetVoiceGain,
    SetVoicePlayback,
    SetListenerTransform,
    SwapHrtf,
    SwapReverb,
    SwapRoomMesh,
    SetReverbWetMix,
    ConcertPlay,
    ConcertPause,
    ConcertStop,
    ConcertSeek,
};

struct AudioCommand
{
    CommandType type = CommandType::ConcertStop;
    uint32_t source_id = 0;
    VoicePayload* voice_payload = nullptr;
    IPLHRTF new_hrtf = nullptr;
    ReverbBinding new_reverb{};
    RoomContainmentMesh* new_room_mesh = nullptr;
    float v0 = 0.0f;
    float v1 = 0.0f;
    float v2 = 0.0f;
    float v3 = 0.0f;
    float v4 = 0.0f;
    float v5 = 0.0f;
    float v6 = 0.0f;
    float v7 = 0.0f;
    float v8 = 0.0f;
    uint64_t u64 = 0;
    uint32_t flags = 0;
};

struct RetireItem
{
    enum class Kind : uint8_t
    {
        Voice = 0,
        Hrtf,
        Reverb,
        RoomMesh,
    };

    Kind kind = Kind::Voice;
    VoicePayload* voice_payload = nullptr;
    IPLHRTF hrtf = nullptr;
    ReverbBinding reverb{};
    RoomContainmentMesh* room_mesh = nullptr;
};

class AudioEngine
{
public:
    AudioEngine() = default;
    ~AudioEngine();

    AudioEngine(const AudioEngine&) = delete;
    AudioEngine& operator=(const AudioEngine&) = delete;

    int32_t initialize(uint32_t sample_rate, uint32_t frame_size);
    void shutdown();

    uint32_t get_device_count() const;
    int32_t get_device_info(uint32_t index, AuralizerAudioDeviceInfo* out_info) const;

    int32_t start_audio(int32_t device_index);
    void stop_audio();

    int32_t load_hrtf_sofa(const char* sofa_file_path_utf8);
    int32_t set_listener_transform(
        float px, float py, float pz,
        float fx, float fy, float fz,
        float ux, float uy, float uz);

    int32_t add_source_from_wav(uint32_t source_id, const char* wav_path_utf8, float px, float py, float pz);
    int32_t add_source_from_pcm(
        uint32_t source_id,
        const float* mono_samples,
        uint64_t frame_count,
        uint32_t source_sample_rate,
        float px,
        float py,
        float pz);
    int32_t remove_source(uint32_t source_id);
    int32_t set_source_position(uint32_t source_id, float px, float py, float pz);
    int32_t set_source_gain_db(uint32_t source_id, float gain_db);
    int32_t set_source_playback(
        uint32_t source_id,
        uint32_t is_playing,
        uint32_t is_muted,
        uint32_t is_solo,
        uint32_t loop);

    int32_t concert_play();
    int32_t concert_pause();
    int32_t concert_stop();
    int32_t concert_seek(uint64_t frame_index);

    uint32_t get_reverb_plugin_count() const;
    int32_t get_reverb_plugin_info(uint32_t index, AuralizerReverbPluginInfo* out_info) const;
    int32_t select_reverb_plugin(const char* plugin_id_utf8, uint32_t mode);
    int32_t set_reverb_wet_mix(float wet_gain);
    int32_t set_room_geometry(const AuralizerReverbGeometry* geometry);
    int32_t flush_reverb_simulation();
    int32_t get_reverb_stats(AuralizerReverbStats* out_stats) const;

    int32_t render_offline(float* out_stereo_interleaved, uint32_t frame_count);
    void get_stats(AuralizerEngineStats* out_stats) const;

private:
    static void ma_data_callback(ma_device* device, void* output, const void* input, ma_uint32 frame_count);

    int32_t enqueue_command(const AudioCommand& cmd);
    void drain_retired();
    int32_t add_voice_payload(
        uint32_t source_id,
        std::vector<float>&& samples,
        float px,
        float py,
        float pz);

    int32_t create_reverb_binding(
        const LoadedReverbPlugin& plugin,
        uint32_t mode,
        ReverbBinding& out_binding);
    AuralizerReverbGeometry build_cached_geometry_view() const noexcept;

    void render_frames(float* out_stereo_interleaved, uint32_t frame_count);
    void render_internal_block();
    void process_commands();
    VoiceSlot* find_voice_slot(uint32_t source_id);

    uint32_t sample_rate_ = 48000;
    uint32_t frame_size_ = 512;

    IPLContext ipl_context_ = nullptr;
    IPLAudioSettings ipl_audio_settings_{};
    IPLHRTF active_hrtf_ = nullptr;
    IPLHRTF control_hrtf_ref_ = nullptr;
    std::string active_sofa_path_;

    ReverbPluginManager plugin_manager_;
    ReverbBinding control_reverb_ref_{};
    ReverbBinding active_reverb_{};
    uint32_t active_reverb_mode_ = AURALIZER_REVERB_MODE_HYBRID;
    CachedRoomGeometry cached_geometry_;
    bool has_explicit_wet_mix_ = false;
    bool has_control_source_pos_ = false;
    float control_source_pos_[3]{ 0.0f, 1.5f, -2.0f };
    float cached_room_center_[3]{ 0.0f, 1.5f, -2.0f };
    float control_listener_pos_[3]{ 0.0f, 1.7f, 0.0f };
    float control_listener_ahead_[3]{ 0.0f, 0.0f, -1.0f };
    float control_listener_up_[3]{ 0.0f, 1.0f, 0.0f };

    ma_context ma_ctx_{};
    bool ma_ctx_initialized_ = false;
    std::vector<ma_device_info> playback_devices_;

    ma_device ma_dev_{};
    bool ma_dev_initialized_ = false;
    std::atomic<bool> audio_running_{ false };

    SpscQueue<AudioCommand, 1024> command_queue_;
    SpscQueue<RetireItem, 256> retire_queue_;

    // Audio-thread exclusive state
    std::array<VoiceSlot, kMaxVoices> voices_{};
    IPLVector3 listener_pos_{ 0.0f, 1.7f, 0.0f };
    IPLVector3 listener_ahead_{ 0.0f, 0.0f, -1.0f };
    IPLVector3 listener_up_{ 0.0f, 1.0f, 0.0f };
    RoomContainmentMesh* active_room_mesh_ = nullptr;
    bool listener_inside_room_ = true;
    float smoothed_room_gate_ = 1.0f;
    float reverb_wet_gain_ = 0.0f;

    std::vector<float> mono_scratch_;
    std::vector<float> left_scratch_;
    std::vector<float> right_scratch_;
    std::vector<float> mix_left_;
    std::vector<float> mix_right_;
    std::vector<float> reverb_send_mono_;
    std::vector<float> reverb_out_stereo_;
    std::vector<float> pending_stereo_;
    std::size_t pending_read_pos_ = 0;
    std::size_t pending_write_pos_ = 0;

    uint64_t concert_frame_cursor_ = 0;
    bool concert_playing_ = false;

    std::atomic<uint32_t> stat_active_voices_{ 0 };
    std::atomic<uint32_t> stat_playing_voices_{ 0 };
    std::atomic<uint64_t> stat_concert_cursor_{ 0 };
    std::atomic<float> stat_dsp_load_{ 0.0f };

    std::atomic<float> stat_reverb_cpu_{ 0.0f };
    std::atomic<uint32_t> stat_reverb_rays_{ 0 };
    std::atomic<uint32_t> stat_reverb_degraded_{ 0 };
    std::atomic<uint32_t> stat_reverb_mode_{ 0 };
    std::atomic<float> stat_reverb_rt60_{ 0.0f };
};

} // namespace auralizer
