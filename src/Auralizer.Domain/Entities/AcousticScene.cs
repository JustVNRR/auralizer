using Auralizer.Domain.ValueObjects;

namespace Auralizer.Domain.Entities;

/// <summary>
/// Agrégat racine représentant une scène d'auralisation : salle active, auditeur et ensemble des sources sonores positionnées.
/// </summary>
public sealed class AcousticScene
{
    private readonly List<SceneSourcePlacement> _sources = [];

    public AcousticScene(
        Guid id,
        string name,
        Guid roomId,
        Guid userProfileId,
        Transform3D? listenerTransform = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);

        Id = id == Guid.Empty ? Guid.NewGuid() : id;
        Name = name.Trim();
        RoomId = roomId;
        UserProfileId = userProfileId;
        ListenerTransform = (listenerTransform ?? Transform3D.DefaultListener).Normalized();
    }

    public Guid Id { get; }

    public string Name { get; private set; }

    public Guid RoomId { get; private set; }

    public Guid UserProfileId { get; private set; }

    public Transform3D ListenerTransform { get; private set; }

    public IReadOnlyList<SceneSourcePlacement> Sources => _sources;

    public void MoveListener(Transform3D transform)
    {
        ListenerTransform = transform.Normalized();
    }

    public void SetRoom(string name, Guid roomId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        Name = name.Trim();
        RoomId = roomId;
    }

    public SceneSourcePlacement AddSource(Guid audioSourceId, string label, Vector3D position)
    {
        SceneSourcePlacement placement = new(Guid.NewGuid(), audioSourceId, label, position);
        _sources.Add(placement);
        return placement;
    }

    public bool RemoveSource(Guid placementId)
    {
        int index = _sources.FindIndex(s => s.Id == placementId);
        if (index < 0)
        {
            return false;
        }

        _sources.RemoveAt(index);
        return true;
    }

    public void MoveSource(Guid placementId, Vector3D newPosition)
    {
        SceneSourcePlacement placement = GetSourceOrThrow(placementId);
        placement.MoveTo(newPosition);
    }

    public void SetSourceGain(Guid placementId, float gainDb)
    {
        SceneSourcePlacement placement = GetSourceOrThrow(placementId);
        placement.SetGainDb(gainDb);
    }

    public void SetSourcePlayback(Guid placementId, bool isPlaying, bool isMuted, bool isSolo)
    {
        SceneSourcePlacement placement = GetSourceOrThrow(placementId);
        placement.SetPlaybackState(isPlaying, isMuted, isSolo);
    }

    private SceneSourcePlacement GetSourceOrThrow(Guid placementId)
        => _sources.FirstOrDefault(s => s.Id == placementId)
           ?? throw new InvalidOperationException($"Source placement '{placementId}' introuvable.");
}
