namespace Auralizer.Domain.ValueObjects;

/// <summary>
/// Représente une position ou un vecteur 3D dans l'espace acoustique (en mètres).
/// </summary>
public readonly record struct Vector3D(float X, float Y, float Z)
{
    public static Vector3D Zero => new(0f, 0f, 0f);

    public static Vector3D UnitY => new(0f, 1f, 0f);

    public static Vector3D ForwardDefault => new(0f, 0f, -1f);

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

    public static float Dot(Vector3D left, Vector3D right)
        => (left.X * right.X) + (left.Y * right.Y) + (left.Z * right.Z);

    public static Vector3D Cross(Vector3D left, Vector3D right)
        => new(
            (left.Y * right.Z) - (left.Z * right.Y),
            (left.Z * right.X) - (left.X * right.Z),
            (left.X * right.Y) - (left.Y * right.X));

    public static Vector3D Add(Vector3D left, Vector3D right)
        => new(left.X + right.X, left.Y + right.Y, left.Z + right.Z);

    public static Vector3D Subtract(Vector3D left, Vector3D right)
        => new(left.X - right.X, left.Y - right.Y, left.Z - right.Z);

    public static Vector3D Multiply(Vector3D value, float scalar)
        => new(value.X * scalar, value.Y * scalar, value.Z * scalar);

    public static Vector3D operator +(Vector3D left, Vector3D right) => Add(left, right);

    public static Vector3D operator -(Vector3D left, Vector3D right) => Subtract(left, right);

    public static Vector3D operator *(Vector3D value, float scalar) => Multiply(value, scalar);

    public static Vector3D operator *(float scalar, Vector3D value) => Multiply(value, scalar);
}
