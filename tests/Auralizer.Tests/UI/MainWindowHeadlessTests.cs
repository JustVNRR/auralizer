using System.Numerics;
using Auralizer.Application.Ports;
using Auralizer.Application.Services;
using Auralizer.Infrastructure.Assets;
using Auralizer.Infrastructure.Audio;
using Auralizer.Infrastructure.Persistence;
using Auralizer.UI;
using Auralizer.UI.Controls;
using Auralizer.UI.Rendering;
using Auralizer.UI.Services;
using Auralizer.UI.ViewModels;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Threading;
using Microsoft.EntityFrameworkCore;
using Xunit;

[assembly: AvaloniaTestApplication(typeof(Auralizer.Tests.UI.HeadlessTestAppBuilder))]

namespace Auralizer.Tests.UI;

public static class HeadlessTestAppBuilder
{
    public static AppBuilder BuildAvaloniaApp()
        => AppBuilder.Configure<App>()
            .UseHeadless(new AvaloniaHeadlessPlatformOptions());
}

public sealed class MainWindowHeadlessTests : IDisposable
{
    private readonly string _tempDir = Path.Combine(Path.GetTempPath(), $"auralizer_headless_{Guid.NewGuid():N}");
    private readonly string _dbPath;

    public MainWindowHeadlessTests()
    {
        Directory.CreateDirectory(_tempDir);
        _dbPath = Path.Combine(_tempDir, "headless.db");
    }

    [AvaloniaFact]
    public async Task MainWindowRendersAndNavigatesAcrossAllSectionsInHeadlessMode()
    {
        DbContextOptions<AuralizerDbContext> dbOptions = new DbContextOptionsBuilder<AuralizerDbContext>()
            .UseSqlite($"Data Source={_dbPath}")
            .Options;

        await using AuralizerDbContext db = new(dbOptions);
        await db.Database.EnsureCreatedAsync();

        using FakeAudioEnginePort engine = new();
        FakeFilePickerService picker = new();
        SharpGltfRoomGeometryLoader gltfLoader = new();
        SharpGltfVisualMeshLoader visualLoader = new();
        SqliteAcousticMaterialRepository materialRepo = new(db);
        AudioSourceService sourceService = new(new SqliteAudioSourceRepository(db), new WavMetadataReader());

        UsersViewModel usersVm = new(
            new UserProfileService(new SqliteUserProfileRepository(db), new SofaFileValidator()),
            engine,
            picker);
        RoomsViewModel roomsVm = new(
            new RoomService(new SqliteRoomRepository(db), gltfLoader),
            materialRepo,
            gltfLoader,
            engine,
            picker);
        SourcesViewModel sourcesVm = new(
            sourceService,
            engine,
            picker);
        AudioSettingsViewModel audioVm = new(engine);
        Scene3DViewModel sceneVm = new(
            engine,
            visualLoader,
            materialRepo,
            sourceService,
            new OrchestraPresetService(),
            new JsonSceneFileStore(),
            new BinauralWavExporter(() => new FakeAudioEnginePort()),
            picker,
            gltfLoader);

        StubSeeder seeder = new();
        MainWindowViewModel mainVm = new(
            usersVm,
            roomsVm,
            sourcesVm,
            audioVm,
            sceneVm,
            engine,
            seeder,
            new SeedOptions(_tempDir));

        MainWindow window = new()
        {
            DataContext = mainVm,
        };

        window.Show();
        await mainVm.InitializeAsync();

        Assert.Same(sceneVm, mainVm.CurrentSectionViewModel);
        Assert.True(audioVm.IsAudioRunning);

        mainVm.SelectSection(1);
        Assert.Same(roomsVm, mainVm.CurrentSectionViewModel);

        mainVm.SelectSection(2);
        Assert.Same(sourcesVm, mainVm.CurrentSectionViewModel);

        mainVm.SelectSection(3);
        Assert.Same(usersVm, mainVm.CurrentSectionViewModel);

        mainVm.SelectSection(4);
        Assert.Same(sceneVm, mainVm.CurrentSectionViewModel);
        Assert.Same(audioVm, sceneVm.AudioPanel);

        mainVm.ToggleTheme();
        Assert.False(mainVm.IsDarkTheme);

        mainVm.SelectSection(3);
        Assert.Same(usersVm, mainVm.CurrentSectionViewModel);
        Assert.False(mainVm.IsFullScreen);
        Assert.False(sceneVm.IsFullScreen);

        mainVm.ToggleFullScreenCommand.Execute(null);
        Assert.True(mainVm.IsFullScreen);
        Assert.True(sceneVm.IsFullScreen);
        Assert.True(mainVm.IsScene3DSelected);
        Assert.Same(sceneVm, mainVm.CurrentSectionViewModel);
        Assert.Equal(Avalonia.Controls.WindowState.FullScreen, window.WindowState);

        mainVm.ExitFullScreenCommand.Execute(null);
        Assert.False(mainVm.IsFullScreen);
        Assert.False(sceneVm.IsFullScreen);
        Assert.NotEqual(Avalonia.Controls.WindowState.FullScreen, window.WindowState);

        window.Close();
    }

