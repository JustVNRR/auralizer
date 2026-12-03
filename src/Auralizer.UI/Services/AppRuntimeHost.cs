using Auralizer.Application.Ports;
using Auralizer.Application.Services;
using Auralizer.Infrastructure.Assets;
using Auralizer.Infrastructure.Audio;
using Auralizer.Infrastructure.Persistence;
using Auralizer.Infrastructure.Seeding;
using Auralizer.UI.ViewModels;
using Avalonia.Controls;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Auralizer.UI.Services;

/// <summary>
/// Racine de composition (DI) assemblant base SQLite, moteur audio natif, adaptateurs et ViewModels Avalonia.
/// </summary>
public sealed class AppRuntimeHost : IDisposable
{
    private readonly ServiceProvider _serviceProvider;
    private bool _disposed;

    private AppRuntimeHost(ServiceProvider serviceProvider, SeedOptions seedOptions)
    {
        _serviceProvider = serviceProvider;
        SeedOptions = seedOptions;
    }

    public SeedOptions SeedOptions { get; }

    public MainWindowViewModel MainViewModel => _serviceProvider.GetRequiredService<MainWindowViewModel>();

    public IAudioEnginePort AudioEngine => _serviceProvider.GetRequiredService<IAudioEnginePort>();

    public static AppRuntimeHost CreateDefault(Func<TopLevel?> topLevelProvider)
    {
        (string dataRoot, string? legacyAssets, string? catalogPath, string? visualRoomsPath) = ResolvePaths();
        Directory.CreateDirectory(dataRoot);
        string dbPath = Path.Combine(dataRoot, "auralizer.db");

        ServiceCollection services = new();

        services.AddDbContext<AuralizerDbContext>(options =>
            options.UseSqlite($"Data Source={dbPath}"));

        services.AddSingleton<IUserProfileRepository, SqliteUserProfileRepository>();
        services.AddSingleton<IAcousticMaterialRepository, SqliteAcousticMaterialRepository>();
        services.AddSingleton<IRoomRepository, SqliteRoomRepository>();
        services.AddSingleton<IAudioSourceRepository, SqliteAudioSourceRepository>();

        services.AddSingleton<IRoomGeometryLoader, SharpGltfRoomGeometryLoader>();
        services.AddSingleton<IVisualMeshLoader, SharpGltfVisualMeshLoader>();
        services.AddSingleton<ISofaValidator, SofaFileValidator>();
        services.AddSingleton<IWavMetadataReader, WavMetadataReader>();
        services.AddSingleton<IDataSeeder, LegacyAndPhenicxSeeder>();
        services.AddSingleton<ISceneFileStore, JsonSceneFileStore>();

        services.AddSingleton<UserProfileService>();
        services.AddSingleton<RoomService>();
        services.AddSingleton<AudioSourceService>();
        services.AddSingleton<OrchestraPresetService>();
        services.AddSingleton<IBinauralWavExporter>(_ => new BinauralWavExporter(() => new NativeEngineBridge()));

        services.AddSingleton<IAudioEnginePort>(_ =>
        {
            NativeEngineBridge bridge = new();
            bridge.Initialize(sampleRate: 48000, frameSize: 512);
            return bridge;
        });

        services.AddSingleton<IFilePickerService>(_ => new AvaloniaFilePickerService(topLevelProvider));
        services.AddSingleton<IAppUpdateService, VelopackAppUpdateService>();

        services.AddSingleton<UsersViewModel>();
        services.AddSingleton<RoomsViewModel>();
        services.AddSingleton<SourcesViewModel>();
        services.AddSingleton<AudioSettingsViewModel>();
        services.AddSingleton<Scene3DViewModel>();
        services.AddSingleton(sp => new MainWindowViewModel(
            sp.GetRequiredService<UsersViewModel>(),
            sp.GetRequiredService<RoomsViewModel>(),
            sp.GetRequiredService<SourcesViewModel>(),
            sp.GetRequiredService<AudioSettingsViewModel>(),
            sp.GetRequiredService<Scene3DViewModel>(),
            sp.GetRequiredService<IAudioEnginePort>(),
            sp.GetRequiredService<IDataSeeder>(),
            new SeedOptions(dataRoot, legacyAssets, catalogPath, visualRoomsPath),
            sp.GetRequiredService<IAppUpdateService>()));

        ServiceProvider provider = services.BuildServiceProvider();
        AuralizerDbContext db = provider.GetRequiredService<AuralizerDbContext>();
        db.Database.EnsureCreated();

        return new AppRuntimeHost(provider, new SeedOptions(dataRoot, legacyAssets, catalogPath, visualRoomsPath));
    }

    private static (string DataRoot, string? LegacyAssets, string? CatalogPath, string? VisualRoomsPath) ResolvePaths()
    {
        string? repoRoot = null;
        string? legacyAssets = null;
        DirectoryInfo? dir = new(AppContext.BaseDirectory);
        while (dir is not null)
        {
            string slnCandidate = Path.Combine(dir.FullName, "Auralizer.sln");
            string legacyCandidate = Path.Combine(dir.FullName, "auralisateur-legacy", "assets");
            if (repoRoot is null && File.Exists(slnCandidate))
            {
                repoRoot = dir.FullName;
            }

            if (legacyAssets is null && Directory.Exists(legacyCandidate))
            {
                legacyAssets = legacyCandidate;
                repoRoot ??= dir.FullName;
                break;
            }

            dir = dir.Parent;
        }

        string dataRoot = repoRoot is not null
            ? Path.Combine(repoRoot, "data")
            : Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "Auralizer",
                "data");

        string localCatalog = Path.Combine(AppContext.BaseDirectory, "assets", "hrtf", "catalog.json");
        string? catalogPath = File.Exists(localCatalog)
            ? localCatalog
            : (repoRoot is not null ? Path.Combine(repoRoot, "assets", "hrtf", "catalog.json") : null);
        if (catalogPath is not null && !File.Exists(catalogPath))
        {
            catalogPath = null;
        }

        string localVisualRooms = Path.Combine(AppContext.BaseDirectory, "assets", "rooms");
        string? visualRoomsPath = Directory.Exists(localVisualRooms)
            ? localVisualRooms
            : (repoRoot is not null ? Path.Combine(repoRoot, "assets", "rooms") : null);
        if (visualRoomsPath is not null && !Directory.Exists(visualRoomsPath))
        {
            visualRoomsPath = null;
        }

        return (dataRoot, legacyAssets, catalogPath, visualRoomsPath);
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        try
        {
            AudioEngine.StopAudio();
        }
        catch (InvalidOperationException)
        {
            // Moteur déjà arrêté ou non initialisé.
        }

        _serviceProvider.Dispose();
    }
}
