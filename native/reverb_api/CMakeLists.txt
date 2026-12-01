cmake_minimum_required(VERSION 3.24)
project(AuralizerReverbApi LANGUAGES C CXX)

add_library(auralizer_reverb_api INTERFACE)
add_library(Auralizer::ReverbApi ALIAS auralizer_reverb_api)

target_include_directories(auralizer_reverb_api
    INTERFACE
        $<BUILD_INTERFACE:${CMAKE_CURRENT_SOURCE_DIR}/include>
        $<INSTALL_INTERFACE:include>
)

target_compile_features(auralizer_reverb_api INTERFACE cxx_std_20)
