namespace Auralizer.Domain.ValueObjects;

/// <summary>
/// Boîte englobante alignée sur les axes (AABB) en mètres.
/// </summary>
public readonly record struct BoundingBox3D(Vector3D Min, Vector3D Max)
{
    public static BoundingBox3D Empty => new(Vector3D.Zero, Vector3D.Zero);

    public Vector3D Size => Max - Min;

    public Vector3D Center => (Min + Max) * 0.5f;

    public bool Contains(Vector3D point)
        => point.X >= Min.X && point.X <= Max.X &&
           point.Y >= Min.Y && point.Y <= Max.Y &&
           point.Z >= Min.Z && point.Z <= Max.Z;

    public float BoxVolume
    {
        get
        {
            Vector3D size = Size;
            return MathF.Max(0f, size.X) * MathF.Max(0f, size.Y) * MathF.Max(0f, size.Z);
        }
    }

    public static BoundingBox3D FromPoints(IEnumerable<Vector3D> points)
    {
        ArgumentNullException.ThrowIfNull(points);

        using IEnumerator<Vector3D> enumerator = points.GetEnumerator();
        if (!enumerator.MoveNext())
        {
            return Empty;
        }

        Vector3D min = enumerator.Current;
        Vector3D max = enumerator.Current;

        while (enumerator.MoveNext())
        {
            Vector3D p = enumerator.Current;
            min = new Vector3D(MathF.Min(min.X, p.X), MathF.Min(min.Y, p.Y), MathF.Min(min.Z, p.Z));
            max = new Vector3D(MathF.Max(max.X, p.X), MathF.Max(max.Y, p.Y), MathF.Max(max.Z, p.Z));
        }

        return new BoundingBox3D(min, max);
    }
}
