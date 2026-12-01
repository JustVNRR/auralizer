using Auralizer.Domain.ValueObjects;

namespace Auralizer.Application.Ports;

public sealed record AudioDeviceDescriptor(uint Index, string Name, bool IsDefault);

public sealed record AudioEngineStats(
    uint ActiveVoices,
    uint PlayingVoices,
    ulong ConcertFrameCursor,
    float DspLoadPercent);

/// <summary>
/// Port d'application vers le moteur audio et acoustique natif.
/// </summary>
public interface IAudioEnginePort : IDisposable
{
    uint GetApiVersion();

    uint GetReverbAbiVersion();

    string GetEngineName();

    void Initialize(uint sampleRate = 48000, uint frameSize = 512);

    IReadOnlyList<AudioDeviceDescriptor> GetOutputDevices();

    void StartAudio(int deviceIndex = -1);

    void StopAudio();

    void LoadHrtfSofa(string? sofaFilePath);

    void SetListenerTransform(Transform3D transform);

    void AddSourceFromWav(uint sourceId, string wavFilePath, Vector3D position);

    void AddSourceFromPcm(
        uint sourceId,
        ReadOnlySpan<float> monoSamples,
        uint sampleRate,
        Vector3D position);

    void RemoveSource(uint sourceId);

    void SetSourcePosition(uint sourceId, Vector3D position);

    void SetSourceGainDb(uint sourceId, float gainDb);

    void SetSourcePlayback(uint sourceId, bool isPlaying, bool isMuted, bool isSolo, bool loopPlayback);

    void ConcertPlay();

    void ConcertPause();

    void ConcertStop();

    void ConcertSeek(ulong frameIndex);

    void RenderOffline(Span<float> stereoInterleavedBuffer, uint frameCount);

    AudioEngineStats GetStats();
}
