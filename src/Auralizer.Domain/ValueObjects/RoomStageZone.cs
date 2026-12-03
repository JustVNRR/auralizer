namespace Auralizer.Domain.ValueObjects;

/// <summary>
/// Zone de scène (plateau) d'une salle de concert et position d'écoute par défaut dans le public.
/// </summary>
public readonly record struct RoomStageZone(
    Vector3D Center,
    float WidthMeters,
    float DepthMeters,
    Vector3D ForwardToAudience,
    Vector3D DefaultListenerPosition)
{
    public bool IsValid => WidthMeters > 0.5f && DepthMeters > 0.5f && ForwardToAudience.Length() > 1e-4f;

    public Vector3D NormalizedForward
    {
        get
        {
            Vector3D flat = new Vector3D(ForwardToAudience.X, 0f, ForwardToAudience.Z).Normalize();
            return flat.Length() > 1e-4f ? flat : Vector3D.ForwardDefault;
        }
    }

    /// <summary>
    /// Direction « droite » de l'orchestre vue depuis le public (côté violoncelles / contrebasses).
    /// </summary>
    public Vector3D AudienceRight
    {
        get
        {
            Vector3D audienceLook = NormalizedForward * -1f;
            Vector3D right = Vector3D.Cross(audienceLook, Vector3D.UnitY).Normalize();
            return right.Length() > 1e-4f ? right : new Vector3D(1f, 0f, 0f);
        }
    }
}
