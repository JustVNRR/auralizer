using System.Text;
using Auralizer.Application.Ports;
using Auralizer.Application.Scenes;
using Auralizer.Domain.Acoustics;
using Auralizer.Domain.Entities;
using Auralizer.Domain.ValueObjects;

namespace Auralizer.Infrastructure.Audio;

/// <summary>
/// Implémentation de l'export WAV binaural hors ligne sur une instance isolée de <see cref="IAudioEnginePort"/>.
/// </summary>
public sealed class BinauralWavExporter(Func<IAudioEnginePort> engineFactory) : IBinauralWavExporter
{
    private readonly Func<IAudioEnginePort> _engineFactory =
        engineFactory ?? throw new ArgumentNullException(nameof(engineFactory));

    public Task<BinauralExportResult> ExportSceneOfflineAsync(
        SceneDocument scene,
        AcousticRoomGeometry? roomGeometry,
        IReadOnlyList<AcousticMaterial>? materials,
        BinauralExportOptions options,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(scene);
        ArgumentNullException.ThrowIfNull(options);
        ArgumentException.ThrowIfNullOrWhiteSpace(options.OutputWavPath);

        if (options.DurationSeconds <= 0.0 || double.IsNaN(options.DurationSeconds) || double.IsInfinity(options.DurationSeconds))
        {
            throw new ArgumentOutOfRangeException(nameof(options), "La durée d'export doit être positive.");
        }

        if (options.BitsPerSample is not (16 or 32))
        {
            throw new ArgumentOutOfRangeException(nameof(options), "Seuls les formats PCM 16 bits et Float 32 bits sont pris en charge.");
        }

        return Task.Run(() => ExportCore(scene, roomGeometry, materials, options, cancellationToken), cancellationToken);
    }

    private BinauralExportResult ExportCore(
        SceneDocument scene,
        AcousticRoomGeometry? roomGeometry,
        IReadOnlyList<AcousticMaterial>? materials,
        BinauralExportOptions options,
        CancellationToken cancellationToken)
    {
        using IAudioEnginePort engine = _engineFactory();
        engine.Initialize(options.SampleRate, options.FrameSize);

        if (!string.IsNullOrWhiteSpace(scene.User?.HrtfFilePath) && File.Exists(scene.User.HrtfFilePath))
        {
            engine.LoadHrtfSofa(scene.User.HrtfFilePath);
        }

        if (roomGeometry is not null)
        {
            engine.SetRoomGeometry(roomGeometry, materials ?? []);
        }

        if (!string.IsNullOrWhiteSpace(scene.Reverb.PluginId))
        {
            try
            {
                engine.SelectReverbPlugin(scene.Reverb.PluginId, scene.Reverb.Mode);
            }
            catch (InvalidOperationException)
            {
                // Conserver le plugin actif par défaut si celui de la scène est absent sur cette machine.
            }
        }

        engine.SetReverbWetMix(Math.Clamp(scene.Reverb.WetMix, 0f, 1.5f));
        engine.SetListenerTransform(scene.Listener.ToTransform3D());

        uint voiceId = 1u;
        foreach (SceneSourceDocument source in scene.Sources)
        {
            if (string.IsNullOrWhiteSpace(source.AudioFilePath) || !File.Exists(source.AudioFilePath))
            {
                continue;
            }

            Vector3D pos = new(source.PosX, source.PosY, source.PosZ);
            engine.AddSourceFromWav(voiceId, source.AudioFilePath, pos);
            engine.SetSourceGainDb(voiceId, source.GainDb);
            engine.SetSourcePlayback(voiceId, isPlaying: true, source.IsMuted, source.IsSolo, source.LoopPlayback);
            voiceId++;
        }

        engine.ConcertSeek(0ul);
        engine.ConcertPlay();
        engine.FlushReverbSimulation();

        ulong totalFrames = Math.Max(1ul, (ulong)Math.Round(options.DurationSeconds * options.SampleRate));
        const int blockFrames = 4096;
        float[] interleavedBlock = new float[blockFrames * 2];

        string fullOutputPath = Path.GetFullPath(options.OutputWavPath);
        string? outDir = Path.GetDirectoryName(fullOutputPath);
        if (!string.IsNullOrWhiteSpace(outDir))
        {
            Directory.CreateDirectory(outDir);
        }

        const ushort channels = 2;
        uint bytesPerSample = options.BitsPerSample / 8u;
        uint dataByteLength = checked((uint)(totalFrames * channels * bytesPerSample));
        float peakLinear = 0f;

        using FileStream fs = File.Create(fullOutputPath);
        using BinaryWriter writer = new(fs, Encoding.ASCII, leaveOpen: false);

        WriteWavHeader(writer, options.SampleRate, channels, options.BitsPerSample, dataByteLength);

        ulong remaining = totalFrames;
        while (remaining > 0ul)
        {
            cancellationToken.ThrowIfCancellationRequested();

            uint chunkFrames = (uint)Math.Min(remaining, (ulong)blockFrames);
            Span<float> targetSpan = interleavedBlock.AsSpan(0, (int)chunkFrames * channels);
            targetSpan.Clear();

            engine.RenderOffline(targetSpan, chunkFrames);

            for (int i = 0; i < targetSpan.Length; i++)
            {
                float sample = targetSpan[i];
                if (!float.IsFinite(sample))
                {
                    sample = 0f;
                }

                sample = Math.Clamp(sample, -1f, 1f);
                float abs = MathF.Abs(sample);
                if (abs > peakLinear)
                {
                    peakLinear = abs;
                }

                if (options.BitsPerSample == 16)
                {
                    short quantized = (short)MathF.Round(sample * 32767f);
                    writer.Write(quantized);
                }
                else
                {
                    writer.Write(sample);
                }
            }

            remaining -= chunkFrames;
        }

        writer.Flush();

        return new BinauralExportResult(
            fullOutputPath,
            options.SampleRate,
            channels,
            options.BitsPerSample,
            totalFrames,
            (double)totalFrames / options.SampleRate,
            peakLinear);
    }

    private static void WriteWavHeader(
        BinaryWriter writer,
        uint sampleRate,
        ushort channels,
        ushort bitsPerSample,
        uint dataByteLength)
    {
        ushort audioFormat = bitsPerSample == 32 ? (ushort)3 : (ushort)1;
        ushort blockAlign = (ushort)(channels * (bitsPerSample / 8));
        uint byteRate = sampleRate * blockAlign;

        writer.Write("RIFF"u8);
        writer.Write(checked(36u + dataByteLength));
        writer.Write("WAVE"u8);

        writer.Write("fmt "u8);
        writer.Write(16u);
        writer.Write(audioFormat);
        writer.Write(channels);
        writer.Write(sampleRate);
        writer.Write(byteRate);
        writer.Write(blockAlign);
        writer.Write(bitsPerSample);

        writer.Write("data"u8);
        writer.Write(dataByteLength);
    }
}