    [AvaloniaFact]
    public async Task SceneViewportReceivesMouseDragWheelAndKeyboardInput()
    {
        DbContextOptions<AuralizerDbContext> dbOptions = new DbContextOptionsBuilder<AuralizerDbContext>()
            .UseSqlite($"Data Source={_dbPath}")
            .Options;

        await using AuralizerDbContext db = new(dbOptions);
        await db.Database.EnsureCreatedAsync();

        using FakeAudioEnginePort engine = new();
        FakeFilePickerService picker = new();
        SharpGltfRoomGeometryLoader gltfLoader = new();
        SharpGltfVisualMeshLoader visualLoader = new();
        SqliteAcousticMaterialRepository materialRepo = new(db);
        AudioSourceService sourceService = new(new SqliteAudioSourceRepository(db), new WavMetadataReader());

        Scene3DViewModel sceneVm = new(
            engine,
            visualLoader,
            materialRepo,
            sourceService,
            new OrchestraPresetService(),
            new JsonSceneFileStore(),
            new BinauralWavExporter(() => new FakeAudioEnginePort()),
            picker,
            gltfLoader);

        SceneViewportControl viewport = new()
        {
            SceneViewModel = sceneVm,
        };

        Window window = new()
        {
            Width = 800,
            Height = 600,
            Content = viewport,
        };

        window.Show();
        Dispatcher.UIThread.RunJobs();

        Assert.Equal(CameraMode.FirstPerson, sceneVm.CameraMode);
        float initialFirstPersonYaw = sceneVm.Camera.YawRadians;
        Vector3 initialListenerPos = sceneVm.Camera.ListenerPosition;

        window.MouseDown(new Point(400, 300), MouseButton.Left);
        window.MouseMove(new Point(460, 320));
        window.MouseUp(new Point(460, 320), MouseButton.Left);
        Dispatcher.UIThread.RunJobs();

        Assert.True(viewport.IsFocused);
        Assert.NotEqual(initialFirstPersonYaw, sceneVm.Camera.YawRadians);

        window.KeyPress(Key.Z, RawInputModifiers.None, PhysicalKey.W, "z");
        window.KeyPress(Key.E, RawInputModifiers.None, PhysicalKey.E, "e");
        await Task.Delay(60);
        Dispatcher.UIThread.RunJobs();
        window.KeyRelease(Key.Z, RawInputModifiers.None, PhysicalKey.W, "z");
        window.KeyRelease(Key.E, RawInputModifiers.None, PhysicalKey.E, "e");
        Dispatcher.UIThread.RunJobs();

        Assert.NotEqual(initialListenerPos, sceneVm.Camera.ListenerPosition);
        Assert.True(sceneVm.Camera.ListenerPosition.Y > initialListenerPos.Y);
        Assert.NotNull(engine.LastListenerTransform);

        Vector3 beforeWheelForward = sceneVm.Camera.ListenerPosition;
        window.MouseWheel(new Point(400, 300), new Avalonia.Vector(0, 1));
        Dispatcher.UIThread.RunJobs();
        Vector3 afterWheelForward = sceneVm.Camera.ListenerPosition;
        Assert.NotEqual(beforeWheelForward, afterWheelForward);
        Assert.Equal(beforeWheelForward.Y, afterWheelForward.Y, precision: 4);

        window.MouseDown(new Point(400, 300), MouseButton.Right);
        window.MouseWheel(new Point(400, 300), new Avalonia.Vector(0, 1));
        window.MouseUp(new Point(400, 300), MouseButton.Right);
        Dispatcher.UIThread.RunJobs();
        Assert.True(sceneVm.Camera.ListenerPosition.Y > afterWheelForward.Y);

        sceneVm.SetOrbitMode();
        float initialOrbitYaw = sceneVm.Camera.OrbitYawRadians;
        float initialOrbitDistance = sceneVm.Camera.OrbitDistance;

        window.MouseDown(new Point(400, 300), MouseButton.Left);
        window.MouseMove(new Point(460, 320));
        window.MouseUp(new Point(460, 320), MouseButton.Left);
        Dispatcher.UIThread.RunJobs();

        Assert.NotEqual(initialOrbitYaw, sceneVm.Camera.OrbitYawRadians);

        window.MouseWheel(new Point(400, 300), new Avalonia.Vector(0, 1));
        Dispatcher.UIThread.RunJobs();
        Assert.True(sceneVm.Camera.OrbitDistance < initialOrbitDistance);

        window.Close();
    }

