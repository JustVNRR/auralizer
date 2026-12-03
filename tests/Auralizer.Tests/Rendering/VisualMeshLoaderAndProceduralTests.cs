using Auralizer.Application.Ports;
using Auralizer.Application.Services;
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
        Assert.Equal(InstrumentArchetype.Violin, ProceduralMeshFactory.InferArchetype("Violin", "PHENICX", "violin1"));
        Assert.Equal(InstrumentArchetype.FrenchHorn, ProceduralMeshFactory.InferArchetype("Horn", "PHENICX", "horn1"));
        Assert.Equal(InstrumentArchetype.Oboe, ProceduralMeshFactory.InferArchetype("Oboe", "PHENICX", "oboe"));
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

    [Fact]
    public void InstrumentArchetypesHaveDistinctSilhouettesCompactTagsAndScreenProjection()
    {
        Assert.Equal(InstrumentArchetype.Violin, ProceduralMeshFactory.InferArchetype("violin", "Strings", "Beethoven — violin1"));
        Assert.Equal(InstrumentArchetype.Viola, ProceduralMeshFactory.InferArchetype("viola", "Strings", "Beethoven — viola2"));
        Assert.Equal(InstrumentArchetype.Cello, ProceduralMeshFactory.InferArchetype("cello", "Strings", "Beethoven — cello"));
        Assert.Equal(InstrumentArchetype.DoubleBass, ProceduralMeshFactory.InferArchetype("doublebass", "Strings", "Beethoven — doublebass"));
        Assert.Equal(InstrumentArchetype.Flute, ProceduralMeshFactory.InferArchetype("flute", "Woodwinds", "Beethoven — flute1"));
        Assert.Equal(InstrumentArchetype.Oboe, ProceduralMeshFactory.InferArchetype("oboe", "Woodwinds", "Beethoven — oboe1"));
        Assert.Equal(InstrumentArchetype.Clarinet, ProceduralMeshFactory.InferArchetype("clarinet", "Woodwinds", "Beethoven — clarinet3"));
        Assert.Equal(InstrumentArchetype.Bassoon, ProceduralMeshFactory.InferArchetype("bassoon", "Woodwinds", "Beethoven — bassoon2"));
        Assert.Equal(InstrumentArchetype.FrenchHorn, ProceduralMeshFactory.InferArchetype("horn", "Brass", "Bruckner — horn4"));
        Assert.Equal(InstrumentArchetype.Trumpet, ProceduralMeshFactory.InferArchetype("trumpet", "Brass", "Beethoven — trumpet1"));
        Assert.Equal(InstrumentArchetype.Trombone, ProceduralMeshFactory.InferArchetype("trombone", "Brass", "Mahler — trombone"));
        Assert.Equal(InstrumentArchetype.Tuba, ProceduralMeshFactory.InferArchetype("tuba", "Brass", "Mahler — tuba"));
        Assert.Equal(InstrumentArchetype.Harp, ProceduralMeshFactory.InferArchetype("harp", "Strings", "Harpe"));
        Assert.Equal(InstrumentArchetype.Percussion, ProceduralMeshFactory.InferArchetype("timpani", "Orchestra", "timpani"));
        Assert.Equal(InstrumentArchetype.Voice, ProceduralMeshFactory.InferArchetype("voice", "Solo", "Voice"));

        // Garde-fous contre collisions de sous-chaînes ("bass" dans bassoon, "cor" dans corde/cor anglais)
        Assert.Equal(InstrumentArchetype.Bassoon, ProceduralMeshFactory.InferArchetype(null, null, "bassoon1"));
        Assert.Equal(InstrumentArchetype.Oboe, ProceduralMeshFactory.InferArchetype(null, null, "Cor anglais"));
        Assert.Equal(InstrumentArchetype.Strings, ProceduralMeshFactory.InferArchetype(null, null, "Cordes"));
        Assert.Equal("#22A699", OrchestraPresetService.InferSectionColorHex("bassoon", "Woodwinds", "Beethoven — bassoon1"));

        VisualMeshData violin = ProceduralMeshFactory.CreateInstrumentMesh(InstrumentArchetype.Violin);
        VisualMeshData cello = ProceduralMeshFactory.CreateInstrumentMesh(InstrumentArchetype.Cello);
        VisualMeshData doubleBass = ProceduralMeshFactory.CreateInstrumentMesh(InstrumentArchetype.DoubleBass);
        VisualMeshData flute = ProceduralMeshFactory.CreateInstrumentMesh(InstrumentArchetype.Flute);
        VisualMeshData oboe = ProceduralMeshFactory.CreateInstrumentMesh(InstrumentArchetype.Oboe);
        VisualMeshData clarinet = ProceduralMeshFactory.CreateInstrumentMesh(InstrumentArchetype.Clarinet);
        VisualMeshData bassoon = ProceduralMeshFactory.CreateInstrumentMesh(InstrumentArchetype.Bassoon);

        Assert.True(doubleBass.Bounds.Size.Y > cello.Bounds.Size.Y);
        Assert.True(cello.Bounds.Size.Y > violin.Bounds.Size.Y);
        Assert.True(flute.Bounds.Size.X > oboe.Bounds.Size.X);
        Assert.True(bassoon.Bounds.Size.Y > clarinet.Bounds.Size.Y);

        Assert.Equal("Vl 1", ProceduralMeshFactory.FormatCompactInstrumentTag("violin", "Strings", "Beethoven — violin1"));
        Assert.Equal("Alt 2", ProceduralMeshFactory.FormatCompactInstrumentTag("viola", "Strings", "Beethoven — viola2"));
        Assert.Equal("Vc", ProceduralMeshFactory.FormatCompactInstrumentTag("cello", "Strings", "Beethoven — cello"));
        Assert.Equal("Cb", ProceduralMeshFactory.FormatCompactInstrumentTag("doublebass", "Strings", "Beethoven — doublebass"));
        Assert.Equal("Fl 1", ProceduralMeshFactory.FormatCompactInstrumentTag("flute", "Woodwinds", "Beethoven — flute1"));
        Assert.Equal("Hb 1", ProceduralMeshFactory.FormatCompactInstrumentTag("oboe", "Woodwinds", "Beethoven — oboe1"));
        Assert.Equal("Cl 3", ProceduralMeshFactory.FormatCompactInstrumentTag("clarinet", "Woodwinds", "Bruckner — clarinet3"));
        Assert.Equal("Bn 2", ProceduralMeshFactory.FormatCompactInstrumentTag("bassoon", "Woodwinds", "Beethoven — bassoon2"));
        Assert.Equal("Cor 4", ProceduralMeshFactory.FormatCompactInstrumentTag("horn", "Brass", "Bruckner — horn4"));
        Assert.Equal("Tpt 1", ProceduralMeshFactory.FormatCompactInstrumentTag("trumpet", "Brass", "Beethoven — trumpet1"));

        CameraController camera = new()
        {
            Mode = CameraMode.FirstPerson,
            ListenerPosition = new System.Numerics.Vector3(0f, 1.7f, 0f),
            YawRadians = 0f,
            PitchRadians = 0f,
        };

        Assert.True(camera.TryProjectWorldToScreen(
            new System.Numerics.Vector3(0f, 1.7f, -5f),
            800f,
            600f,
            out System.Numerics.Vector2 centerPos,
            out float depth));
        Assert.InRange(centerPos.X, 395f, 405f);
        Assert.InRange(centerPos.Y, 295f, 305f);
        Assert.True(depth > 4f);

        Assert.False(camera.TryProjectWorldToScreen(
            new System.Numerics.Vector3(0f, 1.7f, 5f),
            800f,
            600f,
            out _,
            out _));
    }

    [Fact]
    public void MusikvereinVisualGlbLoadsWithRichArchitectureAndAccurateStageElevation()
    {
        string? visualPath = FindRepoAssetPath(Path.Combine("assets", "rooms", "Musikverein_visual.glb"));
        Assert.NotNull(visualPath);

        SharpGltfVisualMeshLoader loader = new();
        VisualMeshData visual = loader.LoadMesh(visualPath!);

        Assert.True(visual.SubMeshes.Count >= 8, $"Expected >= 8 submeshes, got {visual.SubMeshes.Count}.");
        Assert.InRange(visual.TotalTriangleCount, 5000, 60000);

        Assert.InRange(visual.Bounds.Min.X, -0.2f, 0.2f);
        Assert.InRange(visual.Bounds.Max.X, 47.3f, 47.7f);
        Assert.InRange(visual.Bounds.Min.Y, -0.2f, 0.2f);
        Assert.InRange(visual.Bounds.Max.Y, 16.0f, 16.5f);
        Assert.InRange(visual.Bounds.Min.Z, -17.9f, -17.5f);
        Assert.InRange(visual.Bounds.Max.Z, -0.2f, 0.2f);

        float frontDeckY = RoomStageResolver.SampleStageFloorY(visual, 11.5f, -8.85f, 1.25f);
        float rearRiserY = RoomStageResolver.SampleStageFloorY(visual, 6.2f, -8.85f, 1.25f);
        Assert.InRange(frontDeckY, 1.15f, 1.35f);
        Assert.True(rearRiserY > 1.8f, $"Expected elevated rear riser (> 1.8m), got {rearRiserY:F2}m.");
    }

    [Fact]
    public void AllFiveConcertHallVisualGlbsLoadWithAccurateStageElevation()
    {
        (string Name, float SampleX, float SampleZ, float ExpectedY)[] halls =
        [
            ("Musikverein", 11.5f, -8.85f, 1.25f),
            ("Pleyel", 12.0f, 0.0f, 1.91f),
            ("BeauxArts", 11.0f, 0.0f, 0.95f),
            ("Elmia", 0.0f, -6.0f, 1.50f),
            ("Amphitheater", 0.0f, -1.75f, 0.00f),
        ];

        SharpGltfVisualMeshLoader loader = new();
        foreach ((string name, float sampleX, float sampleZ, float expectedY) in halls)
        {
            string? visualPath = FindRepoAssetPath(Path.Combine("assets", "rooms", $"{name}_visual.glb"));
            Assert.NotNull(visualPath);

            VisualMeshData visual = loader.LoadMesh(visualPath!);
            Assert.True(visual.SubMeshes.Count >= 6, $"{name}: expected >= 6 submeshes, got {visual.SubMeshes.Count}.");
            Assert.InRange(visual.TotalTriangleCount, 1500, 60000);

            float sampledY = RoomStageResolver.SampleStageFloorY(visual, sampleX, sampleZ, expectedY);
            Assert.True(
                MathF.Abs(sampledY - expectedY) <= 0.25f,
                $"{name}: expected stage Y~{expectedY:F2}m at ({sampleX}, {sampleZ}), got {sampledY:F2}m.");
        }
    }

    [Fact]
    public void AcousticAbsorptionColorsAndSurfaceBoundaryEdgesAreClean()
    {
        string lowAbs = ProceduralMeshFactory.ComputeAcousticAbsorptionColorHex(0.04f, materialId: 1);
        string midLowAbs = ProceduralMeshFactory.ComputeAcousticAbsorptionColorHex(0.16f, materialId: 1);
        string midHighAbs = ProceduralMeshFactory.ComputeAcousticAbsorptionColorHex(0.36f, materialId: 1);
        string highAbs = ProceduralMeshFactory.ComputeAcousticAbsorptionColorHex(0.72f, materialId: 1);

        Assert.Equal(4, new[] { lowAbs, midLowAbs, midHighAbs, highAbs }.Distinct().Count());
        foreach (string hex in new[] { lowAbs, midLowAbs, midHighAbs, highAbs })
        {
            Assert.Matches("^#[0-9A-F]{6}$", hex);
        }

        string variant0 = ProceduralMeshFactory.ComputeAcousticAbsorptionColorHex(0.04f, materialId: 0);
        string variant1 = ProceduralMeshFactory.ComputeAcousticAbsorptionColorHex(0.04f, materialId: 1);
        string variant2 = ProceduralMeshFactory.ComputeAcousticAbsorptionColorHex(0.04f, materialId: 2);
        Assert.Equal(3, new[] { variant0, variant1, variant2 }.Distinct().Count());

        // Quad coplanaire : 2 triangles partageant la diagonale -> 4 arêtes extérieures (4 * 12 = 48 floats).
        float[] quadVerts =
        [
            0f, 0f, 0f, 0f, 1f, 0f, 1f, 1f, 1f,
            2f, 0f, 0f, 0f, 1f, 0f, 1f, 1f, 1f,
            2f, 0f, 2f, 0f, 1f, 0f, 1f, 1f, 1f,
            0f, 0f, 2f, 0f, 1f, 0f, 1f, 1f, 1f,
        ];
        uint[] quadIndices = [0, 1, 2, 0, 2, 3];
        VisualMeshData quadMesh = new(
            [new VisualSubMesh("floor", quadVerts, quadIndices, DoubleSided: true)],
            new Auralizer.Domain.ValueObjects.BoundingBox3D(
                new Auralizer.Domain.ValueObjects.Vector3D(0f, 0f, 0f),
                new Auralizer.Domain.ValueObjects.Vector3D(2f, 0f, 2f)));

        float[] quadEdges = ProceduralMeshFactory.BuildAcousticSurfaceEdgeLines(quadMesh);
        Assert.Equal(4 * 12, quadEdges.Length);

        // Angle droit entre sol et mur (2 quads non coplanaires partageant une arête de pli) : 7 arêtes uniques.
        float[] cornerVerts =
        [
            0f, 0f, 0f, 0f, 1f, 0f, 1f, 1f, 1f,
            2f, 0f, 0f, 0f, 1f, 0f, 1f, 1f, 1f,
            2f, 0f, 2f, 0f, 1f, 0f, 1f, 1f, 1f,
            0f, 0f, 2f, 0f, 1f, 0f, 1f, 1f, 1f,
            0f, 2f, 0f, 1f, 0f, 0f, 1f, 1f, 1f,
            0f, 2f, 2f, 1f, 0f, 0f, 1f, 1f, 1f,
        ];
        uint[] cornerIndices =
        [
            0, 1, 2, 0, 2, 3,
            0, 3, 5, 0, 5, 4,
        ];
        VisualMeshData cornerMesh = new(
            [new VisualSubMesh("corner", cornerVerts, cornerIndices, DoubleSided: true)],
            new Auralizer.Domain.ValueObjects.BoundingBox3D(
                new Auralizer.Domain.ValueObjects.Vector3D(0f, 0f, 0f),
                new Auralizer.Domain.ValueObjects.Vector3D(2f, 2f, 2f)));

        float[] cornerEdges = ProceduralMeshFactory.BuildAcousticSurfaceEdgeLines(cornerMesh);
        Assert.Equal(7 * 12, cornerEdges.Length);
    }

    private static string? FindRepoAssetPath(string relativePath)
    {
        DirectoryInfo? dir = new(AppContext.BaseDirectory);
        while (dir is not null)
        {
            string candidate = Path.Combine(dir.FullName, relativePath);
            if (File.Exists(candidate))
            {
                return candidate;
            }

            dir = dir.Parent;
        }

        return null;
    }

    public void Dispose()
    {
        if (Directory.Exists(_tempDir))
        {
            Directory.Delete(_tempDir, recursive: true);
        }
    }
}
