using Auralizer.Application.Scenes;
using Auralizer.Domain.Acoustics;
using Auralizer.Domain.Entities;

namespace Auralizer.Application.Ports;

public sealed record BinauralExportOptions(
    string OutputWavPath,
    double DurationSeconds,
    uint SampleRate = 48000,
    uint FrameSize = 512,
    ushort BitsPerSample = 16);

public sealed record BinauralExportResult(
    string OutputWavPath,
    uint SampleRate,
    ushort Channels,
    ushort BitsPerSample,
    ulong RenderedFrames,
    double DurationSeconds,
    float PeakLinear);

public interface IBinauralWavExporter
{
    Task<BinauralExportResult> ExportSceneOfflineAsync(
        SceneDocument scene,
        AcousticRoomGeometry? roomGeometry,
        IReadOnlyList<AcousticMaterial>? materials,
        BinauralExportOptions options,
        CancellationToken cancellationToken = default);
}
