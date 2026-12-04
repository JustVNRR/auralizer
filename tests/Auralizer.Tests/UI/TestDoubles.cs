using Auralizer.Application.Ports;
using Auralizer.Domain.Acoustics;
using Auralizer.Domain.Entities;
using Auralizer.Domain.ValueObjects;
using Auralizer.UI.Services;

namespace Auralizer.Tests.UI;

internal sealed class FakeAudioEnginePort : IAudioEnginePort
{
    public List<string?> LoadedHrtfs { get; } = [];

    public List<(string PluginId, ReverbMode Mode)> SelectedReverbs { get; } = [];

    public List<string> LoadedRoomNames { get; } = [];

    public bool IsAudioStarted { get; private set; }

    public int LastStartedDeviceIndex { get; private set; } = -99;

    public bool FlushCalled { get; private set; }

    public float LastWetMix { get; private set; }

    public List<float> WetMixHistory { get; } = [];

    public List<Vector3D> RecordedSourcePositions { get; } = [];

    public uint LastPlayedSourceId { get; private set; }

    public uint LastRemovedSourceId { get; private set; }

    public Transform3D? LastListenerTransform { get; private set; }

    public Dictionary<uint, Vector3D> SourcePositions { get; } = [];

    public Dictionary<uint, float> SourceGainsDb { get; } = [];

    public Dictionary<uint, (bool IsPlaying, bool IsMuted, bool IsSolo, bool LoopPlayback)> SourcePlaybacks { get; } = [];

    public int ConcertPlayCount { get; private set; }

    public int ConcertPauseCount { get; private set; }

    public int ConcertStopCount { get; private set; }

    public ulong? LastSeekFrame { get; private set; }

    public ReverbStats NextReverbStats { get; set; } =
        new(12.5f, 2048u, false, ReverbMode.Hybrid, 1.45f);

    public AudioEngineStats NextEngineStats { get; set; } =
        new(3u, 2u, 1024ul, 18.2f);

    public uint GetApiVersion() => 1u;

    public uint GetReverbAbiVersion() => 1u;

    public string GetEngineName() => "FakeAuralizerEngine";

    public void Initialize(uint sampleRate = 48000, uint frameSize = 512)
    {
    }

    public IReadOnlyList<AudioDeviceDescriptor> GetOutputDevices() =>
    [
        new AudioDeviceDescriptor(0, "Haut-parleurs (Realtek Audio)", true),
        new AudioDeviceDescriptor(1, "Casque USB Studio", false),
    ];

    public void StartAudio(int deviceIndex = -1)
    {
        IsAudioStarted = true;
        LastStartedDeviceIndex = deviceIndex;
    }

    public void StopAudio()
    {
        IsAudioStarted = false;
    }

    public void LoadHrtfSofa(string? sofaFilePath) => LoadedHrtfs.Add(sofaFilePath);

    public void SetListenerTransform(Transform3D transform)
    {
        LastListenerTransform = transform;
    }

    public void AddSourceFromWav(uint sourceId, string wavFilePath, Vector3D position)
    {
        LastPlayedSourceId = sourceId;
        SourcePositions[sourceId] = position;
        RecordedSourcePositions.Add(position);
    }

    public void AddSourceFromPcm(
        uint sourceId,
        ReadOnlySpan<float> monoSamples,
        uint sampleRate,
        Vector3D position)
    {
        LastPlayedSourceId = sourceId;
        SourcePositions[sourceId] = position;
        RecordedSourcePositions.Add(position);
    }

    public void RemoveSource(uint sourceId)
    {
        LastRemovedSourceId = sourceId;
        SourcePositions.Remove(sourceId);
        SourceGainsDb.Remove(sourceId);
        SourcePlaybacks.Remove(sourceId);
    }

    public void SetSourcePosition(uint sourceId, Vector3D position)
    {
        SourcePositions[sourceId] = position;
        RecordedSourcePositions.Add(position);
    }

    public void SetSourceGainDb(uint sourceId, float gainDb)
    {
        SourceGainsDb[sourceId] = gainDb;
    }

    public void SetSourcePlayback(uint sourceId, bool isPlaying, bool isMuted, bool isSolo, bool loopPlayback)
    {
        SourcePlaybacks[sourceId] = (isPlaying, isMuted, isSolo, loopPlayback);
    }

    public void ConcertPlay() => ConcertPlayCount++;

    public void ConcertPause() => ConcertPauseCount++;

    public void ConcertStop() => ConcertStopCount++;

    public void ConcertSeek(ulong frameIndex)
    {
        LastSeekFrame = frameIndex;
        NextEngineStats = NextEngineStats with { ConcertFrameCursor = frameIndex };
    }

    public IReadOnlyList<ReverbPluginDescriptor> GetReverbPlugins() =>
    [
        new ReverbPluginDescriptor(0, "steamaudio", "Steam Audio (Embree)", "4.8.1", false, true, true, 7u),
        new ReverbPluginDescriptor(1, "fdn_light", "FDN Light (Sabine/Eyring)", "0.3.0", false, false, false, 1u),
    ];

    public void SelectReverbPlugin(string pluginId, ReverbMode mode)
    {
        SelectedReverbs.Add((pluginId, mode));
        NextReverbStats = NextReverbStats with { ActiveMode = mode };
    }

    public void SetReverbWetMix(float wetGain)
    {
        LastWetMix = wetGain;
        WetMixHistory.Add(wetGain);
    }

    public void SetRoomGeometry(AcousticRoomGeometry geometry, IReadOnlyList<AcousticMaterial> materials)
        => LoadedRoomNames.Add(geometry.RoomName);

    public void FlushReverbSimulation() => FlushCalled = true;

    public ReverbStats GetReverbStats() => NextReverbStats;

    public void RenderOffline(Span<float> stereoInterleavedBuffer, uint frameCount)
    {
        for (int i = 0; i < (int)frameCount && ((i * 2) + 1) < stereoInterleavedBuffer.Length; i++)
        {
            float sample = 0.25f * MathF.Sin(2f * MathF.PI * 440f * i / 48000f);
            stereoInterleavedBuffer[i * 2] = sample;
            stereoInterleavedBuffer[(i * 2) + 1] = sample;
        }
    }

    public AudioEngineStats GetStats() => NextEngineStats;

    public void Dispose()
    {
    }
}

internal sealed class FakeFilePickerService : IFilePickerService
{
    public string? NextSofaPath { get; set; }

    public string? NextGlbPath { get; set; }

    public string? NextWavPath { get; set; }

    public string? NextZipPath { get; set; }

    public string? NextOpenScenePath { get; set; }

    public string? NextSaveScenePath { get; set; }

    public string? NextSaveWavPath { get; set; }

    public Task<string?> PickSofaFileAsync() => Task.FromResult(NextSofaPath);

    public Task<string?> PickGlbFileAsync() => Task.FromResult(NextGlbPath);

    public Task<string?> PickWavFileAsync() => Task.FromResult(NextWavPath);

    public Task<string?> PickZipFileAsync() => Task.FromResult(NextZipPath);

    public Task<string?> PickOpenSceneFileAsync() => Task.FromResult(NextOpenScenePath);

    public Task<string?> PickSaveSceneFileAsync(string suggestedFileName = "scene.auralscene.json")
        => Task.FromResult(NextSaveScenePath);

    public Task<string?> PickSaveWavFileAsync(string suggestedFileName = "auralizer_binaural.wav")
        => Task.FromResult(NextSaveWavPath);
}
