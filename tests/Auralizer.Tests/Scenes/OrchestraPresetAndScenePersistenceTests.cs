using Auralizer.Application.Ports;
using Auralizer.Application.Scenes;
using Auralizer.Application.Services;
using Auralizer.Domain.Entities;
using Auralizer.Domain.ValueObjects;
using Auralizer.Infrastructure.Assets;
using Auralizer.Infrastructure.Persistence;
using Xunit;

namespace Auralizer.Tests.Scenes;

public sealed class OrchestraPresetAndScenePersistenceTests : IDisposable
{
    private readonly string _tempDir = Path.Combine(Path.GetTempPath(), $"auralizer_scene_io_{Guid.NewGuid():N}");

    public OrchestraPresetAndScenePersistenceTests()
    {
        Directory.CreateDirectory(_tempDir);
    }

    [Fact]
    public void OrchestraPresetServiceDiscoversPresetsAndBuildsRealisticStageLayoutWithinRoomBounds()
    {
        AudioFormatInfo fmt = new(44100, 1, 16, 120.0);
        List<AudioSource> sources =
        [
            new(Guid.NewGuid(), "Mozart — violin1", "v1.wav", null, "Strings", "Mozart", "violin", fmt),
            new(Guid.NewGuid(), "Mozart — cello", "c.wav", null, "Strings", "Mozart", "cello", fmt),
            new(Guid.NewGuid(), "Mozart — oboe", "o.wav", null, "Woodwinds", "Mozart", "oboe", fmt),
            new(Guid.NewGuid(), "Mozart — horn1", "h1.wav", null, "Brass", "Mozart", "horn", fmt),
            new(Guid.NewGuid(), "Beethoven — violin1", "bv1.wav", null, "Strings", "Beethoven", "violin", fmt),
            new(Guid.NewGuid(), "Beethoven — trumpet1", "bt1.wav", null, "Brass", "Beethoven", "trumpet", fmt),
        ];

        IReadOnlyList<OrchestraWorkPreset> presets = OrchestraPresetService.GetAvailablePresets(sources);
        Assert.Equal(2, presets.Count);
        Assert.Equal("Beethoven", presets[0].WorkGroup);
        Assert.Equal("Mozart", presets[1].WorkGroup);
        Assert.Equal(4, presets[1].TrackCount);

        BoundingBox3D hallBounds = new(new Vector3D(-12f, 0f, -20f), new Vector3D(12f, 9f, 6f));
        Vector3D listenerPos = new(0f, 1.7f, 4f);
        Vector3D listenerForward = new(0f, 0f, -1f);

        IReadOnlyList<OrchestraDeskPlacement> layout = OrchestraPresetService.BuildOrchestraLayout(
            "Mozart",
            sources,
            hallBounds,
            listenerPos,
            listenerForward);

        Assert.Equal(4, layout.Count);
        foreach (OrchestraDeskPlacement desk in layout)
        {
            Assert.InRange(desk.Position.X, hallBounds.Min.X, hallBounds.Max.X);
            Assert.InRange(desk.Position.Z, hallBounds.Min.Z, hallBounds.Max.Z);
            Assert.Equal(hallBounds.Min.Y, desk.Position.Y, precision: 4);
        }

        float violinDepth = -layout.First(d => d.Source.InstrumentType == "violin").Position.Z;
        float oboeDepth = -layout.First(d => d.Source.InstrumentType == "oboe").Position.Z;
        float hornDepth = -layout.First(d => d.Source.InstrumentType == "horn").Position.Z;
        Assert.True(violinDepth < oboeDepth, "Les cordes doivent être devant les bois.");
        Assert.True(oboeDepth < hornDepth, "Les bois doivent être devant les cuivres.");

        // Vérifier que même dans une petite salle (5x3x6 m), aucun pupitre ne sort des murs.
        BoundingBox3D studioBounds = new(new Vector3D(0f, 0f, -6f), new Vector3D(5f, 3f, 0f));
        IReadOnlyList<OrchestraDeskPlacement> compact = OrchestraPresetService.BuildOrchestraLayout(
            "Mozart",
            sources,
            studioBounds,
            new Vector3D(2.5f, 1.7f, -0.8f),
            listenerForward);

        foreach (OrchestraDeskPlacement desk in compact)
        {
            Assert.InRange(desk.Position.X, studioBounds.Min.X, studioBounds.Max.X);
            Assert.InRange(desk.Position.Z, studioBounds.Min.Z, studioBounds.Max.Z);
        }
    }

