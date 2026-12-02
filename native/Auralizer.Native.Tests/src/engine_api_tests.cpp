#include "CppUnitTest.h"
#include "auralizer_engine_api.h"
#include "auralizer/reverb_plugin_api.h"

#ifndef WIN32_LEAN_AND_MEAN
#    define WIN32_LEAN_AND_MEAN
#endif
#ifndef NOMINMAX
#    define NOMINMAX
#endif
#include <Windows.h>

#include <array>
#include <chrono>
#include <cmath>
#include <cstdint>
#include <filesystem>
#include <fstream>
#include <string>
#include <vector>

using namespace Microsoft::VisualStudio::CppUnitTestFramework;

namespace {

std::filesystem::path get_current_module_dir()
{
    HMODULE module = nullptr;
    GetModuleHandleExW(
        GET_MODULE_HANDLE_EX_FLAG_FROM_ADDRESS | GET_MODULE_HANDLE_EX_FLAG_UNCHANGED_REFCOUNT,
        reinterpret_cast<LPCWSTR>(&get_current_module_dir),
        &module);

    std::array<wchar_t, MAX_PATH> buffer{};
    const DWORD length = GetModuleFileNameW(module, buffer.data(), static_cast<DWORD>(buffer.size()));
    std::filesystem::path module_path(std::wstring(buffer.data(), length));
    return module_path.parent_path();
}

struct EngineGuard
{
    AuralizerEngineHandle handle = nullptr;
    ~EngineGuard()
    {
        if (handle != nullptr)
        {
            auralizer_engine_destroy(handle);
            handle = nullptr;
        }
    }
};

struct BoxGeometryData
{
    std::vector<float> vertices_xyz;
    std::vector<int32_t> triangle_indices;
    std::vector<int32_t> material_indices;
    AuralizerReverbMaterial material{};
    float volume = 0.0f;
    float area = 0.0f;
};

BoxGeometryData make_box_room(float width, float height, float depth, float alpha)
{
    BoxGeometryData data;
    const float hx = width * 0.5f;
    const float hz = depth * 0.5f;

    data.vertices_xyz = {
        -hx, 0.0f, -hz,
         hx, 0.0f, -hz,
         hx, height, -hz,
        -hx, height, -hz,
        -hx, 0.0f,  hz,
         hx, 0.0f,  hz,
         hx, height,  hz,
        -hx, height,  hz,
    };

    data.triangle_indices = {
        0, 2, 1, 0, 3, 2,
        4, 5, 6, 4, 6, 7,
        0, 1, 5, 0, 5, 4,
        3, 7, 6, 3, 6, 2,
        0, 4, 7, 0, 7, 3,
        1, 2, 6, 1, 6, 5,
    };

    data.material_indices.assign(12, 0);
    data.material.absorption[0] = alpha;
    data.material.absorption[1] = alpha;
    data.material.absorption[2] = alpha;
    data.material.scattering = 0.25f;
    data.material.transmission[0] = 0.02f;
    data.material.transmission[1] = 0.02f;
    data.material.transmission[2] = 0.02f;
    data.volume = width * height * depth;
    data.area = 2.0f * ((width * height) + (width * depth) + (height * depth));
    return data;
}

AuralizerReverbGeometry to_c_geometry(const BoxGeometryData& box)
{
    AuralizerReverbGeometry geom{};
    geom.vertices_xyz = box.vertices_xyz.data();
    geom.vertex_count = static_cast<uint32_t>(box.vertices_xyz.size() / 3u);
    geom.triangle_indices = box.triangle_indices.data();
    geom.triangle_material_indices = box.material_indices.data();
    geom.triangle_count = static_cast<uint32_t>(box.triangle_indices.size() / 3u);
    geom.materials = &box.material;
    geom.material_count = 1u;
    geom.room_volume_m3 = box.volume;
    geom.room_surface_area_m2 = box.area;
    return geom;
}

std::vector<float> make_sine_wave(float freq_hz, uint32_t sample_rate, uint32_t frames)
{
    std::vector<float> buf(frames);
    constexpr float two_pi = 6.28318530718f;
    for (uint32_t i = 0; i < frames; ++i)
    {
        buf[i] = 0.5f * std::sin(two_pi * freq_hz * static_cast<float>(i) / static_cast<float>(sample_rate));
    }
    return buf;
}

void compute_lr_rms(const std::vector<float>& stereo, double& out_left_rms, double& out_right_rms)
{
    double sumL = 0.0;
    double sumR = 0.0;
    const std::size_t frames = stereo.size() / 2u;
    for (std::size_t i = 0; i < frames; ++i)
    {
        const double l = stereo[i * 2u];
        const double r = stereo[i * 2u + 1u];
        Assert::IsTrue(std::isfinite(l) && std::isfinite(r), L"Non-finite audio sample produced.");
        sumL += l * l;
        sumR += r * r;
    }

    out_left_rms = std::sqrt(sumL / static_cast<double>(frames));
    out_right_rms = std::sqrt(sumR / static_cast<double>(frames));
}

std::filesystem::path find_legacy_sofa()
{
    auto dir = get_current_module_dir();
    while (!dir.empty())
    {
        auto candidate = dir / L"auralisateur-legacy" / L"assets" / L"hrtf" / L"hrtfGardnerDiff.sofa";
        if (std::filesystem::exists(candidate))
        {
            return candidate;
        }

        const auto parent = dir.parent_path();
        if (parent == dir)
        {
            break;
        }
        dir = parent;
    }

    return {};
}

void write_pcm16_wav(const std::filesystem::path& path, uint32_t sample_rate, const std::vector<float>& mono)
{
    const uint32_t dataBytes = static_cast<uint32_t>(mono.size() * sizeof(int16_t));
    const uint32_t riffSize = 36u + dataBytes;
    const uint16_t audioFormat = 1u;
    const uint16_t channels = 1u;
    const uint32_t byteRate = sample_rate * channels * sizeof(int16_t);
    const uint16_t blockAlign = channels * sizeof(int16_t);
    const uint16_t bitsPerSample = 16u;

    std::ofstream out(path, std::ios::binary);
    Assert::IsTrue(out.is_open(), L"Failed to open temp WAV file.");
    out.write("RIFF", 4);
    out.write(reinterpret_cast<const char*>(&riffSize), 4);
    out.write("WAVE", 4);
    out.write("fmt ", 4);
    const uint32_t fmtSize = 16u;
    out.write(reinterpret_cast<const char*>(&fmtSize), 4);
    out.write(reinterpret_cast<const char*>(&audioFormat), 2);
    out.write(reinterpret_cast<const char*>(&channels), 2);
    out.write(reinterpret_cast<const char*>(&sample_rate), 4);
    out.write(reinterpret_cast<const char*>(&byteRate), 4);
    out.write(reinterpret_cast<const char*>(&blockAlign), 2);
    out.write(reinterpret_cast<const char*>(&bitsPerSample), 2);
    out.write("data", 4);
    out.write(reinterpret_cast<const char*>(&dataBytes), 4);

    for (float s : mono)
    {
        const float clamped = s < -1.0f ? -1.0f : (s > 1.0f ? 1.0f : s);
        const auto pcm = static_cast<int16_t>(clamped * 32767.0f);
        out.write(reinterpret_cast<const char*>(&pcm), 2);
    }
}

} // namespace

