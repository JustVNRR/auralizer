#include "auralizer_engine_api.h"
#include "auralizer/reverb_plugin_api.h"

extern "C" {

uint32_t auralizer_engine_get_api_version(void)
{
    return 1u;
}

uint32_t auralizer_engine_get_reverb_abi_version(void)
{
    return AURALIZER_REVERB_API_VERSION;
}

const char* auralizer_engine_get_build_name(void)
{
    return "AuralizerEngine";
}

}
