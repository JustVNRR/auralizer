using Auralizer.Domain.ValueObjects;

namespace Auralizer.Domain.Entities;

/// <summary>
/// Entité représentant une salle d'écoute glTF 2.0 associant maquette visuelle, maillage acoustique et métriques géométriques.
/// </summary>
public sealed class Room
{
    private Room()
    {
        Name = string.Empty;
        Description = string.Empty;
        VisualModelPath = string.Empty;
        AcousticModelPath = string.Empty;
    }

    public Room(
        Guid id,
        int? catalogRoomId,
        string name,
        string description,
        string visualModelPath,
        string acousticModelPath,
        string? materialsCatalogPath,
        int surfaceCount,
        int triangleCount,
        float approximateVolumeM3,
        float totalSurfaceAreaM2,
        BoundingBox3D bounds,
        bool isSeeded = false,
        DateTimeOffset? createdAtUtc = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentException.ThrowIfNullOrWhiteSpace(visualModelPath);
        ArgumentException.ThrowIfNullOrWhiteSpace(acousticModelPath);

        Id = id == Guid.Empty ? Guid.NewGuid() : id;
        CatalogRoomId = catalogRoomId;
        Name = name.Trim();
        Description = description?.Trim() ?? string.Empty;
        VisualModelPath = visualModelPath.Trim();
        AcousticModelPath = acousticModelPath.Trim();
        MaterialsCatalogPath = string.IsNullOrWhiteSpace(materialsCatalogPath) ? null : materialsCatalogPath.Trim();
        SurfaceCount = Math.Max(0, surfaceCount);
        TriangleCount = Math.Max(0, triangleCount);
        ApproximateVolumeM3 = MathF.Max(0f, approximateVolumeM3);
        TotalSurfaceAreaM2 = MathF.Max(0f, totalSurfaceAreaM2);
        Bounds = bounds;
        IsSeeded = isSeeded;
        CreatedAtUtc = createdAtUtc ?? DateTimeOffset.UtcNow;
    }

    public Guid Id { get; private set; }

    public int? CatalogRoomId { get; private set; }

    public string Name { get; private set; }

    public string Description { get; private set; }

    public string VisualModelPath { get; private set; }

    public string AcousticModelPath { get; private set; }

    public string? MaterialsCatalogPath { get; private set; }

    public int SurfaceCount { get; private set; }

    public int TriangleCount { get; private set; }

    public float ApproximateVolumeM3 { get; private set; }

    public float TotalSurfaceAreaM2 { get; private set; }

    public BoundingBox3D Bounds { get; private set; }

    public bool IsSeeded { get; private set; }

    public DateTimeOffset CreatedAtUtc { get; private set; }

    public void UpdateMetadata(string name, string description)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        Name = name.Trim();
        Description = description?.Trim() ?? string.Empty;
    }

    public void UpdateGeometryMetrics(
        string visualModelPath,
        string acousticModelPath,
        string? materialsCatalogPath,
        int surfaceCount,
        int triangleCount,
        float approximateVolumeM3,
        float totalSurfaceAreaM2,
        BoundingBox3D bounds)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(visualModelPath);
        ArgumentException.ThrowIfNullOrWhiteSpace(acousticModelPath);

        VisualModelPath = visualModelPath.Trim();
        AcousticModelPath = acousticModelPath.Trim();
        MaterialsCatalogPath = string.IsNullOrWhiteSpace(materialsCatalogPath) ? null : materialsCatalogPath.Trim();
        SurfaceCount = Math.Max(0, surfaceCount);
        TriangleCount = Math.Max(0, triangleCount);
        ApproximateVolumeM3 = MathF.Max(0f, approximateVolumeM3);
        TotalSurfaceAreaM2 = MathF.Max(0f, totalSurfaceAreaM2);
        Bounds = bounds;
    }
}
