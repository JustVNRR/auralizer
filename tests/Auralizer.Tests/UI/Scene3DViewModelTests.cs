using Auralizer.Application.Services;
using Auralizer.Domain.Entities;
using Auralizer.Domain.ValueObjects;
using Auralizer.Infrastructure.Assets;
using Auralizer.Infrastructure.Persistence;
using Auralizer.Tests.Infrastructure;
using Auralizer.UI.Rendering;
using Auralizer.UI.ViewModels;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace Auralizer.Tests.UI;

public sealed class Scene3DViewModelTests : IDisposable
{
    private readonly string _tempDir = Path.Combine(Path.GetTempPath(), $"auralizer_scenevm_{Guid.NewGuid():N}");
    private readonly string _dbPath;

    public Scene3DViewModelTests()
    {
        Directory.CreateDirectory(_tempDir);
        _dbPath = Path.Combine(_tempDir, "scene3d.db");
    }

    private AuralizerDbContext CreateDb()
    {
        DbContextOptions<AuralizerDbContext> options = new DbContextOptionsBuilder<AuralizerDbContext>()
            .UseSqlite($"Data Source={_dbPath}")
            .Options;
        AuralizerDbContext db = new(options);
        db.Database.EnsureCreated();
        return db;
    }

    [Fact]
    public async Task Scene3DViewModelLoadsRoomPlacesMovesPlaysAndRemovesSources()
    {
        string roomGlb = Path.Combine(_tempDir, "room.glb");
        string wavPath = Path.Combine(_tempDir, "violin.wav");
        SharpGltfRoomGeometryLoaderTests.WriteSyntheticBoxRoomGlb(roomGlb, width: 10f, height: 5f, depth: 8f);
        WavMetadataReaderTests.WriteSyntheticWav(wavPath, 48000, 1, 16, 1.5);

        await using AuralizerDbContext db = CreateDb();
        SqliteAcousticMaterialRepository matRepo = new(db);
        SqliteAudioSourceRepository srcRepo = new(db);
        AudioSourceService srcService = new(srcRepo, new WavMetadataReader());
        RoomService roomService = new(new SqliteRoomRepository(db), new SharpGltfRoomGeometryLoader());

        Room room = await roomService.ImportFromGlbAsync("Salle Test", "Description", roomGlb, roomGlb);
        AudioSource source = await srcService.ImportWavAsync("Violon Solo", wavPath, null, "Strings", null, "Violin");

        using FakeAudioEnginePort engine = new();
        Scene3DViewModel vm = new(engine, new SharpGltfVisualMeshLoader(), matRepo, srcService);

        await vm.LoadCatalogAsync();
        Assert.Single(vm.CatalogSources);
        Assert.Equal(source.Id, vm.SelectedCatalogSource?.Id);

        await vm.LoadRoomVisualAsync(room);
        Assert.NotNull(vm.ActiveRoomMesh);
        Assert.Equal(1L, vm.RoomMeshVersion);
        Assert.NotNull(engine.LastListenerTransform);

        vm.AddSelectedCatalogSource();
        SceneSourceItemViewModel placed = Assert.Single(vm.PlacedSources);
        Assert.Same(placed, vm.SelectedPlacedSource);
        Assert.True(engine.SourcePositions.ContainsKey(placed.EngineVoiceId));

        Vector3D nextPos = new(2.5f, 0f, -3.5f);
        vm.MoveSource(placed.PlacementId, nextPos);
        Assert.Equal(nextPos, engine.SourcePositions[placed.EngineVoiceId]);

        placed.GainDb = -6f;
        placed.IsPlaying = true;
        placed.IsMuted = false;
        placed.IsSolo = true;
        Assert.Equal(-6f, engine.SourceGainsDb[placed.EngineVoiceId]);
        Assert.Equal((true, false, true, true), engine.SourcePlaybacks[placed.EngineVoiceId]);

        vm.ConcertPlayAll();
        Assert.Equal(1, engine.ConcertPlayCount);
        vm.ConcertPauseAll();
        Assert.Equal(1, engine.ConcertPauseCount);
        vm.ConcertStopAll();
        Assert.Equal(1, engine.ConcertStopCount);
        Assert.False(placed.IsPlaying);

        vm.SetFirstPersonMode();
        Assert.Equal(CameraMode.FirstPerson, vm.CameraMode);
        Assert.True(vm.IsFirstPersonMode);

        Assert.True(vm.ResolveSourceVisualMesh(placed).TotalTriangleCount > 10);

        vm.RemoveSelectedSource();
        Assert.Empty(vm.PlacedSources);
        Assert.Equal(placed.EngineVoiceId, engine.LastRemovedSourceId);
    }

    public void Dispose()
    {
        Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
        if (Directory.Exists(_tempDir))
        {
            Directory.Delete(_tempDir, recursive: true);
        }
    }
}
