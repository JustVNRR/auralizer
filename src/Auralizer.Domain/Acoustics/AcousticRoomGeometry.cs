using Auralizer.Domain.ValueObjects;

namespace Auralizer.Domain.Acoustics;

public sealed record AcousticSurfaceData(
    int SurfaceId,
    string Name,
    int CatalogMaterialId,
    Vector3D Normal,
    IReadOnlyList<Vector3D> Vertices,
    IReadOnlyList<int> TriangleIndices,
    float AreaM2);

public sealed record AcousticRoomGeometry(
    int? LegacyRoomId,
    string RoomName,
    IReadOnlyList<AcousticSurfaceData> Surfaces,
    BoundingBox3D Bounds,
    float TotalSurfaceAreaM2,
    float ApproximateVolumeM3)
{
    public int TotalTriangleCount => Surfaces.Sum(s => s.TriangleIndices.Count / 3);
}
