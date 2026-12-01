using Auralizer.Application.Ports;
using Auralizer.Domain.ValueObjects;

namespace Auralizer.Application.Scenes;

public sealed record SceneRoomReference(
    Guid? RoomId,
    string Name,
    string VisualModelPath,
    string AcousticModelPath,
    string? MaterialsCatalogPath);

public sealed record SceneUserReference(
    Guid? UserProfileId,
    string Name,
    string? HrtfFilePath,
    string? HrtfDisplayName);

public sealed record SceneReverbSettings(
    string PluginId,
    ReverbMode Mode,
    float WetMix);

public sealed record SceneListenerSnapshot(
    float PosX,
    float PosY,
    float PosZ,
    float ForwardX,
    float ForwardY,
    float ForwardZ,
    float UpX,
    float UpY,
    float UpZ)
{
    public static SceneListenerSnapshot FromTransform(Transform3D transform)
    {
        Transform3D norm = transform.Normalized();
        return new SceneListenerSnapshot(
            norm.Position.X, norm.Position.Y, norm.Position.Z,
            norm.Forward.X, norm.Forward.Y, norm.Forward.Z,
            norm.Up.X, norm.Up.Y, norm.Up.Z);
    }

    public Transform3D ToTransform3D() =>
        new Transform3D(
            new Vector3D(PosX, PosY, PosZ),
            new Vector3D(ForwardX, ForwardY, ForwardZ),
            new Vector3D(UpX, UpY, UpZ)).Normalized();
}

public sealed record SceneSourceDocument(
    Guid AudioSourceId,
    string Label,
    string AudioFilePath,
    string? VisualModelPath,
    string Category,
    string? InstrumentType,
    float PosX,
    float PosY,
    float PosZ,
    float GainDb,
    bool IsPlaying,
    bool IsMuted,
    bool IsSolo,
    bool LoopPlayback,
    string ColorHex);

public sealed record SceneDocument(
    int SchemaVersion,
    string Name,
    DateTimeOffset SavedAtUtc,
    SceneRoomReference? Room,
    SceneUserReference? User,
    SceneReverbSettings Reverb,
    SceneListenerSnapshot Listener,
    IReadOnlyList<SceneSourceDocument> Sources)
{
    public const int CurrentSchemaVersion = 1;
}
