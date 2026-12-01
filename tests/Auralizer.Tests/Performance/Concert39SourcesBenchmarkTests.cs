using System.Diagnostics;
using Auralizer.Application.Ports;
using Auralizer.Application.Services;
using Auralizer.Domain.Acoustics;
using Auralizer.Domain.Entities;
using Auralizer.Domain.ValueObjects;
using Auralizer.Infrastructure.Assets;
using Auralizer.Infrastructure.Audio;
using Auralizer.Tests.Infrastructure;
using Auralizer.Tests.Scenes;
using Xunit;

namespace Auralizer.Tests.Performance;

public sealed class Concert39SourcesBenchmarkTests : IDisposable
{
    private static readonly string[] BrucknerTrackNames =
    [
        "violin1", "violin2", "violin3", "violin4", "violin5", "violin6",
        "violin7", "violin8", "violin9", "violin10", "violin11", "violin12",
        "viola1", "viola2", "viola3",
        "cello1", "cello2",
        "doublebass",
        "flute",
        "oboe1", "oboe2", "oboe3",
        "clarinet1", "clarinet2", "clarinet3",
        "bassoon1", "bassoon2", "bassoon3",
        "horn1", "horn2", "horn3", "horn4", "horn5", "horn6", "horn7", "horn8",
        "trumpet1", "trumpet2", "trumpet3",
    ];

    private readonly string _tempDir = Path.Combine(Path.GetTempPath(), $"auralizer_bench39_{Guid.NewGuid():N}");

    public Concert39SourcesBenchmarkTests()
    {
        Directory.CreateDirectory(_tempDir);
    }

    [Fact]
    public void Bruckner39SourcesConcertMeetsRealTimeBudget()
    {
        SharpGltfRoomGeometryLoader gltfLoader = new();
        AcousticRoomGeometry geometry;
        IReadOnlyList<AcousticMaterial> materials;

        string? legacyAssets = FindLegacyAssetsDirectory();
        if (legacyAssets is not null &&
            File.Exists(Path.Combine(legacyAssets, "soundstage", "rooms", "Musikverein.glb")) &&
            File.Exists(Path.Combine(legacyAssets, "soundstage", "materials.glb")))
        {
            geometry = gltfLoader.LoadRoomGeometry(Path.Combine(legacyAssets, "soundstage", "rooms", "Musikverein.glb"));
            materials = gltfLoader.LoadMaterialCatalog(Path.Combine(legacyAssets, "soundstage", "materials.glb"));
        }
        else
        {
            string roomGlb = Path.Combine(_tempDir, "hall_synth.glb");
            SharpGltfRoomGeometryLoaderTests.WriteSyntheticBoxRoomGlb(roomGlb, width: 47f, height: 17.5f, depth: 19f);
            geometry = gltfLoader.LoadRoomGeometry(roomGlb);
            materials =
            [
                new AcousticMaterial(
                    Guid.NewGuid(),
                    42,
                    "ConcertWood",
                    AcousticSpectrum.Uniform(0.16f),
                    AcousticSpectrum.Uniform(0.20f)),
            ];
        }

        List<AudioSource> catalog = new(39);
        AudioFormatInfo wavFmt = new(48000, 1, 16, 2.0);
        for (int i = 0; i < BrucknerTrackNames.Length; i++)
        {
            string wavPath = Path.Combine(_tempDir, $"{BrucknerTrackNames[i]}.wav");
            BinauralWavExportTests.WriteToneWav(wavPath, 48000, 2.0, frequencyHz: 220f + (i * 14f), amplitude: 0.35f);
            catalog.Add(new AudioSource(
                Guid.NewGuid(),
                $"Bruckner — {BrucknerTrackNames[i]}",
                wavPath,
                null,
                "Orchestra",
                "Bruckner",
                BrucknerTrackNames[i],
                wavFmt));
        }

        Vector3D listenerPos = new(geometry.Bounds.Center.X, geometry.Bounds.Min.Y + 1.7f, geometry.Bounds.Center.Z + 4f);
        Vector3D listenerForward = Vector3D.ForwardDefault;

        IReadOnlyList<OrchestraDeskPlacement> layout = OrchestraPresetService.BuildOrchestraLayout(
            "Bruckner",
            catalog,
            geometry.Bounds,
            listenerPos,
            listenerForward);
        Assert.Equal(39, layout.Count);

        using NativeEngineBridge engine = new();
        engine.Initialize(sampleRate: 48000, frameSize: 512);
        engine.SetRoomGeometry(geometry, materials);
        engine.SelectReverbPlugin("steamaudio", ReverbMode.Hybrid);
        engine.SetReverbWetMix(0.35f);
        engine.SetListenerTransform(new Transform3D(listenerPos, listenerForward, Vector3D.UnitY));

        for (uint i = 0; i < layout.Count; i++)
        {
            OrchestraDeskPlacement desk = layout[(int)i];
            engine.AddSourceFromWav(1u + i, desk.Source.AudioFilePath, desk.Position);
            engine.SetSourceGainDb(1u + i, -12f);
            engine.SetSourcePlayback(1u + i, isPlaying: true, isMuted: false, isSolo: false, loopPlayback: true);
        }

        engine.FlushReverbSimulation();
        engine.ConcertPlay();

        const uint blockFrames = 512u;
        const int blocksPerSecond = 94; // ~1.003 s à 48 kHz
        float[] blockBuffer = new float[blockFrames * 2];
        double totalEnergy = 0.0;

        Stopwatch sw = Stopwatch.StartNew();
        for (int b = 0; b < blocksPerSecond; b++)
        {
            engine.RenderOffline(blockBuffer, blockFrames);
            for (int s = 0; s < blockBuffer.Length; s++)
            {
                float val = blockBuffer[s];
                Assert.True(float.IsFinite(val));
                totalEnergy += val * (double)val;
            }
        }
        sw.Stop();

        const double renderedMs = (blocksPerSecond * (double)blockFrames / 48000.0) * 1000.0;
        Assert.True(totalEnergy > 1.0, "Le rendu orchestral 39 pistes devrait produire un signal audible.");
        Assert.True(
            sw.Elapsed.TotalMilliseconds < renderedMs * 0.85,
            $"Le rendu 39 pistes ({sw.Elapsed.TotalMilliseconds:F1} ms) dépasse 85 % du budget temps réel ({renderedMs:F1} ms).");

        AudioEngineStats engineStats = engine.GetStats();
        Assert.Equal(39u, engineStats.ActiveVoices);
        Assert.Equal(39u, engineStats.PlayingVoices);
    }

    private static string? FindLegacyAssetsDirectory()
    {
        DirectoryInfo? dir = new(AppContext.BaseDirectory);
        while (dir is not null)
        {
            string candidate = Path.Combine(dir.FullName, "auralisateur-legacy", "assets");
            if (Directory.Exists(candidate))
            {
                return candidate;
            }

            dir = dir.Parent;
        }

        return null;
    }

    public void Dispose()
    {
        if (Directory.Exists(_tempDir))
        {
            Directory.Delete(_tempDir, recursive: true);
        }
    }
}
