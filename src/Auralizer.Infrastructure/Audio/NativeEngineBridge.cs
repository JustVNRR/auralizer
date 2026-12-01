using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Auralizer.Application.Ports;
using Auralizer.Domain.ValueObjects;

namespace Auralizer.Infrastructure.Audio;

public sealed unsafe partial class NativeEngineBridge : IAudioEnginePort
{
    private const string EngineLibraryName = "AuralizerEngine";

    private nint _engineHandle;
    private bool _disposed;

    public uint GetApiVersion() => auralizer_engine_get_api_version();

    public uint GetReverbAbiVersion() => auralizer_engine_get_reverb_abi_version();

    public string GetEngineName()
    {
        nint ptr = auralizer_engine_get_build_name();
        return Marshal.PtrToStringUTF8(ptr) ?? string.Empty;
    }

    public void Initialize(uint sampleRate = 48000, uint frameSize = 512)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);

        if (_engineHandle != nint.Zero)
        {
            auralizer_engine_destroy(_engineHandle);
            _engineHandle = nint.Zero;
        }

        NativeEngineConfig config = new()
        {
            SampleRate = sampleRate,
            FrameSize = frameSize,
        };

        nint handle = nint.Zero;
        int status = auralizer_engine_create(&config, &handle);
        EnsureSuccess(status, nameof(Initialize));
        _engineHandle = handle;
    }

    public IReadOnlyList<AudioDeviceDescriptor> GetOutputDevices()
    {
        nint handle = EnsureInitialized();
        uint count = auralizer_engine_get_device_count(handle);
        List<AudioDeviceDescriptor> devices = new((int)count);

        for (uint i = 0; i < count; i++)
        {
            NativeAudioDeviceInfo info = default;
            if (auralizer_engine_get_device_info(handle, i, &info) == 0)
            {
                string name = Marshal.PtrToStringUTF8((nint)info.Name) ?? string.Empty;
                devices.Add(new AudioDeviceDescriptor(info.Index, name, info.IsDefault != 0));
            }
        }

        return devices;
    }

    public void StartAudio(int deviceIndex = -1)
    {
        nint handle = EnsureInitialized();
        EnsureSuccess(auralizer_engine_start_audio(handle, deviceIndex), nameof(StartAudio));
    }

    public void StopAudio()
    {
        if (_engineHandle != nint.Zero)
        {
            auralizer_engine_stop_audio(_engineHandle);
        }
    }

    public void LoadHrtfSofa(string? sofaFilePath)
    {
        nint handle = EnsureInitialized();
        EnsureSuccess(auralizer_engine_load_hrtf_sofa(handle, sofaFilePath), nameof(LoadHrtfSofa));
    }

    public void SetListenerTransform(Transform3D transform)
    {
        nint handle = EnsureInitialized();
        Transform3D norm = transform.Normalized();
        EnsureSuccess(
            auralizer_engine_set_listener_transform(
                handle,
                norm.Position.X, norm.Position.Y, norm.Position.Z,
                norm.Forward.X, norm.Forward.Y, norm.Forward.Z,
                norm.Up.X, norm.Up.Y, norm.Up.Z),
            nameof(SetListenerTransform));
    }

    public void AddSourceFromWav(uint sourceId, string wavFilePath, Vector3D position)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(wavFilePath);
        nint handle = EnsureInitialized();
        EnsureSuccess(
            auralizer_engine_add_source_from_wav(handle, sourceId, wavFilePath, position.X, position.Y, position.Z),
            nameof(AddSourceFromWav));
    }

    public void AddSourceFromPcm(
        uint sourceId,
        ReadOnlySpan<float> monoSamples,
        uint sampleRate,
        Vector3D position)
    {
        if (monoSamples.IsEmpty)
        {
            throw new ArgumentException("Le tampon PCM ne peut pas être vide.", nameof(monoSamples));
        }

        nint handle = EnsureInitialized();
        fixed (float* ptr = monoSamples)
        {
            EnsureSuccess(
                auralizer_engine_add_source_from_pcm(
                    handle,
                    sourceId,
                    ptr,
                    (ulong)monoSamples.Length,
                    sampleRate,
                    position.X,
                    position.Y,
                    position.Z),
                nameof(AddSourceFromPcm));
        }
    }

    public void RemoveSource(uint sourceId)
    {
        nint handle = EnsureInitialized();
        EnsureSuccess(auralizer_engine_remove_source(handle, sourceId), nameof(RemoveSource));
    }

    public void SetSourcePosition(uint sourceId, Vector3D position)
    {
        nint handle = EnsureInitialized();
        EnsureSuccess(
            auralizer_engine_set_source_position(handle, sourceId, position.X, position.Y, position.Z),
            nameof(SetSourcePosition));
    }

    public void SetSourceGainDb(uint sourceId, float gainDb)
    {
        nint handle = EnsureInitialized();
        EnsureSuccess(auralizer_engine_set_source_gain_db(handle, sourceId, gainDb), nameof(SetSourceGainDb));
    }

    public void SetSourcePlayback(uint sourceId, bool isPlaying, bool isMuted, bool isSolo, bool loopPlayback)
    {
        nint handle = EnsureInitialized();
        EnsureSuccess(
            auralizer_engine_set_source_playback(
                handle,
                sourceId,
                isPlaying ? 1u : 0u,
                isMuted ? 1u : 0u,
                isSolo ? 1u : 0u,
                loopPlayback ? 1u : 0u),
            nameof(SetSourcePlayback));
    }

    public void ConcertPlay()
    {
        nint handle = EnsureInitialized();
        EnsureSuccess(auralizer_engine_concert_play(handle), nameof(ConcertPlay));
    }

    public void ConcertPause()
    {
        nint handle = EnsureInitialized();
        EnsureSuccess(auralizer_engine_concert_pause(handle), nameof(ConcertPause));
    }

    public void ConcertStop()
    {
        nint handle = EnsureInitialized();
        EnsureSuccess(auralizer_engine_concert_stop(handle), nameof(ConcertStop));
    }

    public void ConcertSeek(ulong frameIndex)
    {
        nint handle = EnsureInitialized();
        EnsureSuccess(auralizer_engine_concert_seek(handle, frameIndex), nameof(ConcertSeek));
    }

    public void RenderOffline(Span<float> stereoInterleavedBuffer, uint frameCount)
    {
        if (stereoInterleavedBuffer.Length < (int)(frameCount * 2))
        {
            throw new ArgumentException("Tampon stéréo trop petit pour le nombre de frames demandé.", nameof(stereoInterleavedBuffer));
        }

        nint handle = EnsureInitialized();
        fixed (float* ptr = stereoInterleavedBuffer)
        {
            EnsureSuccess(auralizer_engine_render_offline(handle, ptr, frameCount), nameof(RenderOffline));
        }
    }

    public AudioEngineStats GetStats()
    {
        nint handle = EnsureInitialized();
        NativeEngineStats stats = default;
        EnsureSuccess(auralizer_engine_get_stats(handle, &stats), nameof(GetStats));
        return new AudioEngineStats(
            stats.ActiveVoices,
            stats.PlayingVoices,
            stats.ConcertFrameCursor,
            stats.DspLoadPercent);
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        if (_engineHandle != nint.Zero)
        {
            auralizer_engine_destroy(_engineHandle);
            _engineHandle = nint.Zero;
        }
    }

    private nint EnsureInitialized()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (_engineHandle == nint.Zero)
        {
            throw new InvalidOperationException("Le moteur audio doit être initialisé avant utilisation.");
        }

        return _engineHandle;
    }

    private static void EnsureSuccess(int status, string operation)
    {
        if (status != 0)
        {
            throw new InvalidOperationException($"Échec moteur natif '{operation}' (code {status}).");
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct NativeEngineConfig
    {
        public uint SampleRate;
        public uint FrameSize;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct NativeAudioDeviceInfo
    {
        public uint Index;
        public uint IsDefault;
        public fixed byte Name[256];
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct NativeEngineStats
    {
        public uint ActiveVoices;
        public uint PlayingVoices;
        public ulong ConcertFrameCursor;
        public float DspLoadPercent;
    }

    [LibraryImport(EngineLibraryName)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    private static partial uint auralizer_engine_get_api_version();

    [LibraryImport(EngineLibraryName)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    private static partial uint auralizer_engine_get_reverb_abi_version();

    [LibraryImport(EngineLibraryName)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    private static partial nint auralizer_engine_get_build_name();

    [LibraryImport(EngineLibraryName)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    private static partial int auralizer_engine_create(NativeEngineConfig* config, nint* outEngine);

    [LibraryImport(EngineLibraryName)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    private static partial void auralizer_engine_destroy(nint engine);

    [LibraryImport(EngineLibraryName)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    private static partial uint auralizer_engine_get_device_count(nint engine);

    [LibraryImport(EngineLibraryName)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    private static partial int auralizer_engine_get_device_info(nint engine, uint index, NativeAudioDeviceInfo* outInfo);

    [LibraryImport(EngineLibraryName)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    private static partial int auralizer_engine_start_audio(nint engine, int deviceIndex);

    [LibraryImport(EngineLibraryName)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    private static partial void auralizer_engine_stop_audio(nint engine);

    [LibraryImport(EngineLibraryName, StringMarshalling = StringMarshalling.Utf8)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    private static partial int auralizer_engine_load_hrtf_sofa(nint engine, string? sofaFilePath);

    [LibraryImport(EngineLibraryName)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    private static partial int auralizer_engine_set_listener_transform(
        nint engine,
        float px, float py, float pz,
        float fx, float fy, float fz,
        float ux, float uy, float uz);

    [LibraryImport(EngineLibraryName, StringMarshalling = StringMarshalling.Utf8)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    private static partial int auralizer_engine_add_source_from_wav(
        nint engine,
        uint sourceId,
        string wavPath,
        float px, float py, float pz);

    [LibraryImport(EngineLibraryName)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    private static partial int auralizer_engine_add_source_from_pcm(
        nint engine,
        uint sourceId,
        float* monoSamples,
        ulong frameCount,
        uint sampleRate,
        float px, float py, float pz);

    [LibraryImport(EngineLibraryName)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    private static partial int auralizer_engine_remove_source(nint engine, uint sourceId);

    [LibraryImport(EngineLibraryName)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    private static partial int auralizer_engine_set_source_position(
        nint engine, uint sourceId, float px, float py, float pz);

    [LibraryImport(EngineLibraryName)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    private static partial int auralizer_engine_set_source_gain_db(nint engine, uint sourceId, float gainDb);

    [LibraryImport(EngineLibraryName)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    private static partial int auralizer_engine_set_source_playback(
        nint engine, uint sourceId, uint isPlaying, uint isMuted, uint isSolo, uint loop);

    [LibraryImport(EngineLibraryName)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    private static partial int auralizer_engine_concert_play(nint engine);

    [LibraryImport(EngineLibraryName)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    private static partial int auralizer_engine_concert_pause(nint engine);

    [LibraryImport(EngineLibraryName)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    private static partial int auralizer_engine_concert_stop(nint engine);

    [LibraryImport(EngineLibraryName)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    private static partial int auralizer_engine_concert_seek(nint engine, ulong frameIndex);

    [LibraryImport(EngineLibraryName)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    private static partial int auralizer_engine_render_offline(
        nint engine, float* outStereoInterleaved, uint frameCount);

    [LibraryImport(EngineLibraryName)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    private static partial int auralizer_engine_get_stats(nint engine, NativeEngineStats* outStats);
}
