#include "reverb_plugin_manager.h"

#include <filesystem>

namespace auralizer {
namespace {

std::filesystem::path get_engine_module_dir()
{
    HMODULE module = nullptr;
    GetModuleHandleExW(
        GET_MODULE_HANDLE_EX_FLAG_FROM_ADDRESS | GET_MODULE_HANDLE_EX_FLAG_UNCHANGED_REFCOUNT,
        reinterpret_cast<LPCWSTR>(&get_engine_module_dir),
        &module);

    std::wstring buffer(MAX_PATH, L'\0');
    const DWORD len = GetModuleFileNameW(module, buffer.data(), static_cast<DWORD>(buffer.size()));
    buffer.resize(len);
    return std::filesystem::path(buffer).parent_path();
}

} // namespace

ReverbPluginManager::~ReverbPluginManager()
{
    unload_all();
}

void ReverbPluginManager::discover_near_engine()
{
    unload_all();

    const auto pluginsDir = get_engine_module_dir() / L"plugins" / L"reverb";
    std::error_code ec;
    if (!std::filesystem::exists(pluginsDir, ec))
    {
        return;
    }

    for (const auto& entry : std::filesystem::directory_iterator(pluginsDir, ec))
    {
        if (ec || !entry.is_regular_file())
        {
            continue;
        }

        const auto& path = entry.path();
        if (path.extension() != L".dll")
        {
            continue;
        }

        HMODULE mod = LoadLibraryW(path.c_str());
        if (mod == nullptr)
        {
            continue;
        }

        const auto getter = reinterpret_cast<AuralizerReverbGetPluginV1Fn>(
            GetProcAddress(mod, "auralizer_reverb_get_plugin_v1"));
        if (getter == nullptr)
        {
            FreeLibrary(mod);
            continue;
        }

        const AuralizerReverbPluginV1* vtable = getter();
        if (vtable == nullptr || vtable->get_capabilities == nullptr ||
            vtable->create == nullptr || vtable->destroy == nullptr ||
            vtable->process_block == nullptr)
        {
            FreeLibrary(mod);
            continue;
        }

        AuralizerReverbCapabilities caps{};
        vtable->get_capabilities(&caps);
        if (caps.api_version != AURALIZER_REVERB_API_VERSION ||
            caps.plugin_id == nullptr || caps.plugin_id[0] == '\0')
        {
            FreeLibrary(mod);
            continue;
        }

        LoadedReverbPlugin loaded{};
        loaded.id = caps.plugin_id;
        loaded.name = caps.plugin_name != nullptr ? caps.plugin_name : loaded.id;
        loaded.version = caps.plugin_version != nullptr ? caps.plugin_version : "0.0.0";
        loaded.dll_path = path.wstring();
        loaded.module = mod;
        loaded.capabilities = caps;
        loaded.vtable = vtable;

        plugins_.push_back(std::move(loaded));
    }
}

void ReverbPluginManager::unload_all()
{
    for (auto& plugin : plugins_)
    {
        if (plugin.module != nullptr)
        {
            FreeLibrary(plugin.module);
            plugin.module = nullptr;
        }
    }
    plugins_.clear();
}

const LoadedReverbPlugin* ReverbPluginManager::get(std::size_t index) const noexcept
{
    return index < plugins_.size() ? &plugins_[index] : nullptr;
}

const LoadedReverbPlugin* ReverbPluginManager::find_by_id(const std::string& plugin_id) const noexcept
{
    for (const auto& plugin : plugins_)
    {
        if (plugin.id == plugin_id)
        {
            return &plugin;
        }
    }
    return nullptr;
}

const LoadedReverbPlugin* ReverbPluginManager::find_preferred() const noexcept
{
    if (const auto* steam = find_by_id("steamaudio"); steam != nullptr)
    {
        return steam;
    }
    if (const auto* fdn = find_by_id("fdn_light"); fdn != nullptr)
    {
        return fdn;
    }
    return plugins_.empty() ? nullptr : &plugins_.front();
}

} // namespace auralizer