    [AvaloniaFact]
    public async Task SceneViewportSupportsArrowShiftAndCtrlNavigation()
    {
        DbContextOptions<AuralizerDbContext> dbOptions = new DbContextOptionsBuilder<AuralizerDbContext>()
            .UseSqlite($"Data Source={_dbPath}")
            .Options;

        await using AuralizerDbContext db = new(dbOptions);
        await db.Database.EnsureCreatedAsync();

        using FakeAudioEnginePort engine = new();
        FakeFilePickerService picker = new();
        SharpGltfRoomGeometryLoader gltfLoader = new();
        SharpGltfVisualMeshLoader visualLoader = new();
        SqliteAcousticMaterialRepository materialRepo = new(db);
        AudioSourceService sourceService = new(new SqliteAudioSourceRepository(db), new WavMetadataReader());

        Scene3DViewModel sceneVm = new(
            engine,
            visualLoader,
            materialRepo,
            sourceService,
            new OrchestraPresetService(),
            new JsonSceneFileStore(),
            new BinauralWavExporter(() => new FakeAudioEnginePort()),
            picker,
            gltfLoader);

        SceneViewportControl viewport = new()
        {
            SceneViewModel = sceneVm,
        };

        Window window = new()
        {
            Width = 800,
            Height = 600,
            Content = viewport,
        };

        window.Show();
        Dispatcher.UIThread.RunJobs();
        viewport.Focus();

        Vector3 startPos = sceneVm.Camera.ListenerPosition;

        // Flèche haut : avance (-Z)
        window.KeyPress(Key.Up, RawInputModifiers.None, PhysicalKey.ArrowUp, null);
        await Task.Delay(60);
        Dispatcher.UIThread.RunJobs();
        window.KeyRelease(Key.Up, RawInputModifiers.None, PhysicalKey.ArrowUp, null);
        Dispatcher.UIThread.RunJobs();
        Assert.True(sceneVm.Camera.ListenerPosition.Z < startPos.Z);

        // Flèche droite : move droit (+X)
        float xBefore = sceneVm.Camera.ListenerPosition.X;
        window.KeyPress(Key.Right, RawInputModifiers.None, PhysicalKey.ArrowRight, null);
        await Task.Delay(60);
        Dispatcher.UIThread.RunJobs();
        window.KeyRelease(Key.Right, RawInputModifiers.None, PhysicalKey.ArrowRight, null);
        Dispatcher.UIThread.RunJobs();
        Assert.True(sceneVm.Camera.ListenerPosition.X > xBefore);

        // Maj + Flèche haut : monte (+Y) sans avancer en Z
        Vector3 beforeUp = sceneVm.Camera.ListenerPosition;
        window.KeyPress(Key.Up, RawInputModifiers.Shift, PhysicalKey.ArrowUp, null);
        await Task.Delay(60);
        Dispatcher.UIThread.RunJobs();
        window.KeyRelease(Key.Up, RawInputModifiers.None, PhysicalKey.ArrowUp, null);
        Dispatcher.UIThread.RunJobs();
        Assert.True(sceneVm.Camera.ListenerPosition.Y > beforeUp.Y);
        Assert.Equal(beforeUp.Z, sceneVm.Camera.ListenerPosition.Z, precision: 4);

        // Maj + Flèche bas : descend (-Y) sans reculer en Z
        Vector3 beforeDown = sceneVm.Camera.ListenerPosition;
        window.KeyPress(Key.Down, RawInputModifiers.Shift, PhysicalKey.ArrowDown, null);
        await Task.Delay(60);
        Dispatcher.UIThread.RunJobs();
        window.KeyRelease(Key.Down, RawInputModifiers.None, PhysicalKey.ArrowDown, null);
        Dispatcher.UIThread.RunJobs();
        Assert.True(sceneVm.Camera.ListenerPosition.Y < beforeDown.Y);
        Assert.Equal(beforeDown.Z, sceneVm.Camera.ListenerPosition.Z, precision: 4);

        // Ctrl + Flèche droite : tourne la tête à droite sans bouger de position
        Vector3 beforeTurn = sceneVm.Camera.ListenerPosition;
        float yawBefore = sceneVm.Camera.YawRadians;
        window.KeyPress(Key.Right, RawInputModifiers.Control, PhysicalKey.ArrowRight, null);
        await Task.Delay(60);
        Dispatcher.UIThread.RunJobs();
        window.KeyRelease(Key.Right, RawInputModifiers.None, PhysicalKey.ArrowRight, null);
        Dispatcher.UIThread.RunJobs();
        Assert.True(sceneVm.Camera.YawRadians < yawBefore);
        Assert.Equal(beforeTurn, sceneVm.Camera.ListenerPosition);

        // Ctrl + Flèche haut : lève la tête sans bouger de position
        float pitchBefore = sceneVm.Camera.PitchRadians;
        window.KeyPress(Key.Up, RawInputModifiers.Control, PhysicalKey.ArrowUp, null);
        await Task.Delay(60);
        Dispatcher.UIThread.RunJobs();
        window.KeyRelease(Key.Up, RawInputModifiers.None, PhysicalKey.ArrowUp, null);
        Dispatcher.UIThread.RunJobs();
        Assert.True(sceneVm.Camera.PitchRadians > pitchBefore);
        Assert.Equal(beforeTurn, sceneVm.Camera.ListenerPosition);

        window.Close();
    }

