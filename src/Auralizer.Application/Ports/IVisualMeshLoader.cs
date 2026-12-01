using Auralizer.Domain.ValueObjects;

namespace Auralizer.Application.Ports;

/// <summary>
/// Sous-maillage prêt pour envoi GPU : 9 flottants par sommet [px, py, pz, nx, ny, nz, r, g, b].
/// </summary>
public sealed record VisualSubMesh(
    string Name,
    ReadOnlyMemory<float> InterleavedVertices,
    ReadOnlyMemory<uint> Indices,
    bool DoubleSided);

/// <summary>
/// Maillage 3D complet avec boîte englobante en mètres.
/// </summary>
public sealed record VisualMeshData(
    IReadOnlyList<VisualSubMesh> SubMeshes,
    BoundingBox3D Bounds)
{
    public const int VertexStrideFloats = 9;

    public int TotalTriangleCount => SubMeshes.Sum(s => s.Indices.Length / 3);
}

/// <summary>
/// Port de chargement des maillages 3D (.glb/.gltf) pour le rendu OpenGL.
/// </summary>
public interface IVisualMeshLoader
{
    VisualMeshData LoadMesh(
        string glbPath,
        IReadOnlyDictionary<int, string>? materialColorHexById = null,
        bool normalizeToUnitHeight = false);
}
