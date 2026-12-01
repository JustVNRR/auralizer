namespace Auralizer.Domain.ValueObjects;

/// <summary>
/// Représente une position ou un vecteur 3D dans l'espace acoustique (en mètres).
/// </summary>
public readonly record struct Vector3D(float X, float Y, float Z)
{
    public static Vector3D Zero => new(0f, 0f, 0f);

    public float Length() => MathF.Sqrt((X * X) + (Y * Y) + (Z * Z));

    public float DistanceTo(Vector3D other)
    {
        float dx = other.X - X;
        float dy = other.Y - Y;
        float dz = other.Z - Z;
        return MathF.Sqrt((dx * dx) + (dy * dy) + (dz * dz));
    }

    public Vector3D Normalize()
    {
        float length = Length();
        if (length <= 1e-6f)
        {
            return Zero;
        }

        return new Vector3D(X / length, Y / length, Z / length);
    }
}
