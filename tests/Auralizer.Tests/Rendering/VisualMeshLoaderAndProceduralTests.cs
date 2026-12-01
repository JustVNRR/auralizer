using Auralizer.Application.Ports;
using Auralizer.Domain.ValueObjects;
using Auralizer.Infrastructure.Assets;
using Auralizer.Tests.Infrastructure;
using Auralizer.UI.Rendering;
using Xunit;

namespace Auralizer.Tests.Rendering;

public sealed class VisualMeshLoaderAndProceduralTests : IDisposable
{
    private readonly string _tempDir = Path.Combine(Path.GetTempPath(), $"auralizer_vmesh_{Guid.NewGuid():N}");

    public VisualMeshLoaderAndProceduralTests()
    {
        Directory.CreateDirectory(_tempDir);
    }

    [Fact]
    public void SharpGltfVisualMeshLoaderLoadsAndNormalizesGlbMeshes()
    {
        string roomGlb = Path.Combine(_tempDir, "box_room.glb");
        SharpGltfRoomGeometryLoaderTests.WriteSyntheticBoxRoomGlb(roomGlb, width: 4f, height: 3f, depth: 5f);

        SharpGltfVisualMeshLoader loader = new();
        Dictionary<int, string> colors = new() { [42] = "#33AAFF" };

        VisualMeshData mesh = loader.LoadMesh(roomGlb, colors);
        VisualSubMesh sub = Assert.Single(mesh.SubMeshes);
        Assert.Equal(12, mesh.TotalTriangleCount);
        Assert.True(sub.InterleavedVertices.Length >= 36 * VisualMeshData.VertexStrideFloats);

        ReadOnlySpan<float> verts = sub.InterleavedVertices.Span;
        float nx = verts[3];
        float ny = verts[4];
        float nz = verts[5];
        Assert.Equal(1f, MathF.Sqrt((nx * nx) + (ny * ny) + (nz * nz)), precision: 4);

        VisualMeshData normalized = loader.LoadMesh(roomGlb, colors, normalizeToUnitHeight: true);
        Assert.Equal(0f, normalized.Bounds.Min.Y, precision: 3);
        Assert.Equal(0.9f, normalized.Bounds.Size.Y, precision: 3);
        Assert.Equal(0f, normalized.Bounds.Center.X, precision: 3);
        Assert.Equal(0f, normalized.Bounds.Center.Z, precision: 3);
    }

    [Fact]
    public void SharpGltfVisualMeshLoaderParsesRealLegacyRoomWhenPresent()
    {
        string? studioPath = FindLegacyStudioGlb();
        if (studioPath is null)
        {
            return;
        }

        SharpGltfVisualMeshLoader loader = new();
        VisualMeshData studio = loader.LoadMesh(studioPath);
        Assert.NotEmpty(studio.SubMeshes);
        Assert.True(studio.TotalTriangleCount >= 38);
        Assert.True(studio.Bounds.BoxVolume > 10f);
    }

    private static string? FindLegacyStudioGlb()
    {
        DirectoryInfo? dir = new(AppContext.BaseDirectory);
        while (dir is not null)
        {
            string candidate = Path.Combine(
                dir.FullName,
                "auralisateur-legacy",
                "assets",
                "soundstage",
                "rooms",
                "Studio.glb");
            if (File.Exists(candidate))
            {
                return candidate;
            }

            dir = dir.Parent;
        }

        return null;
    }

    [Fact]
    public void ProceduralMeshFactoryCreatesValidMeshesGridAndGizmo()
    {
        Assert.Equal(InstrumentArchetype.Strings, ProceduralMeshFactory.InferArchetype("Violin", "PHENICX", "violin1"));
        Assert.Equal(InstrumentArchetype.Brass, ProceduralMeshFactory.InferArchetype("Horn", "PHENICX", "horn1"));
        Assert.Equal(InstrumentArchetype.Woodwind, ProceduralMeshFactory.InferArchetype("Oboe", "PHENICX", "oboe"));
        Assert.Equal(InstrumentArchetype.Percussion, ProceduralMeshFactory.InferArchetype("Timpani", "PHENICX", "timp"));
        Assert.Equal(InstrumentArchetype.Voice, ProceduralMeshFactory.InferArchetype(null, "Solo", "FrenchVoiceDroits"));
        Assert.Equal(InstrumentArchetype.Generic, ProceduralMeshFactory.InferArchetype(null, "General", "Pulse"));

        foreach (InstrumentArchetype archetype in Enum.GetValues<InstrumentArchetype>())
        {
            VisualMeshData instrument = ProceduralMeshFactory.CreateInstrumentMesh(archetype);
            Assert.True(instrument.TotalTriangleCount > 10);
            Assert.True(instrument.Bounds.Size.Y > 0.2f);
        }

        VisualMeshData avatar = ProceduralMeshFactory.CreateListenerAvatarMesh();
        Assert.True(avatar.TotalTriangleCount > 50);

        float[] grid = ProceduralMeshFactory.BuildMetricGridLines(
            new BoundingBox3D(new Vector3D(-5f, 0f, -5f), new Vector3D(5f, 4f, 5f)));
        Assert.True(grid.Length >= 120);
        Assert.Equal(0, grid.Length % 12);

        float[] gizmo = ProceduralMeshFactory.BuildGizmoLines(System.Numerics.Vector3.Zero, 1.25f, GizmoAxis.Y);
        Assert.Equal(9 * 12, gizmo.Length);
    }

    public void Dispose()
    {
        if (Directory.Exists(_tempDir))
        {
            Directory.Delete(_tempDir, recursive: true);
        }
    }
}
