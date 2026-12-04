using Auralizer.Domain.ValueObjects;

namespace Auralizer.Domain.Acoustics;

/// <summary>
/// Surface acoustique élémentaire d'une salle, associée à un matériau du catalogue par son identifiant.
/// </summary>
public sealed record AcousticSurfaceData(
    int SurfaceId,
    string Name,
    int CatalogMaterialId,
    Vector3D Normal,
    IReadOnlyList<Vector3D> Vertices,
    IReadOnlyList<int> TriangleIndices,
    float AreaM2);

/// <summary>
/// Représentation géométrique complète d'une salle destinée à la simulation acoustique (ray tracing Embree) et à son bornage volumétrique.
/// </summary>
public sealed record AcousticRoomGeometry(
    int? CatalogRoomId,
    string RoomName,
    IReadOnlyList<AcousticSurfaceData> Surfaces,
    BoundingBox3D Bounds,
    float TotalSurfaceAreaM2,
    float ApproximateVolumeM3)
{
    public int TotalTriangleCount => Surfaces.Sum(s => s.TriangleIndices.Count / 3);
}
