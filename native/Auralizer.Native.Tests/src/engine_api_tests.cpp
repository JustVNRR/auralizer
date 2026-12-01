#include "CppUnitTest.h"
#include "auralizer_engine_api.h"
#include "auralizer/reverb_plugin_api.h"

#ifndef WIN32_LEAN_AND_MEAN
#define WIN32_LEAN_AND_MEAN
#endif
#include <Windows.h>

#include <array>
#include <filesystem>
#include <string>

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
};

} // namespace AuralizerNativeTests
