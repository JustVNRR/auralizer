using System.Buffers.Binary;
using System.Text;
using Auralizer.Application.Ports;
using Auralizer.Domain.ValueObjects;

namespace Auralizer.Infrastructure.Assets;

public sealed class WavMetadataReader : IWavMetadataReader
{
    public AudioFormatInfo ReadMetadata(string wavFilePath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(wavFilePath);
        if (!File.Exists(wavFilePath))
        {
            throw new FileNotFoundException("Fichier WAV introuvable.", wavFilePath);
        }

        using FileStream stream = File.OpenRead(wavFilePath);
        return ReadMetadataFromStream(stream);
    }

    public static AudioFormatInfo ReadMetadataFromStream(Stream stream)
    {
        ArgumentNullException.ThrowIfNull(stream);

        Span<byte> header = stackalloc byte[12];
        ReadExact(stream, header);

        if (!Encoding.ASCII.GetString(header[..4]).Equals("RIFF", StringComparison.Ordinal) ||
            !Encoding.ASCII.GetString(header.Slice(8, 4)).Equals("WAVE", StringComparison.Ordinal))
        {
            throw new InvalidDataException("En-tête RIFF/WAVE invalide.");
        }

        int channels = 0;
        int sampleRate = 0;
        int bitsPerSample = 0;
        long dataSize = -1;
        bool hasFmt = false;

        Span<byte> chunkHeader = stackalloc byte[8];
        Span<byte> fmt = stackalloc byte[16];
        while (stream.Position + 8 <= stream.Length)
        {
            int bytesRead = ReadUpTo(stream, chunkHeader);
            if (bytesRead < 8)
            {
                break;
            }

            string chunkId = Encoding.ASCII.GetString(chunkHeader[..4]);
            uint chunkSize = BinaryPrimitives.ReadUInt32LittleEndian(chunkHeader.Slice(4, 4));
            long nextChunkPos = stream.Position + chunkSize + (chunkSize % 2);

            if (chunkId == "fmt ")
            {
                if (chunkSize < 16 || stream.Position + 16 > stream.Length)
                {
                    throw new InvalidDataException("Chunk WAV 'fmt ' tronqué.");
                }

                ReadExact(stream, fmt);

                channels = BinaryPrimitives.ReadUInt16LittleEndian(fmt.Slice(2, 2));
                sampleRate = (int)BinaryPrimitives.ReadUInt32LittleEndian(fmt.Slice(4, 4));
                bitsPerSample = BinaryPrimitives.ReadUInt16LittleEndian(fmt.Slice(14, 2));
                hasFmt = true;
            }
            else if (chunkId == "data")
            {
                dataSize = chunkSize;
                if (hasFmt)
                {
                    break;
                }
            }

            if (nextChunkPos > stream.Length || nextChunkPos < stream.Position)
            {
                break;
            }

            stream.Position = nextChunkPos;
        }

        if (!hasFmt || channels <= 0 || sampleRate <= 0 || bitsPerSample <= 0 || dataSize < 0)
        {
            throw new InvalidDataException("Chunks WAV 'fmt ' ou 'data' manquants ou invalides.");
        }

        double bytesPerSecond = sampleRate * (double)channels * (bitsPerSample / 8.0);
        double durationSeconds = bytesPerSecond > 0 ? dataSize / bytesPerSecond : 0d;
        return new AudioFormatInfo(sampleRate, channels, bitsPerSample, durationSeconds);
    }

    private static void ReadExact(Stream stream, Span<byte> destination)
    {
        int read = ReadUpTo(stream, destination);
        if (read < destination.Length)
        {
            throw new InvalidDataException("Fichier WAV tronqué.");
        }
    }

    private static int ReadUpTo(Stream stream, Span<byte> destination)
    {
        int total = 0;
        while (total < destination.Length)
        {
            int read = stream.Read(destination[total..]);
            if (read == 0)
            {
                break;
            }

            total += read;
        }

        return total;
    }
}
