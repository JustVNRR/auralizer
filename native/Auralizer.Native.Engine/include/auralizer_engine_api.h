#ifndef AURALIZER_ENGINE_API_H
#define AURALIZER_ENGINE_API_H

#include <stdint.h>

#ifdef __cplusplus
extern "C" {
#endif

#if defined(_WIN32)
#    if defined(AURALIZER_ENGINE_EXPORTS)
#        define AURALIZER_ENGINE_API __declspec(dllexport)
#    else
#        define AURALIZER_ENGINE_API __declspec(dllimport)
#    endif
#else
#    define AURALIZER_ENGINE_API __attribute__((visibility("default")))
#endif

AURALIZER_ENGINE_API uint32_t auralizer_engine_get_api_version(void);
AURALIZER_ENGINE_API uint32_t auralizer_engine_get_reverb_abi_version(void);
AURALIZER_ENGINE_API const char* auralizer_engine_get_build_name(void);

#ifdef __cplusplus
}
#endif

#endif // AURALIZER_ENGINE_API_H
