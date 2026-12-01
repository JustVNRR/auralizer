using Auralizer.Application.Ports;
using Auralizer.Application.Scenes;
using Auralizer.Domain.Acoustics;
using Auralizer.Domain.Entities;
using Auralizer.Domain.ValueObjects;
using Auralizer.Infrastructure.Assets;
using Auralizer.Infrastructure.Audio;
using Auralizer.Tests.Infrastructure;
using Xunit;

namespace Auralizer.Tests.Scenes;

public sealed class BinauralWavExportTests : IDisposable
{
    private readonly string _tempDir = Path.Combine(Path.GetTempPath(), $"auralizer_export_{Guid.NewGuid():N}");

    public BinauralWavExportTests()
    {
        Directory.CreateDirectory(_tempDir);
    }

    [Fact]
    public async Task ExportSceneOfflineAsyncWithNativeEngineProducesSpatializedStereoWav()
    {
        string roomGlb = Path.Combine(_tempDir, "studio.glb");
        string sourceWav = Path.Combine(_tempDir, "sine_right.wav");
        string outputWav = Path.Combine(_tempDir, "binaural_output.wav");

        SharpGltfRoomGeometryLoaderTests.WriteSyntheticBoxRoomGlb(roomGlb, width: 10f, height: 4f, depth: 10f);
        WriteToneWav(sourceWav, sampleRate: 48000, durationSeconds: 2.0, frequencyHz: 660f, amplitude: 0.5f);

        SharpGltfRoomGeometryLoader gltfLoader = new();
        AcousticRoomGeometry geometry = gltfLoader.LoadRoomGeometry(roomGlb);
        IReadOnlyList<AcousticMaterial> materials =
        [
            new AcousticMaterial(
                Guid.NewGuid(),
                42,
                "TestWood",
                AcousticSpectrum.Uniform(0.25f),
                AcousticSpectrum.Uniform(0.15f)),
        ];

        // Source placée nettement à droite de l'auditeur (+X = +3.5 m, auditeur regarde -Z depuis (5, 1.7, 5))
        SceneDocument scene = new(
            SceneDocument.CurrentSchemaVersion,
            "Export E2E",
            DateTimeOffset.UtcNow,
            new SceneRoomReference(null, "Studio", roomGlb, roomGlb, null),
            null,
            new SceneReverbSettings("fdn_light", ReverbMode.Parametric, 0.25f),
            new SceneListenerSnapshot(5f, 1.7f, 5f, 0f, 0f, -1f, 0f, 1f, 0f),
            [
                new SceneSourceDocument(
                    Guid.NewGuid(),
                    "Right Tone",
                    sourceWav,
                    null,
                    "Test",
                    "violin",
                    8.5f, 1.7f, 5.0f,
                    0f,
                    true,
                    false,
                    false,
                    true,
                    "#D97736"),
            ]);

        BinauralWavExporter exporter = new(() => new NativeEngineBridge());
        BinauralExportResult result = await exporter.ExportSceneOfflineAsync(
            scene,
            geometry,
            materials,
            new BinauralExportOptions(outputWav, DurationSeconds: 0.75, SampleRate: 48000, FrameSize: 512, BitsPerSample: 16));

        Assert.True(File.Exists(result.OutputWavPath));
        Assert.Equal(48000u, result.SampleRate);
        Assert.Equal((ushort)2, result.Channels);
        Assert.True(result.PeakLinear > 0.005f, $"Le WAV exporté devrait contenir du signal (peak={result.PeakLinear}).");

        WavMetadataReader reader = new();
        AudioFormatInfo wavInfo = reader.ReadMetadata(result.OutputWavPath);
        Assert.Equal(48000, wavInfo.SampleRate);
        Assert.Equal(2, wavInfo.Channels);
        Assert.Equal(16, wavInfo.BitsPerSample);
        Assert.Equal(0.75, wavInfo.DurationSeconds, precision: 2);

        // Vérifier latéralisation binaurale ILD (source à droite => canal droit > canal gauche)
        byte[] bytes = await File.ReadAllBytesAsync(result.OutputWavPath);
        double leftSumSq = 0.0;
        double rightSumSq = 0.0;
        for (int offset = 44; offset + 3 < bytes.Length; offset += 4)
        {
            short l = BitConverter.ToInt16(bytes, offset);
            short r = BitConverter.ToInt16(bytes, offset + 2);
            leftSumSq += l * (double)l;
            rightSumSq += r * (double)r;
        }

        Assert.True(rightSumSq > leftSumSq * 1.15, $"Attendu R > L pour une source à droite (L²={leftSumSq}, R²={rightSumSq}).");
    }

    internal static void WriteToneWav(
        string path,
        int sampleRate,
        double durationSeconds,
        float frequencyHz,
        float amplitude)
    {
        int numSamples = (int)(sampleRate * durationSeconds);
        int dataBytes = numSamples * 2;
        using FileStream fs = File.Create(path);
        using BinaryWriter bw = new(fs);
        bw.Write("RIFF"u8);
        bw.Write(36 + dataBytes);
        bw.Write("WAVE"u8);
        bw.Write("fmt "u8);
        bw.Write(16);
        bw.Write((short)1);
        bw.Write((short)1);
        bw.Write(sampleRate);
        bw.Write(sampleRate * 2);
        bw.Write((short)2);
        bw.Write((short)16);
        bw.Write("data"u8);
        bw.Write(dataBytes);
        for (int i = 0; i < numSamples; i++)
        {
            float s = amplitude * MathF.Sin(2f * MathF.PI * frequencyHz * i / sampleRate);
            bw.Write((short)MathF.Round(s * 32767f));
        }
    }

    public void Dispose()
    {
        if (Directory.Exists(_tempDir))
        {
            Directory.Delete(_tempDir, recursive: true);
        }
    }
}
