using Auralizer.Domain.ValueObjects;

namespace Auralizer.Domain.Entities;

/// <summary>
/// Placement d'une source sonore au sein d'une <see cref="AcousticScene"/>, incluant position 3D, gain et état de lecture.
/// </summary>
public sealed class SceneSourcePlacement
{
    public SceneSourcePlacement(
        Guid id,
        Guid audioSourceId,
        string label,
        Vector3D position,
        float gainDb = 0f,
        bool isMuted = false,
        bool isSolo = false,
        bool isPlaying = false)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(label);

        Id = id == Guid.Empty ? Guid.NewGuid() : id;
        AudioSourceId = audioSourceId;
        Label = label.Trim();
        Position = position;
        GainDb = Math.Clamp(gainDb, -60f, 12f);
        IsMuted = isMuted;
        IsSolo = isSolo;
        IsPlaying = isPlaying;
    }

    public Guid Id { get; }

    public Guid AudioSourceId { get; }

    public string Label { get; private set; }

    public Vector3D Position { get; private set; }

    public float GainDb { get; private set; }

    public bool IsMuted { get; private set; }

    public bool IsSolo { get; private set; }

    public bool IsPlaying { get; private set; }

    internal void MoveTo(Vector3D position) => Position = position;

    internal void SetGainDb(float gainDb) => GainDb = Math.Clamp(gainDb, -60f, 12f);

    internal void SetPlaybackState(bool isPlaying, bool isMuted, bool isSolo)
    {
        IsPlaying = isPlaying;
        IsMuted = isMuted;
        IsSolo = isSolo;
    }
}
