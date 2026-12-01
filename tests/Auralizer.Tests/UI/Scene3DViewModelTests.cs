using Auralizer.Application.Ports;
using Auralizer.Application.Services;
using Auralizer.Domain.Entities;
using Auralizer.Domain.ValueObjects;
using Auralizer.Infrastructure.Assets;
using Auralizer.Infrastructure.Audio;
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
        SharpGltfRoomGeometryLoader geometryLoader = new();
        AudioSourceService srcService = new(srcRepo, new WavMetadataReader());
        RoomService roomService = new(new SqliteRoomRepository(db), geometryLoader);

        Room room = await roomService.ImportFromGlbAsync("Salle Test", "Description", roomGlb, roomGlb);
        AudioSource source = await srcService.ImportWavAsync("Violon Solo", wavPath, null, "Strings", null, "Violin");

        using FakeAudioEnginePort engine = new();
        FakeFilePickerService picker = new();
        Scene3DViewModel vm = new(
            engine,
            new SharpGltfVisualMeshLoader(),
            matRepo,
            srcService,
            new OrchestraPresetService(),
            new JsonSceneFileStore(),
            new BinauralWavExporter(() => new FakeAudioEnginePort()),
            picker,
            geometryLoader);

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
        vm.SeekConcert(0.5);
        Assert.Equal(24000ul, engine.LastSeekFrame);
        vm.RefreshConcertClock();
        Assert.Equal(0.5, vm.ConcertPositionSeconds, precision: 2);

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

    [Fact]
    public async Task Scene3DViewModelLoadsOrchestraPresetSavesLoadsSceneAndExportsWav()
    {
        string roomGlb = Path.Combine(_tempDir, "hall.glb");
        SharpGltfRoomGeometryLoaderTests.WriteSyntheticBoxRoomGlb(roomGlb, width: 20f, height: 8f, depth: 20f);

        string violinWav = Path.Combine(_tempDir, "violin1.wav");
        string oboeWav = Path.Combine(_tempDir, "oboe.wav");
        string hornWav = Path.Combine(_tempDir, "horn1.wav");
        WavMetadataReaderTests.WriteSyntheticWav(violinWav, 48000, 1, 16, 4.0);
        WavMetadataReaderTests.WriteSyntheticWav(oboeWav, 48000, 1, 16, 4.0);
        WavMetadataReaderTests.WriteSyntheticWav(hornWav, 48000, 1, 16, 4.0);

        await using AuralizerDbContext db = CreateDb();
        SqliteAcousticMaterialRepository matRepo = new(db);
        SqliteAudioSourceRepository srcRepo = new(db);
        SharpGltfRoomGeometryLoader geometryLoader = new();
        AudioSourceService srcService = new(srcRepo, new WavMetadataReader());
        RoomService roomService = new(new SqliteRoomRepository(db), geometryLoader);

        Room hall = await roomService.ImportFromGlbAsync("Musikverein Test", "Hall", roomGlb, roomGlb);
        await srcService.ImportWavAsync("Mozart — violin1", violinWav, null, "Strings", "Mozart", "violin");
        await srcService.ImportWavAsync("Mozart — oboe", oboeWav, null, "Woodwinds", "Mozart", "oboe");
        await srcService.ImportWavAsync("Mozart — horn1", hornWav, null, "Brass", "Mozart", "horn");

        using FakeAudioEnginePort engine = new();
        FakeFilePickerService picker = new();
        Scene3DViewModel vm = new(
            engine,
            new SharpGltfVisualMeshLoader(),
            matRepo,
            srcService,
            new OrchestraPresetService(),
            new JsonSceneFileStore(),
            new BinauralWavExporter(() => new FakeAudioEnginePort()),
            picker,
            geometryLoader);

        await vm.LoadCatalogAsync();
        await vm.LoadRoomVisualAsync(hall);

        Assert.Single(vm.AvailablePresets);
        int placedCount = vm.LoadOrchestraPreset("Mozart");
        Assert.Equal(3, placedCount);
        Assert.Equal(3, vm.PlacedSources.Count);
        Assert.Equal(4.0, vm.ConcertDurationSeconds, precision: 2);

        vm.PlacedSources[0].GainDb = -3.5f;
        vm.PlacedSources[1].IsMuted = true;

        string sceneFile = Path.Combine(_tempDir, "mozart_test.auralscene.json");
        await vm.SaveSceneToFileAsync(sceneFile);
        Assert.True(File.Exists(sceneFile));

        vm.ClearAllSources();
        Assert.Empty(vm.PlacedSources);

        await vm.LoadSceneFromFileAsync(sceneFile);
        Assert.Equal(3, vm.PlacedSources.Count);
        Assert.Contains(vm.PlacedSources, s => Math.Abs(s.GainDb - (-3.5f)) < 0.01f);
        Assert.Contains(vm.PlacedSources, s => s.IsMuted);

        string exportedWav = Path.Combine(_tempDir, "export_test.wav");
        BinauralExportResult? exportResult = await vm.ExportBinauralWavToFileAsync(exportedWav, durationSeconds: 0.5);
        Assert.NotNull(exportResult);
        Assert.True(File.Exists(exportedWav));
        AudioFormatInfo wavInfo = new WavMetadataReader().ReadMetadata(exportedWav);
        Assert.Equal(2, wavInfo.Channels);
        Assert.Equal(48000, wavInfo.SampleRate);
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
