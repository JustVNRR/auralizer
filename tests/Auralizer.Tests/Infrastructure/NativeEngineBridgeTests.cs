using Auralizer.Application.Ports;
using Auralizer.Domain.Acoustics;
using Auralizer.Domain.Entities;
using Auralizer.Domain.ValueObjects;
using Auralizer.Infrastructure.Assets;
using Auralizer.Infrastructure.Audio;
using Xunit;

namespace Auralizer.Tests.Infrastructure;

public sealed class NativeEngineBridgeTests
{
    [Fact]
    public void NativeEngineExposesExpectedMetadata()
    {
        using NativeEngineBridge bridge = new();

        Assert.Equal(1u, bridge.GetApiVersion());
        Assert.Equal(1u, bridge.GetReverbAbiVersion());
        Assert.Equal("AuralizerEngine", bridge.GetEngineName());
    }

    [Fact]
    public void BinauralRenderingReflectsLeftAndRightSourcePositions()
    {
        using NativeEngineBridge bridge = new();
        bridge.Initialize(sampleRate: 48000, frameSize: 512);
        bridge.SetListenerTransform(new Transform3D(Vector3D.Zero, Vector3D.ForwardDefault, Vector3D.UnitY));

        float[] sine = MakeSineWave(1000f, 48000, 8192);
        bridge.AddSourceFromPcm(1, sine, 48000, new Vector3D(-3f, 0f, 0f));
        bridge.SetSourcePlayback(1, isPlaying: true, isMuted: false, isSolo: false, loopPlayback: true);

        float[] leftOut = new float[2048 * 2];
        bridge.RenderOffline(leftOut, 2048);
        (double leftChannelOnLeft, double rightChannelOnLeft) = ComputeLrRms(leftOut);
        Assert.True(leftChannelOnLeft > rightChannelOnLeft * 1.2);

        bridge.SetSourcePosition(1, new Vector3D(3f, 0f, 0f));
        float[] rightOut = new float[2048 * 2];
        bridge.RenderOffline(rightOut, 2048);
        (double leftChannelOnRight, double rightChannelOnRight) = ComputeLrRms(rightOut);
        Assert.True(rightChannelOnRight > leftChannelOnRight * 1.2);
    }

    [Fact]
    public void ConcertTransportControlsMultipleTracksAndUpdatesStats()
    {
        using NativeEngineBridge bridge = new();
        bridge.Initialize(sampleRate: 48000, frameSize: 512);

        float[] sine = MakeSineWave(440f, 48000, 8192);
        bridge.AddSourceFromPcm(1, sine, 48000, new Vector3D(-1f, 1.7f, -2f));
        bridge.AddSourceFromPcm(2, sine, 48000, new Vector3D(1f, 1.7f, -2f));

        bridge.ConcertPlay();

        float[] buffer = new float[1024 * 2];
        bridge.RenderOffline(buffer, 1024);

        AudioEngineStats stats = bridge.GetStats();
        Assert.Equal(2u, stats.ActiveVoices);
        Assert.Equal(2u, stats.PlayingVoices);
        Assert.Equal(1024ul, stats.ConcertFrameCursor);

        bridge.ConcertPause();
        bridge.ConcertSeek(512);
        bridge.RenderOffline(buffer, 512);

        AudioEngineStats pausedStats = bridge.GetStats();
        Assert.Equal(0u, pausedStats.PlayingVoices);
        Assert.Equal(512ul, pausedStats.ConcertFrameCursor);

        bridge.ConcertStop();
        bridge.RenderOffline(buffer, 512);
        AudioEngineStats stoppedStats = bridge.GetStats();
        Assert.Equal(0ul, stoppedStats.ConcertFrameCursor);
    }

    [Fact]
    public void ReverbPluginsDiscoverAndHotSwapWithRoomGeometry()
    {
        using NativeEngineBridge bridge = new();
        bridge.Initialize(sampleRate: 48000, frameSize: 512);

        IReadOnlyList<ReverbPluginDescriptor> plugins = bridge.GetReverbPlugins();
        Assert.Contains(plugins, p => p.PluginId == "fdn_light");
        Assert.Contains(plugins, p => p.PluginId == "steamaudio");

        AcousticRoomGeometry geometry = CreateSyntheticHallGeometry(12f, 8f, 16f);
        AcousticMaterial material = new(
            Guid.NewGuid(),
            1,
            "Plaster",
            AcousticSpectrum.Uniform(0.12f),
            AcousticSpectrum.Uniform(0.20f));

        bridge.SetRoomGeometry(geometry, [material]);
        bridge.SetReverbWetMix(0.6f);

        float[] burst = MakeSineWave(550f, 48000, 2048);
        bridge.AddSourceFromPcm(1, burst, 48000, new Vector3D(0f, 1.5f, -3f));
        bridge.ConcertPlay();

        bridge.SelectReverbPlugin("steamaudio", ReverbMode.Hybrid);
        bridge.FlushReverbSimulation();

        float[] outHybrid = new float[4096 * 2];
        bridge.RenderOffline(outHybrid, 4096);
        (double hybL, double hybR) = ComputeLrRms(outHybrid);
        Assert.True(hybL > 1e-4 && hybR > 1e-4);

        ReverbStats steamStats = bridge.GetReverbStats();
        Assert.Equal(ReverbMode.Hybrid, steamStats.ActiveMode);
        Assert.False(steamStats.DegradedMode);

        bridge.SelectReverbPlugin("fdn_light", ReverbMode.Parametric);
        bridge.ConcertSeek(0);
        bridge.ConcertPlay();

        float[] outFdn = new float[4096 * 2];
        bridge.RenderOffline(outFdn, 4096);
        (double fdnL, double fdnR) = ComputeLrRms(outFdn);
        Assert.True(fdnL > 1e-4 && fdnR > 1e-4);
    }