    [Fact]
    public async Task CheckForUpdatesExposesPendingUpdateAndStopsAudioOnApply()
    {
        DbContextOptions<AuralizerDbContext> dbOptions = new DbContextOptionsBuilder<AuralizerDbContext>()
            .UseSqlite($"Data Source={_dbPath}")
            .Options;

        await using AuralizerDbContext db = new(dbOptions);
        await db.Database.EnsureCreatedAsync();

        using FakeAudioEnginePort engine = new();
        engine.StartAudio();
        FakeFilePickerService picker = new();
        SharpGltfRoomGeometryLoader gltfLoader = new();
        SharpGltfVisualMeshLoader visualLoader = new();
        SqliteAcousticMaterialRepository materialRepo = new(db);
        AudioSourceService sourceService = new(new SqliteAudioSourceRepository(db), new WavMetadataReader());

        FakeAppUpdateService updateService = new("1.2.0");
        MainWindowViewModel mainVm = new(
            new UsersViewModel(new UserProfileService(new SqliteUserProfileRepository(db), new SofaFileValidator()), engine, picker),
            new RoomsViewModel(new RoomService(new SqliteRoomRepository(db), gltfLoader), materialRepo, gltfLoader, engine, picker),
            new SourcesViewModel(sourceService, engine, picker),
            new AudioSettingsViewModel(engine),
            new Scene3DViewModel(
                engine,
                visualLoader,
                materialRepo,
                sourceService,
                new OrchestraPresetService(),
                new JsonSceneFileStore(),
                new BinauralWavExporter(() => new FakeAudioEnginePort()),
                picker,
                gltfLoader),
            engine,
            new StubSeeder(),
            new SeedOptions(_tempDir),
            updateService);

        Assert.Equal("1.1.0", mainVm.AppVersion);
        Assert.Equal("v1.1.0", mainVm.AppVersionTag);
        Assert.Equal("Auralizer v1.1.0", mainVm.WindowTitle);
        Assert.False(mainVm.HasPendingUpdate);
        Assert.Equal(string.Empty, mainVm.PendingUpdateLabel);

        await mainVm.CheckForUpdatesInBackgroundAsync();

        Assert.True(mainVm.HasPendingUpdate);
        Assert.Equal("1.2.0", mainVm.PendingUpdateVersion);
        Assert.Equal("Mettre à jour v1.2.0", mainVm.PendingUpdateLabel);

        mainVm.ApplyPendingUpdateCommand.Execute(null);

        Assert.True(updateService.ApplyCalled);
        Assert.False(engine.IsAudioStarted);
    }

    public void Dispose()
    {
        Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
        if (Directory.Exists(_tempDir))
        {
            Directory.Delete(_tempDir, recursive: true);
        }
    }

    private sealed class StubSeeder : IDataSeeder
    {
        public Task<SeedSummary> SeedAsync(SeedOptions options, CancellationToken cancellationToken = default)
            => Task.FromResult(new SeedSummary(0, 0, 0, 0));
    }

    private sealed class FakeAppUpdateService(string? nextVersion) : IAppUpdateService
    {
        public bool IsInstalled => true;

        public string? CurrentVersion => "1.1.0";

        public bool ApplyCalled { get; private set; }

        public Task<string?> CheckAndDownloadUpdateAsync(CancellationToken cancellationToken = default)
            => Task.FromResult(nextVersion);

        public void ApplyPendingUpdateAndRestart()
            => ApplyCalled = true;
    }
}
