#pragma once

#include "auralizer/reverb_plugin_api.h"

#ifndef WIN32_LEAN_AND_MEAN
#    define WIN32_LEAN_AND_MEAN
#endif
#ifndef NOMINMAX
#    define NOMINMAX
#endif
#include <Windows.h>

#include <cstdint>
#include <string>
#include <vector>

namespace auralizer {

struct LoadedReverbPlugin
{
    std::string id;
    std::string name;
    std::string version;
    std::wstring dll_path;
    HMODULE module = nullptr;
    AuralizerReverbCapabilities capabilities{};
    const AuralizerReverbPluginV1* vtable = nullptr;
};

class ReverbPluginManager
{
public:
    ReverbPluginManager() = default;
    ~ReverbPluginManager();

    ReverbPluginManager(const ReverbPluginManager&) = delete;
    ReverbPluginManager& operator=(const ReverbPluginManager&) = delete;

    void discover_near_engine();
    void unload_all();

    std::size_t count() const noexcept { return plugins_.size(); }
    const LoadedReverbPlugin* get(std::size_t index) const noexcept;
    const LoadedReverbPlugin* find_by_id(const std::string& plugin_id) const noexcept;
    const LoadedReverbPlugin* find_preferred() const noexcept;

private:
    std::vector<LoadedReverbPlugin> plugins_;
};

} // namespace auralizer