    [Fact]
    public void AllReverbModesProduceAudibleTailAfterHotSwapOnHallGeometry()
    {
        using NativeEngineBridge bridge = new();
        bridge.Initialize(sampleRate: 48000, frameSize: 512);

        AcousticRoomGeometry geometry = CreateSyntheticHallGeometry(20f, 12f, 25f);
        AcousticMaterial material = new(
            Guid.NewGuid(),
            1,
            "Plaster",
            AcousticSpectrum.Uniform(0.10f),
            AcousticSpectrum.Uniform(0.25f));

        bridge.SetRoomGeometry(geometry, [material]);
        bridge.SetListenerTransform(new Transform3D(new Vector3D(0f, 1.7f, 6f), Vector3D.ForwardDefault, Vector3D.UnitY));
        bridge.SetReverbWetMix(0.50f);

        float[] burst = MakeSineWave(440f, 48000, 4800); // 0.1 s burst

        (string PluginId, ReverbMode Mode)[] modes =
        [
            ("steamaudio", ReverbMode.Hybrid),
            ("steamaudio", ReverbMode.Parametric),
            ("steamaudio", ReverbMode.Convolution),
            ("fdn_light", ReverbMode.Parametric),
        ];

        foreach ((string pluginId, ReverbMode mode) in modes)
        {
            bridge.SelectReverbPlugin(pluginId, mode);
            bridge.FlushReverbSimulation();

            bridge.RemoveSource(1);
            bridge.AddSourceFromPcm(1, burst, 48000, new Vector3D(0f, 1.7f, -4f));
            bridge.SetSourcePlayback(1, isPlaying: true, isMuted: false, isSolo: false, loopPlayback: false);

            float[] output = new float[48000 * 2]; // 1.0 s total
            bridge.RenderOffline(output, 48000);

            ReadOnlySpan<float> drySegment = output.AsSpan(0, 4800 * 2);
            ReadOnlySpan<float> tailSegment = output.AsSpan(9600 * 2, 38400 * 2); // 0.2 s .. 1.0 s

            (double dryL, double dryR) = ComputeLrRms(drySegment);
            (double tailL, double tailR) = ComputeLrRms(tailSegment);
            double dryRms = Math.Max(dryL, dryR);
            double tailRms = Math.Max(tailL, tailR);

            Assert.True(
                tailRms > dryRms * 0.08,
                $"{pluginId}/{mode} tail too quiet: dry={dryRms:F5}, tail={tailRms:F5}");
        }
    }

    [Fact]
    public void RealLegacyMusikvereinAndSofaLoadIntoSteamAudioEmbreeWhenPresent()
    {
        string assetsDir = FindRepoAssetsDir();
        string sofaPath = Path.Combine(assetsDir, "hrtf", "hrtfGardnerDiff.sofa");
        string materialsPath = Path.Combine(assetsDir, "rooms", "materials.glb");
        string roomPath = Path.Combine(assetsDir, "rooms", "Musikverein.glb");

        SharpGltfRoomGeometryLoader loader = new();
        IReadOnlyList<AcousticMaterial> materials = loader.LoadMaterialCatalog(materialsPath);
        AcousticRoomGeometry musikverein = loader.LoadRoomGeometry(roomPath);

        using NativeEngineBridge bridge = new();
        bridge.Initialize(sampleRate: 48000, frameSize: 512);
        bridge.LoadHrtfSofa(sofaPath);
        bridge.SelectReverbPlugin("steamaudio", ReverbMode.Hybrid);
        bridge.SetRoomGeometry(musikverein, materials);
        bridge.FlushReverbSimulation();

        float[] sine = MakeSineWave(440f, 48000, 4096);
        bridge.AddSourceFromPcm(1, sine, 48000, musikverein.Bounds.Center);
        bridge.SetListenerTransform(new Transform3D(
            musikverein.Bounds.Center + new Vector3D(0f, 0f, 4f),
            Vector3D.ForwardDefault,
            Vector3D.UnitY));
        bridge.ConcertPlay();

        float[] outBuffer = new float[2048 * 2];
        bridge.RenderOffline(outBuffer, 2048);
        (double rmsL, double rmsR) = ComputeLrRms(outBuffer);

        Assert.True(rmsL > 1e-4 && rmsR > 1e-4);
    }

