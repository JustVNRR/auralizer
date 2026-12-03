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

    [Fact]
    public void SceneSourceItemDecimalInputsUpdatePositionAndSyncFromExternalMove()
    {
        int positionCallbacks = 0;
        SceneSourceItemViewModel item = new(
            Guid.NewGuid(),
            Guid.NewGuid(),
            42u,
            "Violon 1",
            "violin.wav",
            "Strings",
            "Violin",
            null,
            new Vector3D(1f, 2f, 3f),
            positionChanged: _ => positionCallbacks++);

        item.PosXInput = 1.25m;
        item.PosYInput = 1.75m;
        item.PosZInput = 2.5m;

        Assert.Equal(1.25f, item.PosX);
        Assert.Equal(1.75f, item.PosY);
        Assert.Equal(2.5f, item.PosZ);
        Assert.Equal(3, positionCallbacks);

        item.PosXInput = null;
        Assert.Equal(1.25f, item.PosX);
        Assert.Equal(3, positionCallbacks);

        List<string?> changedProperties = [];
        item.PropertyChanged += (_, args) => changedProperties.Add(args.PropertyName);

        item.SetPositionWithoutNotify(new Vector3D(-4.5f, 0.5f, 6.25f));

        Assert.Equal(-4.5m, item.PosXInput);
        Assert.Equal(0.5m, item.PosYInput);
        Assert.Equal(6.25m, item.PosZInput);
        Assert.Contains(nameof(SceneSourceItemViewModel.PosXInput), changedProperties);
        Assert.Contains(nameof(SceneSourceItemViewModel.PosYInput), changedProperties);
        Assert.Contains(nameof(SceneSourceItemViewModel.PosZInput), changedProperties);
        Assert.Equal(3, positionCallbacks);

        item.IncrementPosXCommand.Execute(null);
        item.DecrementPosYCommand.Execute(null);
        item.IncrementPosZCommand.Execute(null);

        Assert.Equal(-4.25f, item.PosX);
        Assert.Equal(-4.25m, item.PosXInput);
        Assert.Equal(0.25f, item.PosY);
        Assert.Equal(0.25m, item.PosYInput);
        Assert.Equal(6.5f, item.PosZ);
        Assert.Equal(6.5m, item.PosZInput);
        Assert.Equal(6, positionCallbacks);
    }

    [Fact]
    public async Task RequestRemoveCommandRemovesSpecificSourceEvenWhenUnselected()
    {
        string roomGlb = Path.Combine(_tempDir, "hall_remove.glb");
        string wav1 = Path.Combine(_tempDir, "v1.wav");
        string wav2 = Path.Combine(_tempDir, "v2.wav");
        SharpGltfRoomGeometryLoaderTests.WriteSyntheticBoxRoomGlb(roomGlb, width: 12f, height: 5f, depth: 12f);
        WavMetadataReaderTests.WriteSyntheticWav(wav1, 48000, 1, 16, 1.0);
        WavMetadataReaderTests.WriteSyntheticWav(wav2, 48000, 1, 16, 1.0);

        await using AuralizerDbContext db = CreateDb();
        SqliteAcousticMaterialRepository matRepo = new(db);
        SqliteAudioSourceRepository srcRepo = new(db);
        SharpGltfRoomGeometryLoader geometryLoader = new();
        AudioSourceService srcService = new(srcRepo, new WavMetadataReader());
        RoomService roomService = new(new SqliteRoomRepository(db), geometryLoader);

        Room room = await roomService.ImportFromGlbAsync("Salle", "Desc", roomGlb, roomGlb);
        await srcService.ImportWavAsync("Violon 1", wav1, null, "Strings", null, "Violin");
        await srcService.ImportWavAsync("Violon 2", wav2, null, "Strings", null, "Violin");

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
        await vm.LoadRoomVisualAsync(room);

        vm.SelectedCatalogSource = vm.CatalogSources[0];
        vm.AddSelectedCatalogSource();
        vm.SelectedCatalogSource = vm.CatalogSources[1];
        vm.AddSelectedCatalogSource();

        Assert.Equal(2, vm.PlacedSources.Count);
        SceneSourceItemViewModel first = vm.PlacedSources[0];
        SceneSourceItemViewModel second = vm.PlacedSources[1];
        vm.SelectedPlacedSource = first;

        second.RequestRemoveCommand.Execute(null);

        SceneSourceItemViewModel remaining = Assert.Single(vm.PlacedSources);
        Assert.Same(first, remaining);
        Assert.Same(first, vm.SelectedPlacedSource);
        Assert.Equal(second.EngineVoiceId, engine.LastRemovedSourceId);
    }

    [Fact]
    public async Task SwitchingRoomAndReloadingScenePreservesSourcesAndListener()
    {
        string roomAGlb = Path.Combine(_tempDir, "room_a.glb");
        string roomBGlb = Path.Combine(_tempDir, "room_b.glb");
        string wavPath = Path.Combine(_tempDir, "violin.wav");
        SharpGltfRoomGeometryLoaderTests.WriteSyntheticBoxRoomGlb(roomAGlb, width: 30f, height: 10f, depth: 30f);
        SharpGltfRoomGeometryLoaderTests.WriteSyntheticBoxRoomGlb(roomBGlb, width: 14f, height: 6f, depth: 14f);
        WavMetadataReaderTests.WriteSyntheticWav(wavPath, 48000, 1, 16, 1.5);

        await using AuralizerDbContext db = CreateDb();
        SqliteAcousticMaterialRepository matRepo = new(db);
        SqliteAudioSourceRepository srcRepo = new(db);
        SharpGltfRoomGeometryLoader geometryLoader = new();
        AudioSourceService srcService = new(srcRepo, new WavMetadataReader());
        RoomService roomService = new(new SqliteRoomRepository(db), geometryLoader);

        Room roomA = await roomService.ImportFromGlbAsync("Salle A", "Grande salle", roomAGlb, roomAGlb);
        Room roomB = await roomService.ImportFromGlbAsync("Salle B", "Studio", roomBGlb, roomBGlb);
        AudioSource source = await srcService.ImportWavAsync("Violon", wavPath, null, "Strings", null, "Violin");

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
        await vm.LoadRoomVisualAsync(roomA);

        SceneSourceItemViewModel placed = vm.AddSourceToScene(source, new Vector3D(-11.94827f, 0.25f, 4.12345f));
        Assert.Equal(-11.95m, placed.PosXInput);

        // Changement de salle avec une source déjà placée : aucune perte de placement dans _domainScene.
        await vm.LoadRoomVisualAsync(roomB);
        placed.IncrementPosXCommand.Execute(null);
        placed.GainDb = -4.5f;
        placed.IsMuted = true;
        Assert.Equal(-11.698f, placed.PosX, precision: 3);

        placed.RequestRemoveCommand.Execute(null);
        Assert.Empty(vm.PlacedSources);

        // Sauvegarde haute précision + rechargement avec restauration visuelle sans écraser l'auditeur.
        await vm.LoadRoomVisualAsync(roomA);
        vm.AddSourceToScene(source, new Vector3D(-11.94827f, 0.25f, 4.12345f));
        vm.Camera.ListenerPosition = new System.Numerics.Vector3(3.5f, 1.8f, -2.5f);
        vm.ApplyListenerTransform(vm.Camera.GetListenerTransform());

        string sceneFile = Path.Combine(_tempDir, "preserve_scene.auralscene.json");
        await vm.SaveSceneToFileAsync(sceneFile);

        vm.ExternalContextRestorer = async _ => await vm.LoadRoomVisualAsync(roomA, frameCamera: false);
        await vm.LoadSceneFromFileAsync(sceneFile);

        Assert.Equal(3.5f, vm.ListenerX, precision: 2);
        Assert.Equal(1.8f, vm.ListenerY, precision: 2);
        Assert.Equal(-2.5f, vm.ListenerZ, precision: 2);

        SceneSourceItemViewModel reloaded = Assert.Single(vm.PlacedSources);
        reloaded.PosXInput = reloaded.PosXInput;
        Assert.Equal(-11.94827f, reloaded.PosX, precision: 4);

        reloaded.PosXInput = -10.5m;
        reloaded.GainDb = -2f;
        Assert.Equal(-10.5f, reloaded.PosX, precision: 3);
        Assert.Equal(-10.5f, engine.SourcePositions[reloaded.EngineVoiceId].X, precision: 3);
        Assert.Equal(-2f, engine.SourceGainsDb[reloaded.EngineVoiceId]);
    }

    [Fact]
    public async Task TogglingShowAcousticModelSwapsRoomMeshAndOrbitEnablesTranslucency()
    {
        string visualGlb = Path.Combine(_tempDir, "hall_visual.glb");
        string acousticGlb = Path.Combine(_tempDir, "hall_acoustic.glb");
        SharpGltfRoomGeometryLoaderTests.WriteSyntheticBoxRoomGlb(visualGlb, width: 20f, height: 8f, depth: 18f);
        SharpGltfRoomGeometryLoaderTests.WriteSyntheticBoxRoomGlb(acousticGlb, width: 12f, height: 5f, depth: 10f);

        await using AuralizerDbContext db = CreateDb();
        SqliteAcousticMaterialRepository matRepo = new(db);
        SqliteAudioSourceRepository srcRepo = new(db);
        SharpGltfRoomGeometryLoader geometryLoader = new();
        AudioSourceService srcService = new(srcRepo, new WavMetadataReader());
        RoomService roomService = new(new SqliteRoomRepository(db), geometryLoader);

        Room room = await roomService.ImportFromGlbAsync("Salle Mixte", "Test visuel/acoustique", visualGlb, acousticGlb);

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

        await vm.LoadRoomVisualAsync(room);

        Assert.False(vm.ShowAcousticModel);
        Assert.True(vm.IsFirstPersonMode);
        Assert.False(vm.RoomTranslucent);
        Assert.False(vm.ShowGrid);
        Assert.Contains("[Visuel]", vm.RoomHudLabel, StringComparison.Ordinal);

        vm.SetOrbitMode();
        Assert.True(vm.RoomTranslucent);
        Assert.True(vm.ShowGrid);

        vm.SetFirstPersonMode();
        Assert.False(vm.RoomTranslucent);
        Assert.False(vm.ShowGrid);

        long v1 = vm.RoomMeshVersion;
        VisualMeshData? visualMesh = vm.ActiveRoomMesh;
        Assert.NotNull(visualMesh);

        vm.ShowAcousticModel = true;
        Assert.True(vm.RoomMeshVersion > v1);
        Assert.False(ReferenceEquals(visualMesh, vm.ActiveRoomMesh));
        Assert.Equal(12f, vm.ActiveRoomMesh!.Bounds.Size.X, precision: 2);
        Assert.Contains("[Acoustique]", vm.RoomHudLabel, StringComparison.Ordinal);

        vm.ShowAcousticModel = false;
        Assert.True(ReferenceEquals(visualMesh, vm.ActiveRoomMesh));
        Assert.Contains("[Visuel]", vm.RoomHudLabel, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ShowLabelTogglesPerSourceIndependentlyAndInvalidatesViewport()
    {
        string roomGlb = Path.Combine(_tempDir, "hall_labels.glb");
        string wav1 = Path.Combine(_tempDir, "lbl1.wav");
        string wav2 = Path.Combine(_tempDir, "lbl2.wav");
        SharpGltfRoomGeometryLoaderTests.WriteSyntheticBoxRoomGlb(roomGlb, width: 12f, height: 5f, depth: 12f);
        WavMetadataReaderTests.WriteSyntheticWav(wav1, 48000, 1, 16, 1.0);
        WavMetadataReaderTests.WriteSyntheticWav(wav2, 48000, 1, 16, 1.0);

        await using AuralizerDbContext db = CreateDb();
        SqliteAcousticMaterialRepository matRepo = new(db);
        SqliteAudioSourceRepository srcRepo = new(db);
        SharpGltfRoomGeometryLoader geometryLoader = new();
        AudioSourceService srcService = new(srcRepo, new WavMetadataReader());
        RoomService roomService = new(new SqliteRoomRepository(db), geometryLoader);

        Room room = await roomService.ImportFromGlbAsync("Salle", "Desc", roomGlb, roomGlb);
        await srcService.ImportWavAsync("Violon 1", wav1, null, "Strings", null, "Violin");
        await srcService.ImportWavAsync("Flute 1", wav2, null, "Woodwinds", null, "Flute");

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
        await vm.LoadRoomVisualAsync(room);

        vm.SelectedCatalogSource = vm.CatalogSources[0];
        vm.AddSelectedCatalogSource();
        vm.SelectedCatalogSource = vm.CatalogSources[1];
        vm.AddSelectedCatalogSource();

        SceneSourceItemViewModel first = vm.PlacedSources[0];
        SceneSourceItemViewModel second = vm.PlacedSources[1];
        Assert.True(first.ShowLabel);
        Assert.True(second.ShowLabel);
        Assert.Contains("Masquer", first.LabelToggleToolTip, StringComparison.Ordinal);

        int invalidations = 0;
        vm.ViewportInvalidated += () => invalidations++;

        first.ShowLabel = false;
        Assert.False(first.ShowLabel);
        Assert.True(second.ShowLabel);
        Assert.Contains("Afficher", first.LabelToggleToolTip, StringComparison.Ordinal);
        Assert.Equal(1, invalidations);
    }

    [Fact]
    public async Task StageCatalogUnifiesConcertsAndStandaloneSourcesWithoutCollectiveTracks()
    {
        string roomGlb = Path.Combine(_tempDir, "hall_stage_cat.glb");
        string wavVln = Path.Combine(_tempDir, "moz_violin1.wav");
        string wavCello = Path.Combine(_tempDir, "moz_cello.wav");
        string wavSolo = Path.Combine(_tempDir, "voice_solo.wav");
        SharpGltfRoomGeometryLoaderTests.WriteSyntheticBoxRoomGlb(roomGlb, width: 16f, height: 6f, depth: 16f);
        WavMetadataReaderTests.WriteSyntheticWav(wavVln, 48000, 1, 16, 1.0);
        WavMetadataReaderTests.WriteSyntheticWav(wavCello, 48000, 1, 16, 1.0);
        WavMetadataReaderTests.WriteSyntheticWav(wavSolo, 48000, 1, 16, 1.0);

        await using AuralizerDbContext db = CreateDb();
        SqliteAcousticMaterialRepository matRepo = new(db);
        SqliteAudioSourceRepository srcRepo = new(db);
        SharpGltfRoomGeometryLoader geometryLoader = new();
        AudioSourceService srcService = new(srcRepo, new WavMetadataReader());
        RoomService roomService = new(new SqliteRoomRepository(db), geometryLoader);

        Room room = await roomService.ImportFromGlbAsync("Salle", "Desc", roomGlb, roomGlb);
        await srcService.ImportWavAsync("Mozart — violin1", wavVln, null, "Strings", "Mozart", "Violin");
        await srcService.ImportWavAsync("Mozart — cello", wavCello, null, "Strings", "Mozart", "Cello");
        await srcService.ImportWavAsync("Voice", wavSolo, null, "Solo / Reference", null, "Voice");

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
        await vm.LoadRoomVisualAsync(room);

        Assert.Equal(2, vm.StageCatalogItems.Count);
        SceneStageCatalogItem concertItem = Assert.Single(
            vm.StageCatalogItems,
            i => i.Kind == StageCatalogItemKind.ConcertPreset);
        SceneStageCatalogItem soloItem = Assert.Single(
            vm.StageCatalogItems,
            i => i.Kind == StageCatalogItemKind.SoloSource);

        Assert.Equal("Mozart", concertItem.WorkGroup);
        Assert.Equal("Voice", soloItem.DisplayName);

        vm.SelectedStageCatalogItem = concertItem;
        await vm.LoadSelectedStageCatalogItemAsync();
        Assert.Equal(2, vm.PlacedSources.Count);
        Assert.False(vm.IsLoadingConcert);
        Assert.Equal(100.0, vm.LoadingProgress);

        vm.SelectedStageCatalogItem = soloItem;
        Assert.Contains("source individuelle", vm.StageCatalogLoadToolTip, StringComparison.Ordinal);
        await vm.LoadSelectedStageCatalogItemAsync();
        Assert.Equal(3, vm.PlacedSources.Count);
        Assert.False(vm.IsLoadingConcert);
        Assert.Equal(100.0, vm.LoadingProgress);
        Assert.Contains(vm.PlacedSources, s => s.Label == "Voice");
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
