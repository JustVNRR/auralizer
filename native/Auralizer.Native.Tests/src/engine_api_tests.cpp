#include "CppUnitTest.h"
#include "auralizer_engine_api.h"
#include "auralizer/reverb_plugin_api.h"

#ifndef WIN32_LEAN_AND_MEAN
#    define WIN32_LEAN_AND_MEAN
#endif
#include <Windows.h>

#include <array>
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
        Assert::AreEqual(std::string("FDN Light"), std::string(caps.plugin_name));

        const AuralizerReverbConfig config{ 48000u, 256u, 1u };
        AuralizerReverbHandle handle = nullptr;
        Assert::AreEqual(0, plugin->create(&config, &handle));
        Assert::IsNotNull(handle);

        const std::array<float, 4> mono{ 0.25f, -0.5f, 0.75f, 0.0f };
        std::array<float, 8> stereo{};
        Assert::AreEqual(0, plugin->process_block(handle, mono.data(), stereo.data(), 4u));
        Assert::AreEqual(0.25f, stereo[0]);
        Assert::AreEqual(0.25f, stereo[1]);
        Assert::AreEqual(-0.5f, stereo[2]);
        Assert::AreEqual(-0.5f, stereo[3]);

        plugin->reset(handle);
        plugin->destroy(handle);
        FreeLibrary(dll);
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
};

} // namespace AuralizerNativeTests
