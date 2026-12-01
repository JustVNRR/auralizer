using Auralizer.Application.Ports;
using Auralizer.Application.Services;
using Auralizer.Infrastructure.Assets;
using Auralizer.Infrastructure.Audio;
using Auralizer.Infrastructure.Persistence;
using Auralizer.UI;
using Auralizer.UI.ViewModels;
using Avalonia;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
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

        Assert.Same(usersVm, mainVm.CurrentSectionViewModel);

        mainVm.SelectSection(1);
        Assert.Same(roomsVm, mainVm.CurrentSectionViewModel);

        mainVm.SelectSection(2);
        Assert.Same(sourcesVm, mainVm.CurrentSectionViewModel);

        mainVm.SelectSection(3);
        Assert.Same(audioVm, mainVm.CurrentSectionViewModel);

        mainVm.SelectSection(4);
        Assert.Same(sceneVm, mainVm.CurrentSectionViewModel);

        mainVm.ToggleTheme();
        Assert.False(mainVm.IsDarkTheme);

        window.Close();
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
}
