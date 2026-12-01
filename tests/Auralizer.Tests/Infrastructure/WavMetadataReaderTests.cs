using System.Buffers.Binary;
using System.Text;
using Auralizer.Domain.ValueObjects;
using Auralizer.Infrastructure.Assets;
using Xunit;

namespace Auralizer.Tests.Infrastructure;

public sealed class WavMetadataReaderTests : IDisposable
{
    private readonly string _tempDir = Path.Combine(Path.GetTempPath(), $"auralizer_wav_{Guid.NewGuid():N}");

    public WavMetadataReaderTests()
    {
        Directory.CreateDirectory(_tempDir);
    }

    [Fact]
    public void ReadMetadataParsesPcmMono48kHzCorrectly()
    {
        string path = Path.Combine(_tempDir, "mono48.wav");
        WriteSyntheticWav(path, sampleRate: 48000, channels: 1, bitsPerSample: 16, durationSeconds: 2.0);

        WavMetadataReader reader = new();
        AudioFormatInfo info = reader.ReadMetadata(path);

        Assert.Equal(48000, info.SampleRate);
        Assert.Equal(1, info.Channels);
        Assert.Equal(16, info.BitsPerSample);
        Assert.Equal(2.0, info.DurationSeconds, precision: 3);
    }

    [Fact]
    public void ReadMetadataThrowsOnCorruptedHeader()
    {
        string path = Path.Combine(_tempDir, "invalid.wav");
        File.WriteAllBytes(path, Encoding.ASCII.GetBytes("NOT_A_WAVE_FILE"));

        WavMetadataReader reader = new();

        Assert.Throws<InvalidDataException>(() => reader.ReadMetadata(path));
    }

    internal static void WriteSyntheticWav(
        string path,
        int sampleRate,
        short channels,
        short bitsPerSample,
        double durationSeconds)
    {
        int dataBytes = (int)(sampleRate * channels * (bitsPerSample / 8) * durationSeconds);
        byte[] buffer = new byte[44 + dataBytes];

        Encoding.ASCII.GetBytes("RIFF").CopyTo(buffer, 0);
        BinaryPrimitives.WriteInt32LittleEndian(buffer.AsSpan(4, 4), 36 + dataBytes);
        Encoding.ASCII.GetBytes("WAVE").CopyTo(buffer, 8);
        Encoding.ASCII.GetBytes("fmt ").CopyTo(buffer, 12);
        BinaryPrimitives.WriteInt32LittleEndian(buffer.AsSpan(16, 4), 16);
        BinaryPrimitives.WriteInt16LittleEndian(buffer.AsSpan(20, 2), 1);
        BinaryPrimitives.WriteInt16LittleEndian(buffer.AsSpan(22, 2), channels);
        BinaryPrimitives.WriteInt32LittleEndian(buffer.AsSpan(24, 4), sampleRate);
        BinaryPrimitives.WriteInt32LittleEndian(buffer.AsSpan(28, 4), sampleRate * channels * (bitsPerSample / 8));
        BinaryPrimitives.WriteInt16LittleEndian(buffer.AsSpan(32, 2), (short)(channels * (bitsPerSample / 8)));
        BinaryPrimitives.WriteInt16LittleEndian(buffer.AsSpan(34, 2), bitsPerSample);
        Encoding.ASCII.GetBytes("data").CopyTo(buffer, 36);
        BinaryPrimitives.WriteInt32LittleEndian(buffer.AsSpan(40, 4), dataBytes);

        File.WriteAllBytes(path, buffer);
    }

    public void Dispose()
    {
        if (Directory.Exists(_tempDir))
        {
            Directory.Delete(_tempDir, recursive: true);
        }
    }
}