    [Fact]
    public void ListenerOutsideRoomIsSilentAndInsideRoomIsAudible()
    {
        using NativeEngineBridge bridge = new();
        bridge.Initialize(sampleRate: 48000, frameSize: 512);
        bridge.SelectReverbPlugin("steamaudio", ReverbMode.Hybrid);

        AcousticRoomGeometry hall = CreateSyntheticHallGeometry(16f, 6f, 16f);
        AcousticMaterial material = new(
            Guid.NewGuid(),
            1,
            "Plaster",
            AcousticSpectrum.Uniform(0.10f),
            AcousticSpectrum.Uniform(0.25f));
        bridge.SetRoomGeometry(hall, [material]);
        bridge.SetReverbWetMix(0.5f);

        float[] sine = MakeSineWave(440f, 48000, 8192);
        bridge.AddSourceFromPcm(1u, sine, 48000, new Vector3D(0f, 1.7f, -2f));
        bridge.SetSourcePlayback(1u, isPlaying: true, isMuted: false, isSolo: false, loopPlayback: true);

        float[] outBuffer = new float[1024 * 2];
        bridge.SetListenerTransform(new Transform3D(new Vector3D(0f, 1.7f, 1f), Vector3D.ForwardDefault, Vector3D.UnitY));
        bridge.RenderOffline(outBuffer, 1024);
        (double insideL, double insideR) = ComputeLrRms(outBuffer);
        Assert.True(insideL > 1e-3 && insideR > 1e-3, $"Expected audible output inside room, got L={insideL}, R={insideR}");

        bridge.SetListenerTransform(new Transform3D(new Vector3D(25f, 1.7f, 1f), Vector3D.ForwardDefault, Vector3D.UnitY));
        bridge.RenderOffline(outBuffer, 1024);
        bridge.RenderOffline(outBuffer, 1024);
        (double outsideL, double outsideR) = ComputeLrRms(outBuffer);
        Assert.True(outsideL < 1e-6 && outsideR < 1e-6, $"Expected silence outside room, got L={outsideL}, R={outsideR}");

        bridge.SetListenerTransform(new Transform3D(new Vector3D(0f, 1.7f, 1f), Vector3D.ForwardDefault, Vector3D.UnitY));
        bridge.RenderOffline(outBuffer, 1024);
        (double returnedL, double returnedR) = ComputeLrRms(outBuffer);
        Assert.True(returnedL > 1e-3 && returnedR > 1e-3, $"Expected audible output after re-entering room, got L={returnedL}, R={returnedR}");
    }

    private static AcousticRoomGeometry CreateSyntheticHallGeometry(float width, float height, float depth)
    {
        float hx = width * 0.5f;
        float hz = depth * 0.5f;
        Vector3D[] vertices =
        [
            new(-hx, 0f, -hz),
            new(hx, 0f, -hz),
            new(hx, height, -hz),
            new(-hx, height, -hz),
            new(-hx, 0f, hz),
            new(hx, 0f, hz),
            new(hx, height, hz),
            new(-hx, height, hz),
        ];

        int[] indices =
        [
            0, 2, 1, 0, 3, 2,
            4, 5, 6, 4, 6, 7,
            0, 1, 5, 0, 5, 4,
            3, 7, 6, 3, 6, 2,
            0, 4, 7, 0, 7, 3,
            1, 2, 6, 1, 6, 5,
        ];

        float area = 2f * ((width * height) + (width * depth) + (height * depth));
        AcousticSurfaceData surface = new(1, "hall", 1, Vector3D.UnitY, vertices, indices, area);
        return new AcousticRoomGeometry(
            1,
            "Hall",
            [surface],
            new BoundingBox3D(new Vector3D(-hx, 0f, -hz), new Vector3D(hx, height, hz)),
            area,
            width * height * depth);
    }

    private static float[] MakeSineWave(float freqHz, int sampleRate, int frames)
    {
        float[] samples = new float[frames];
        float step = MathF.Tau * freqHz / sampleRate;
        for (int i = 0; i < frames; i++)
        {
            samples[i] = 0.5f * MathF.Sin(step * i);
        }

        return samples;
    }

    private static (double LeftRms, double RightRms) ComputeLrRms(ReadOnlySpan<float> stereoInterleaved)
    {
        int frames = stereoInterleaved.Length / 2;
        double sumL = 0;
        double sumR = 0;

        for (int i = 0; i < frames; i++)
        {
            float l = stereoInterleaved[i * 2];
            float r = stereoInterleaved[(i * 2) + 1];
            Assert.True(float.IsFinite(l) && float.IsFinite(r));
            sumL += l * l;
            sumR += r * r;
        }

        return (Math.Sqrt(sumL / frames), Math.Sqrt(sumR / frames));
    }

    private static string FindRepoAssetsDir()
    {
        DirectoryInfo? dir = new(AppContext.BaseDirectory);
        while (dir is not null)
        {
            string candidate = Path.Combine(dir.FullName, "assets");
            if (Directory.Exists(Path.Combine(candidate, "rooms")) &&
                Directory.Exists(Path.Combine(candidate, "hrtf")))
            {
                return candidate;
            }

            dir = dir.Parent;
        }

        throw new DirectoryNotFoundException("Répertoire 'assets/' introuvable depuis le dossier de test.");
    }
}
