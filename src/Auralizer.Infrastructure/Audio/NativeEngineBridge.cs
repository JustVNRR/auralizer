using System.Runtime.InteropServices;
using Auralizer.Application.Ports;

namespace Auralizer.Infrastructure.Audio;

public sealed partial class NativeEngineBridge : IAudioEnginePort
{
    private const string EngineLibraryName = "AuralizerEngine";

    public uint GetApiVersion() => auralizer_engine_get_api_version();

    public uint GetReverbAbiVersion() => auralizer_engine_get_reverb_abi_version();

    public string GetEngineName()
    {
        nint ptr = auralizer_engine_get_build_name();
        return Marshal.PtrToStringUTF8(ptr) ?? string.Empty;
    }

    [LibraryImport(EngineLibraryName)]
    [UnmanagedCallConv(CallConvs = [typeof(System.Runtime.CompilerServices.CallConvCdecl)])]
    private static partial uint auralizer_engine_get_api_version();

    [LibraryImport(EngineLibraryName)]
    [UnmanagedCallConv(CallConvs = [typeof(System.Runtime.CompilerServices.CallConvCdecl)])]
    private static partial uint auralizer_engine_get_reverb_abi_version();

    [LibraryImport(EngineLibraryName)]
    [UnmanagedCallConv(CallConvs = [typeof(System.Runtime.CompilerServices.CallConvCdecl)])]
    private static partial nint auralizer_engine_get_build_name();
}