    [Fact]
    public async Task JsonSceneFileStoreRoundTripsCompleteSceneDocument()
    {
        JsonSceneFileStore store = new();
        string filePath = Path.Combine(_tempDir, "nested", "concert.auralscene.json");

        SceneDocument original = new(
            SceneDocument.CurrentSchemaVersion,
            "Mozart à Musikverein",
            new DateTimeOffset(2026, 12, 2, 0, 15, 0, TimeSpan.Zero),
            new SceneRoomReference(Guid.NewGuid(), "Musikverein", "rooms/Musikverein.glb", "rooms/Musikverein.glb", "materials.glb"),
            new SceneUserReference(Guid.NewGuid(), "Auditeur", "hrtf/hrtfGardnerDiff.sofa", "Gardner Diffuse"),
            new SceneReverbSettings("steamaudio", ReverbMode.Hybrid, 0.42f),
            new SceneListenerSnapshot(0f, 1.7f, 4f, 0f, 0f, -1f, 0f, 1f, 0f),
            [
                new SceneSourceDocument(
                    Guid.NewGuid(),
                    "Mozart — violin1",
                    "anechoics/phenicx/mozart/violin1.wav",
                    null,
                    "Strings",
                    "violin",
                    -2.5f, 0f, 1.0f,
                    -4.5f,
                    true,
                    false,
                    true,
                    true,
                    "#D97736"),
            ]);

        await store.SaveAsync(filePath, original);
        Assert.True(File.Exists(filePath));

        SceneDocument loaded = await store.LoadAsync(filePath);
        Assert.Equal(original.Name, loaded.Name);
        Assert.Equal(original.Room?.Name, loaded.Room?.Name);
        Assert.Equal(original.User?.HrtfDisplayName, loaded.User?.HrtfDisplayName);
        Assert.Equal(ReverbMode.Hybrid, loaded.Reverb.Mode);
        Assert.Equal(0.42f, loaded.Reverb.WetMix, precision: 3);
        Assert.Equal(1.7f, loaded.Listener.PosY, precision: 4);

        SceneSourceDocument src = Assert.Single(loaded.Sources);
        Assert.Equal("Mozart — violin1", src.Label);
        Assert.Equal(-2.5f, src.PosX, precision: 4);
        Assert.True(src.IsSolo);
        Assert.Equal("#D97736", src.ColorHex);
    }

    [Fact]
    public void StageLayoutPlacesOrchestraOnHallStageIndependentlyOfListenerAndSamplesRisers()
    {
        string[] knownHalls = ["Musikverein", "Pleyel", "BeauxArts", "Elmia", "Amphitheater"];
        foreach (string hall in knownHalls)
        {
            Assert.True(RoomStageResolver.IsKnownSeededHall(hall));
            RoomStageZone hallStage = RoomStageResolver.ResolveStage(hall, BoundingBox3D.Empty);
            Assert.True(hallStage.IsValid);
        }

        AudioFormatInfo fmt = new(44100, 1, 16, 120.0);
        List<AudioSource> sources =
        [
            new(Guid.NewGuid(), "Mozart — violin1", "v1.wav", null, "Strings", "Mozart", "violin", fmt),
            new(Guid.NewGuid(), "Mozart — cello", "c.wav", null, "Strings", "Mozart", "cello", fmt),
            new(Guid.NewGuid(), "Mozart — oboe", "o.wav", null, "Woodwinds", "Mozart", "oboe", fmt),
            new(Guid.NewGuid(), "Mozart — horn1", "h1.wav", null, "Brass", "Mozart", "horn", fmt),
        ];

        BoundingBox3D musikvereinBounds = new(new Vector3D(0f, 0f, -17.7f), new Vector3D(47.5f, 16.25f, 0f));
        RoomStageZone stage = RoomStageResolver.ResolveStage("Musikverein", musikvereinBounds);

        IReadOnlyList<OrchestraDeskPlacement> layout = OrchestraPresetService.BuildOrchestraLayoutOnStage(
            "Mozart",
            sources,
            stage,
            musikvereinBounds);

        Assert.Equal(4, layout.Count);

        OrchestraDeskPlacement violin = layout.First(d => d.Source.InstrumentType == "violin");
        OrchestraDeskPlacement cello = layout.First(d => d.Source.InstrumentType == "cello");
        OrchestraDeskPlacement oboe = layout.First(d => d.Source.InstrumentType == "oboe");
        OrchestraDeskPlacement horn = layout.First(d => d.Source.InstrumentType == "horn");

        foreach (OrchestraDeskPlacement desk in layout)
        {
            Assert.InRange(desk.Position.X, stage.Center.X - (stage.DepthMeters * 0.5f), stage.Center.X + (stage.DepthMeters * 0.5f));
            Assert.InRange(desk.Position.Z, stage.Center.Z - (stage.WidthMeters * 0.5f), stage.Center.Z + (stage.WidthMeters * 0.5f));
            Assert.Equal(stage.Center.Y, desk.Position.Y, precision: 3);
        }

        // Depuis le public (qui regarde vers -X), la gauche (violons) est du côté +Z et la droite (violoncelles) du côté -Z.
        Assert.True(violin.Position.Z > stage.Center.Z, "Les violons doivent être à gauche vue du public (+Z).");
        Assert.True(cello.Position.Z < stage.Center.Z, "Les violoncelles doivent être à droite vue du public (-Z).");

        // Les cordes sont en avant de scène (X plus grand, vers le public) par rapport aux bois puis aux cuivres.
        Assert.True(violin.Position.X > oboe.Position.X);
        Assert.True(oboe.Position.X > horn.Position.X);

        string? legacyMusikverein = FindLegacyMusikvereinPath();
        if (legacyMusikverein is not null)
        {
            VisualMeshData visual = new SharpGltfVisualMeshLoader().LoadMesh(legacyMusikverein);
            float frontStageY = RoomStageResolver.SampleStageFloorY(visual, 11.2f, -8.85f, stage.Center.Y);
            float rearRiserY = RoomStageResolver.SampleStageFloorY(visual, 6.0f, -8.85f, stage.Center.Y);
            Assert.InRange(frontStageY, 1.15f, 1.35f);
            Assert.True(rearRiserY > 1.5f, $"Les gradins arrière doivent être surélevés ({rearRiserY:F2} m).");
        }
    }

    private static string? FindLegacyMusikvereinPath()
    {
        DirectoryInfo? dir = new(AppContext.BaseDirectory);
        while (dir is not null)
        {
            string candidate = Path.Combine(dir.FullName, "auralisateur-legacy", "assets", "soundstage", "rooms", "Musikverein.glb");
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
