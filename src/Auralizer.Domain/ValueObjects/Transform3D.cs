namespace Auralizer.Domain.ValueObjects;

/// <summary>
/// Position et orientation 3D dans le repère de la scène.
/// </summary>
public readonly record struct Transform3D(Vector3D Position, Vector3D Forward, Vector3D Up)
{
    public static Transform3D DefaultListener =>
        new(new Vector3D(0f, 1.7f, 0f), Vector3D.ForwardDefault, Vector3D.UnitY);

    public Transform3D Normalized()
    {
        Vector3D forward = Forward.Length() > 1e-6f ? Forward.Normalize() : Vector3D.ForwardDefault;
        Vector3D up = Up.Length() > 1e-6f ? Up.Normalize() : Vector3D.UnitY;
        return new Transform3D(Position, forward, up);
    }
}