namespace AuralizerNativeTests {

TEST_CLASS(EngineApiTests)
{
public:
    TEST_METHOD(EngineExposesExpectedVersionsAndName)
    {
        Assert::AreEqual(1u, auralizer_engine_get_api_version());
        Assert::AreEqual(AURALIZER_REVERB_API_VERSION, auralizer_engine_get_reverb_abi_version());
        Assert::AreEqual(std::string("AuralizerEngine"), std::string(auralizer_engine_get_build_name()));
    }

    TEST_METHOD(FdnLightPluginLoadsDynamicallyAndProcessesAudio)
    {
        const auto plugin_path = get_current_module_dir() / L"plugins" / L"reverb" / L"reverb_fdn_light.dll";
        Assert::IsTrue(std::filesystem::exists(plugin_path), L"reverb_fdn_light.dll should exist next to test binary.");

        HMODULE dll = LoadLibraryW(plugin_path.c_str());
        Assert::IsNotNull(dll, L"Failed to load reverb_fdn_light.dll.");

        const auto get_plugin = reinterpret_cast<AuralizerReverbGetPluginV1Fn>(
            GetProcAddress(dll, "auralizer_reverb_get_plugin_v1"));
        Assert::IsNotNull(reinterpret_cast<const void*>(get_plugin), L"Missing entry point auralizer_reverb_get_plugin_v1.");

        const AuralizerReverbPluginV1* plugin = get_plugin();
        Assert::IsNotNull(plugin);

        AuralizerReverbCapabilities caps{};
        plugin->get_capabilities(&caps);
        Assert::AreEqual(AURALIZER_REVERB_API_VERSION, caps.api_version);
        Assert::AreEqual(std::string("fdn_light"), std::string(caps.plugin_id));

        const AuralizerReverbConfig config{ 48000u, 512u, 1u, AURALIZER_REVERB_MODE_PARAMETRIC };
        AuralizerReverbHandle handle = nullptr;
        Assert::AreEqual(0, plugin->create(&config, &handle));
        Assert::IsNotNull(handle);

        std::vector<float> burst = make_sine_wave(440.0f, 48000u, 4096u);
        std::vector<float> stereo(4096u * 2u, 0.0f);
        Assert::AreEqual(0, plugin->process_block(handle, burst.data(), stereo.data(), 4096u));

        double rmsL = 0.0, rmsR = 0.0;
        compute_lr_rms(stereo, rmsL, rmsR);
        Assert::IsTrue(rmsL > 1e-4 && rmsR > 1e-4, L"FDN Light should produce reverberant energy.");

        plugin->reset(handle);
        plugin->destroy(handle);
        FreeLibrary(dll);
    }

    TEST_METHOD(FdnLightReverbTailReflectsRoomAbsorption)
    {
        const auto plugin_path = get_current_module_dir() / L"plugins" / L"reverb" / L"reverb_fdn_light.dll";
        HMODULE dll = LoadLibraryW(plugin_path.c_str());
        Assert::IsNotNull(dll);

        const auto get_plugin = reinterpret_cast<AuralizerReverbGetPluginV1Fn>(
            GetProcAddress(dll, "auralizer_reverb_get_plugin_v1"));
        const AuralizerReverbPluginV1* plugin = get_plugin();
        const AuralizerReverbConfig config{ 48000u, 512u, 1u, AURALIZER_REVERB_MODE_PARAMETRIC };

        AuralizerReverbHandle hallHandle = nullptr;
        AuralizerReverbHandle studioHandle = nullptr;
        Assert::AreEqual(0, plugin->create(&config, &hallHandle));
        Assert::AreEqual(0, plugin->create(&config, &studioHandle));

        const auto hallBox = make_box_room(20.0f, 15.0f, 25.0f, 0.06f);
        const auto studioBox = make_box_room(5.0f, 3.0f, 5.0f, 0.72f);
        const auto hallGeom = to_c_geometry(hallBox);
        const auto studioGeom = to_c_geometry(studioBox);

        Assert::AreEqual(0, plugin->set_geometry(hallHandle, &hallGeom));
        Assert::AreEqual(0, plugin->set_geometry(studioHandle, &studioGeom));

        AuralizerReverbStats hallStats{};
        AuralizerReverbStats studioStats{};
        plugin->get_stats(hallHandle, &hallStats);
        plugin->get_stats(studioHandle, &studioStats);
        Assert::IsTrue(hallStats.estimated_rt60_mid > studioStats.estimated_rt60_mid * 3.0f,
                       L"Hall RT60 should be significantly longer than treated studio RT60.");

        const auto burst = make_sine_wave(500.0f, 48000u, 4096u);
        const std::vector<float> silence(16384u, 0.0f);
        std::vector<float> hallOut(16384u * 2u, 0.0f);
        std::vector<float> studioOut(16384u * 2u, 0.0f);

        Assert::AreEqual(0, plugin->process_block(hallHandle, burst.data(), hallOut.data(), 4096u));
        Assert::AreEqual(0, plugin->process_block(studioHandle, burst.data(), studioOut.data(), 4096u));

        // Measure tail after silence input
        Assert::AreEqual(0, plugin->process_block(hallHandle, silence.data(), hallOut.data(), 16384u));
        Assert::AreEqual(0, plugin->process_block(studioHandle, silence.data(), studioOut.data(), 16384u));

        double hallL = 0.0, hallR = 0.0, studioL = 0.0, studioR = 0.0;
        compute_lr_rms(hallOut, hallL, hallR);
        compute_lr_rms(studioOut, studioL, studioR);
        Assert::IsTrue(hallL > studioL * 2.0, L"Hall tail energy should exceed treated studio tail.");

        plugin->destroy(hallHandle);
        plugin->destroy(studioHandle);
        FreeLibrary(dll);
    }

    TEST_METHOD(SteamAudioEmbreePluginProducesSpatialReverbTailOnRoomGeometry)
    {
        const auto plugin_path = get_current_module_dir() / L"plugins" / L"reverb" / L"reverb_steamaudio.dll";
        Assert::IsTrue(std::filesystem::exists(plugin_path), L"reverb_steamaudio.dll should exist.");

        HMODULE dll = LoadLibraryW(plugin_path.c_str());
        Assert::IsNotNull(dll);

        const auto get_plugin = reinterpret_cast<AuralizerReverbGetPluginV1Fn>(
            GetProcAddress(dll, "auralizer_reverb_get_plugin_v1"));
        Assert::IsNotNull(reinterpret_cast<const void*>(get_plugin));
        const AuralizerReverbPluginV1* plugin = get_plugin();

        AuralizerReverbCapabilities caps{};
        plugin->get_capabilities(&caps);
        Assert::AreEqual(std::string("steamaudio"), std::string(caps.plugin_id));
        Assert::AreEqual(1u, caps.supports_raytracing);
        Assert::AreEqual(1u, caps.supports_ambisonics);

        const AuralizerReverbConfig config{ 48000u, 512u, 1u, AURALIZER_REVERB_MODE_HYBRID };
        AuralizerReverbHandle handle = nullptr;
        Assert::AreEqual(0, plugin->create(&config, &handle));
        Assert::IsNotNull(handle);

        const auto box = make_box_room(14.0f, 8.0f, 18.0f, 0.12f);
        const auto geom = to_c_geometry(box);
        Assert::AreEqual(0, plugin->set_geometry(handle, &geom));
        plugin->update_listener(handle, 0.0f, 1.7f, 4.0f, 0.0f, 0.0f, -1.0f, 0.0f, 1.0f, 0.0f);
        plugin->update_source_centroid(handle, 0.0f, 1.5f, -4.0f);
        Assert::AreEqual(0, plugin->flush_simulation(handle));

        AuralizerReverbStats stats{};
        plugin->get_stats(handle, &stats);
        Assert::AreEqual(0u, stats.degraded_mode, L"Expected Embree to be active.");
        Assert::IsTrue(stats.active_rays >= 1024u);

        const auto burst = make_sine_wave(800.0f, 48000u, 2048u);
        const std::vector<float> silence(4096u, 0.0f);
        std::vector<float> out(4096u * 2u, 0.0f);

        Assert::AreEqual(0, plugin->process_block(handle, burst.data(), out.data(), 2048u));
        Assert::AreEqual(0, plugin->process_block(handle, silence.data(), out.data(), 4096u));

        double rmsL = 0.0, rmsR = 0.0;
        compute_lr_rms(out, rmsL, rmsR);
        Assert::IsTrue(rmsL > 1e-4 && rmsR > 1e-4, L"Expected non-zero Hybrid Embree reverb tail.");

        // Rapid listener movement should stay finite and stable.
        for (int step = 0; step < 5; ++step)
        {
            plugin->update_listener(
                handle,
                static_cast<float>(step) * 0.5f, 1.7f, 3.0f - static_cast<float>(step) * 0.3f,
                0.2f * static_cast<float>(step), 0.0f, -1.0f,
                0.0f, 1.0f, 0.0f);
            Assert::AreEqual(0, plugin->process_block(handle, burst.data(), out.data(), 512u));
        }

        plugin->destroy(handle);
        FreeLibrary(dll);
    }

    TEST_METHOD(EngineDiscoversAndHotSwapsReverbPluginsWithoutRecompilation)
    {
        EngineGuard engine;
        const AuralizerEngineConfig cfg{ 48000u, 512u };
        Assert::AreEqual(0, auralizer_engine_create(&cfg, &engine.handle));

        const uint32_t pluginCount = auralizer_engine_get_reverb_plugin_count(engine.handle);
        Assert::IsTrue(pluginCount >= 2u, L"Expected both fdn_light and steamaudio plugins.");

        const auto box = make_box_room(12.0f, 7.0f, 15.0f, 0.14f);
        const auto geom = to_c_geometry(box);
        Assert::AreEqual(0, auralizer_engine_set_room_geometry(engine.handle, &geom));
        Assert::AreEqual(0, auralizer_engine_set_reverb_wet_mix(engine.handle, 0.5f));

        const auto sine = make_sine_wave(440.0f, 48000u, 8192u);
        Assert::AreEqual(0, auralizer_engine_add_source_from_pcm(
            engine.handle, 1u, sine.data(), sine.size(), 48000u, 0.0f, 1.5f, -3.0f));
        Assert::AreEqual(0, auralizer_engine_concert_play(engine.handle));

        std::vector<float> out(1024u * 2u, 0.0f);
        double rmsL = 0.0, rmsR = 0.0;

        Assert::AreEqual(0, auralizer_engine_select_reverb_plugin(engine.handle, "fdn_light", AURALIZER_REVERB_MODE_PARAMETRIC));
        Assert::AreEqual(0, auralizer_engine_render_offline(engine.handle, out.data(), 1024u));
        compute_lr_rms(out, rmsL, rmsR);
        Assert::IsTrue(rmsL > 1e-3 && rmsR > 1e-3);

        Assert::AreEqual(0, auralizer_engine_select_reverb_plugin(engine.handle, "steamaudio", AURALIZER_REVERB_MODE_PARAMETRIC));
        Assert::AreEqual(0, auralizer_engine_flush_reverb_simulation(engine.handle));
        Assert::AreEqual(0, auralizer_engine_render_offline(engine.handle, out.data(), 1024u));
        compute_lr_rms(out, rmsL, rmsR);
        Assert::IsTrue(rmsL > 1e-3 && rmsR > 1e-3);

        Assert::AreEqual(0, auralizer_engine_select_reverb_plugin(engine.handle, "steamaudio", AURALIZER_REVERB_MODE_HYBRID));
        Assert::AreEqual(0, auralizer_engine_flush_reverb_simulation(engine.handle));
        Assert::AreEqual(0, auralizer_engine_render_offline(engine.handle, out.data(), 1024u));
        compute_lr_rms(out, rmsL, rmsR);
        Assert::IsTrue(rmsL > 1e-3 && rmsR > 1e-3);

        Assert::AreEqual(0, auralizer_engine_select_reverb_plugin(engine.handle, "steamaudio", AURALIZER_REVERB_MODE_CONVOLUTION));
        Assert::AreEqual(0, auralizer_engine_flush_reverb_simulation(engine.handle));
        Assert::AreEqual(0, auralizer_engine_render_offline(engine.handle, out.data(), 1024u));
        compute_lr_rms(out, rmsL, rmsR);
        Assert::IsTrue(rmsL > 1e-3 && rmsR > 1e-3);
    }

    TEST_METHOD(BinauralSpatializationProducesExpectedLeftRightIld)
    {
        EngineGuard engine;
        const AuralizerEngineConfig cfg{ 48000u, 512u };
        Assert::AreEqual(0, auralizer_engine_create(&cfg, &engine.handle));
        Assert::IsNotNull(engine.handle);

        Assert::AreEqual(0, auralizer_engine_set_listener_transform(
            engine.handle, 0.0f, 0.0f, 0.0f, 0.0f, 0.0f, -1.0f, 0.0f, 1.0f, 0.0f));

        const auto sine = make_sine_wave(1000.0f, 48000u, 8192u);
        Assert::AreEqual(0, auralizer_engine_add_source_from_pcm(
            engine.handle, 1u, sine.data(), sine.size(), 48000u, -3.0f, 0.0f, 0.0f));
        Assert::AreEqual(0, auralizer_engine_set_source_playback(engine.handle, 1u, 1u, 0u, 0u, 1u));

        std::vector<float> outLeft(2048u * 2u, 0.0f);
        Assert::AreEqual(0, auralizer_engine_render_offline(engine.handle, outLeft.data(), 2048u));

        double leftRms = 0.0;
        double rightRms = 0.0;
        compute_lr_rms(outLeft, leftRms, rightRms);
        Assert::IsTrue(leftRms > rightRms * 1.2, L"Expected louder left channel for source on the left.");

        Assert::AreEqual(0, auralizer_engine_set_source_position(engine.handle, 1u, 3.0f, 0.0f, 0.0f));
        std::vector<float> outRight(2048u * 2u, 0.0f);
        Assert::AreEqual(0, auralizer_engine_render_offline(engine.handle, outRight.data(), 2048u));
        compute_lr_rms(outRight, leftRms, rightRms);
        Assert::IsTrue(rightRms > leftRms * 1.2, L"Expected louder right channel for source on the right.");
    }

    TEST_METHOD(ConcertModeSynchronizesMultipleSourcesSampleAccurately)
    {
        EngineGuard singleEngine;
        EngineGuard dualEngine;
        const AuralizerEngineConfig cfg{ 48000u, 512u };
        Assert::AreEqual(0, auralizer_engine_create(&cfg, &singleEngine.handle));
        Assert::AreEqual(0, auralizer_engine_create(&cfg, &dualEngine.handle));

        const auto sine = make_sine_wave(440.0f, 48000u, 4096u);
        Assert::AreEqual(0, auralizer_engine_add_source_from_pcm(
            singleEngine.handle, 1u, sine.data(), sine.size(), 48000u, 0.0f, 0.0f, -2.0f));
        Assert::AreEqual(0, auralizer_engine_add_source_from_pcm(
            dualEngine.handle, 1u, sine.data(), sine.size(), 48000u, 0.0f, 0.0f, -2.0f));
        Assert::AreEqual(0, auralizer_engine_add_source_from_pcm(
            dualEngine.handle, 2u, sine.data(), sine.size(), 48000u, 0.0f, 0.0f, -2.0f));

        Assert::AreEqual(0, auralizer_engine_concert_play(singleEngine.handle));
        Assert::AreEqual(0, auralizer_engine_concert_play(dualEngine.handle));

        std::vector<float> outSingle(1024u * 2u, 0.0f);
        std::vector<float> outDual(1024u * 2u, 0.0f);
        Assert::AreEqual(0, auralizer_engine_render_offline(singleEngine.handle, outSingle.data(), 1024u));
        Assert::AreEqual(0, auralizer_engine_render_offline(dualEngine.handle, outDual.data(), 1024u));

        double sL = 0.0, sR = 0.0, dL = 0.0, dR = 0.0;
        compute_lr_rms(outSingle, sL, sR);
        compute_lr_rms(outDual, dL, dR);
        Assert::IsTrue(dL > sL * 1.5, L"Two synchronized identical sources should add constructively.");

        AuralizerEngineStats stats{};
        Assert::AreEqual(0, auralizer_engine_get_stats(dualEngine.handle, &stats));
        Assert::AreEqual(2u, stats.active_voices);
        Assert::AreEqual(2u, stats.playing_voices);
        Assert::AreEqual<uint64_t>(1024u, stats.concert_frame_cursor);

        Assert::AreEqual(0, auralizer_engine_concert_stop(dualEngine.handle));
        std::vector<float> silence(512u * 2u, 0.0f);
        Assert::AreEqual(0, auralizer_engine_render_offline(dualEngine.handle, silence.data(), 512u));
        compute_lr_rms(silence, dL, dR);
        Assert::IsTrue(dL < 1e-6 && dR < 1e-6, L"Expected silence after concert_stop.");
    }

    TEST_METHOD(HotSwappingHrtfDoesNotCrashOrProduceNaN)
    {
        EngineGuard engine;
        const AuralizerEngineConfig cfg{ 48000u, 512u };
        Assert::AreEqual(0, auralizer_engine_create(&cfg, &engine.handle));

        const auto sine = make_sine_wave(660.0f, 48000u, 8192u);
        Assert::AreEqual(0, auralizer_engine_add_source_from_pcm(
            engine.handle, 1u, sine.data(), sine.size(), 48000u, 1.5f, 1.7f, -2.0f));
        Assert::AreEqual(0, auralizer_engine_concert_play(engine.handle));

        std::vector<float> buf(1024u * 2u, 0.0f);
        Assert::AreEqual(0, auralizer_engine_render_offline(engine.handle, buf.data(), 1024u));

        const auto sofa = find_legacy_sofa();
        if (!sofa.empty())
        {
            const auto u8 = sofa.u8string();
            const std::string utf8(reinterpret_cast<const char*>(u8.data()), u8.size());
            Assert::AreEqual(0, auralizer_engine_load_hrtf_sofa(engine.handle, utf8.c_str()));
        }
        else
        {
            Assert::AreEqual(0, auralizer_engine_load_hrtf_sofa(engine.handle, nullptr));
        }

        Assert::AreEqual(0, auralizer_engine_render_offline(engine.handle, buf.data(), 1024u));
        double rmsL = 0.0, rmsR = 0.0;
        compute_lr_rms(buf, rmsL, rmsR);
        Assert::IsTrue(rmsL > 1e-4 && rmsR > 1e-4);
    }

    TEST_METHOD(WavSourceDecodingAndResamplingProducesAudio)
    {
        const auto tempWav = std::filesystem::temp_directory_path() / L"auralizer_test_44100.wav";
        const auto sine44 = make_sine_wave(500.0f, 44100u, 4410u);
        write_pcm16_wav(tempWav, 44100u, sine44);

        EngineGuard engine;
        const AuralizerEngineConfig cfg{ 48000u, 512u };
        Assert::AreEqual(0, auralizer_engine_create(&cfg, &engine.handle));

        const auto u8 = tempWav.u8string();
        const std::string utf8(reinterpret_cast<const char*>(u8.data()), u8.size());
        const int32_t addResult = auralizer_engine_add_source_from_wav(engine.handle, 10u, utf8.c_str(), -1.0f, 1.7f, -2.0f);
        std::filesystem::remove(tempWav);
        Assert::AreEqual(0, addResult);

        Assert::AreEqual(0, auralizer_engine_concert_play(engine.handle));
        std::vector<float> out(1024u * 2u, 0.0f);
        Assert::AreEqual(0, auralizer_engine_render_offline(engine.handle, out.data(), 1024u));

        double rmsL = 0.0, rmsR = 0.0;
        compute_lr_rms(out, rmsL, rmsR);
        Assert::IsTrue(rmsL > 1e-3 && rmsR > 1e-3);
    }

    TEST_METHOD(Bruckner39SourcesRealTimeBudgetSustained)
    {
        EngineGuard engine;
        const AuralizerEngineConfig cfg{ 48000u, 512u };
        Assert::AreEqual(0, auralizer_engine_create(&cfg, &engine.handle));

        const auto hall = make_box_room(47.0f, 17.5f, 19.0f, 0.16f);
        const auto geom = to_c_geometry(hall);
        Assert::AreEqual(0, auralizer_engine_set_room_geometry(engine.handle, &geom));
        Assert::AreEqual(0, auralizer_engine_select_reverb_plugin(engine.handle, "steamaudio", AURALIZER_REVERB_MODE_HYBRID));
        Assert::AreEqual(0, auralizer_engine_set_reverb_wet_mix(engine.handle, 0.35f));

        Assert::AreEqual(0, auralizer_engine_set_listener_transform(
            engine.handle, 0.0f, 1.7f, 4.0f, 0.0f, 0.0f, -1.0f, 0.0f, 1.0f, 0.0f));

        const auto tone = make_sine_wave(330.0f, 48000u, 4800u);
        for (uint32_t i = 0; i < 39u; ++i)
        {
            const float angle = -1.2f + (2.4f * static_cast<float>(i) / 38.0f);
            const float radius = 3.0f + (static_cast<float>(i % 4u) * 1.4f);
            const float sx = radius * std::sin(angle);
            const float sz = 4.0f - (radius * std::cos(angle));
            Assert::AreEqual(0, auralizer_engine_add_source_from_pcm(
                engine.handle, 1u + i, tone.data(), tone.size(), 48000u, sx, 1.2f, sz));
            Assert::AreEqual(0, auralizer_engine_set_source_gain_db(engine.handle, 1u + i, -12.0f));
            Assert::AreEqual(0, auralizer_engine_set_source_playback(engine.handle, 1u + i, 0u, 0u, 0u, 1u));
        }

        Assert::AreEqual(0, auralizer_engine_flush_reverb_simulation(engine.handle));
        Assert::AreEqual(0, auralizer_engine_concert_play(engine.handle));

        constexpr uint32_t kBlocks = 160u;
        constexpr uint32_t kBlockFrames = 512u;
        std::vector<float> blockOut(static_cast<std::size_t>(kBlockFrames) * 2u, 0.0f);
        double energySum = 0.0;

        const auto tStart = std::chrono::steady_clock::now();
        for (uint32_t b = 0; b < kBlocks; ++b)
        {
            Assert::AreEqual(0, auralizer_engine_render_offline(engine.handle, blockOut.data(), kBlockFrames));
            for (const float sample : blockOut)
            {
                Assert::IsTrue(std::isfinite(sample), L"Non-finite audio sample in 39-voice render.");
                energySum += static_cast<double>(sample) * static_cast<double>(sample);
            }
        }
        const auto tEnd = std::chrono::steady_clock::now();
        const double renderedMs = (static_cast<double>(kBlocks) * static_cast<double>(kBlockFrames) / 48000.0) * 1000.0;
        const double elapsedMs = std::chrono::duration<double, std::milli>(tEnd - tStart).count();

        Assert::IsTrue(energySum > 1.0, L"39-source concert output should produce audible signal.");
        Assert::IsTrue(elapsedMs < renderedMs * 0.85, L"39-source render exceeded real-time budget ratio (0.85).");

        AuralizerEngineStats stats{};
        auralizer_engine_get_stats(engine.handle, &stats);
        Assert::AreEqual(39u, stats.active_voices);
        Assert::AreEqual(39u, stats.playing_voices);
    }

    TEST_METHOD(ListenerOutsideRoomProducesSilenceAndReEnteringRestoresAudio)
    {
        EngineGuard engine;
        const AuralizerEngineConfig cfg{ 48000u, 512u };
        Assert::AreEqual(0, auralizer_engine_create(&cfg, &engine.handle));
        Assert::IsNotNull(engine.handle);

        const auto box = make_box_room(12.0f, 5.0f, 12.0f, 0.15f);
        const auto geom = to_c_geometry(box);
        Assert::AreEqual(0, auralizer_engine_select_reverb_plugin(engine.handle, "steamaudio", AURALIZER_REVERB_MODE_HYBRID));
        Assert::AreEqual(0, auralizer_engine_set_room_geometry(engine.handle, &geom));
        Assert::AreEqual(0, auralizer_engine_set_reverb_wet_mix(engine.handle, 0.5f));

        const auto sine = make_sine_wave(440.0f, 48000u, 8192u);
        Assert::AreEqual(0, auralizer_engine_add_source_from_pcm(
            engine.handle, 1u, sine.data(), sine.size(), 48000u, 0.0f, 1.7f, -2.0f));
        Assert::AreEqual(0, auralizer_engine_set_source_playback(engine.handle, 1u, 1u, 0u, 0u, 1u));

        Assert::AreEqual(0, auralizer_engine_set_listener_transform(
            engine.handle, 0.0f, 1.7f, 0.0f, 0.0f, 0.0f, -1.0f, 0.0f, 1.0f, 0.0f));
        std::vector<float> out(1024u * 2u, 0.0f);
        Assert::AreEqual(0, auralizer_engine_render_offline(engine.handle, out.data(), 1024u));
        double rmsL = 0.0, rmsR = 0.0;
        compute_lr_rms(out, rmsL, rmsR);
        Assert::IsTrue(rmsL > 1e-3 && rmsR > 1e-3, L"Expected audible sound inside room.");

        Assert::AreEqual(0, auralizer_engine_set_listener_transform(
            engine.handle, 25.0f, 1.7f, 0.0f, 0.0f, 0.0f, -1.0f, 0.0f, 1.0f, 0.0f));
        Assert::AreEqual(0, auralizer_engine_render_offline(engine.handle, out.data(), 1024u));
        Assert::AreEqual(0, auralizer_engine_render_offline(engine.handle, out.data(), 1024u));
        compute_lr_rms(out, rmsL, rmsR);
        Assert::IsTrue(rmsL < 1e-6 && rmsR < 1e-6, L"Expected silence once listener exits room.");

        Assert::AreEqual(0, auralizer_engine_set_listener_transform(
            engine.handle, 0.0f, 1.7f, 0.0f, 0.0f, 0.0f, -1.0f, 0.0f, 1.0f, 0.0f));
        Assert::AreEqual(0, auralizer_engine_render_offline(engine.handle, out.data(), 1024u));
        compute_lr_rms(out, rmsL, rmsR);
        Assert::IsTrue(rmsL > 1e-3 && rmsR > 1e-3, L"Expected audio to resume after re-entering room.");
    }
};

} // namespace AuralizerNativeTests
