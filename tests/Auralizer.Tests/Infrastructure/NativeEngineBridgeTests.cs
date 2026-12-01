using Auralizer.Application.Ports;
using Auralizer.Domain.ValueObjects;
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
    public void RealLegacySofaLoadsAndRendersCleanlyWhenPresent()
    {
        string? sofaPath = FindLegacySofa();
        if (sofaPath is null)
        {
            return;
        }

        using NativeEngineBridge bridge = new();
        bridge.Initialize(sampleRate: 48000, frameSize: 512);
        bridge.LoadHrtfSofa(sofaPath);

        float[] sine = MakeSineWave(880f, 48000, 4096);
        bridge.AddSourceFromPcm(1, sine, 48000, new Vector3D(2f, 1.7f, -2f));
        bridge.ConcertPlay();

        float[] outBuffer = new float[1024 * 2];
        bridge.RenderOffline(outBuffer, 1024);
        (double rmsL, double rmsR) = ComputeLrRms(outBuffer);

        Assert.True(rmsL > 1e-4 && rmsR > 1e-4);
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

    private static string? FindLegacySofa()
    {
        DirectoryInfo? dir = new(AppContext.BaseDirectory);
        while (dir is not null)
        {
            string candidate = Path.Combine(dir.FullName, "auralisateur-legacy", "assets", "hrtf", "hrtfGardnerDiff.sofa");
            if (File.Exists(candidate))
            {
                return candidate;
            }

            dir = dir.Parent;
        }

        return null;
    }
}
