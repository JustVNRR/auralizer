using System.Data.Common;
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
        (string dataRoot, string? catalogPath, string? bundledRoomsPath) = ResolvePaths();
        Directory.CreateDirectory(dataRoot);
        string dbPath = Path.Combine(dataRoot, "auralizer.db");
        string anechoicsRoot = Path.Combine(dataRoot, "anechoics");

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
        services.AddSingleton<IConcertArchiveImporter, ConcertArchiveImporter>();
        services.AddSingleton<IDataSeeder, CatalogSeeder>();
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
        services.AddSingleton(sp => new SourcesViewModel(
            sp.GetRequiredService<AudioSourceService>(),
            sp.GetRequiredService<IAudioEnginePort>(),
            sp.GetRequiredService<IFilePickerService>(),
            sp.GetRequiredService<IConcertArchiveImporter>(),
            anechoicsRoot));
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
            new SeedOptions(dataRoot, catalogPath, bundledRoomsPath),
            sp.GetRequiredService<IAppUpdateService>()));

        ServiceProvider provider = services.BuildServiceProvider();
        AuralizerDbContext db = provider.GetRequiredService<AuralizerDbContext>();
        db.Database.EnsureCreated();
        EnsureRoomCatalogIdColumn(db);

        return new AppRuntimeHost(provider, new SeedOptions(dataRoot, catalogPath, bundledRoomsPath));
    }

    private static void EnsureRoomCatalogIdColumn(AuralizerDbContext db)
    {
        DbConnection connection = db.Database.GetDbConnection();
        bool wasClosed = connection.State != System.Data.ConnectionState.Open;
        if (wasClosed)
        {
            connection.Open();
        }

        try
        {
            List<string> columns = [];
            using (DbCommand pragma = connection.CreateCommand())
            {
                pragma.CommandText = "PRAGMA table_info('rooms');";
                using DbDataReader reader = pragma.ExecuteReader();
                while (reader.Read())
                {
                    if (!reader.IsDBNull(1))
                    {
                        columns.Add(reader.GetString(1));
                    }
                }
            }

            if (columns.Count == 0 || columns.Contains("CatalogRoomId", StringComparer.OrdinalIgnoreCase))
            {
                return;
            }

            string? priorRoomIdColumn = columns.FirstOrDefault(c =>
                c.EndsWith("RoomId", StringComparison.OrdinalIgnoreCase) &&
                !string.Equals(c, "CatalogRoomId", StringComparison.OrdinalIgnoreCase));

            using DbCommand alter = connection.CreateCommand();
            alter.CommandText = priorRoomIdColumn is not null
                ? $"ALTER TABLE rooms RENAME COLUMN \"{priorRoomIdColumn}\" TO \"CatalogRoomId\";"
                : "ALTER TABLE rooms ADD COLUMN \"CatalogRoomId\" INTEGER NULL;";
            alter.ExecuteNonQuery();
        }
        finally
        {
            if (wasClosed)
            {
                connection.Close();
            }
        }
    }

    private static (string DataRoot, string? CatalogPath, string? BundledRoomsPath) ResolvePaths()
    {
        string? repoRoot = null;
        DirectoryInfo? dir = new(AppContext.BaseDirectory);
        while (dir is not null)
        {
            if (File.Exists(Path.Combine(dir.FullName, "Auralizer.sln")))
            {
                repoRoot = dir.FullName;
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

        string localBundledRooms = Path.Combine(AppContext.BaseDirectory, "assets", "rooms");
        string? bundledRoomsPath = Directory.Exists(localBundledRooms)
            ? localBundledRooms
            : (repoRoot is not null ? Path.Combine(repoRoot, "assets", "rooms") : null);
        if (bundledRoomsPath is not null && !Directory.Exists(bundledRoomsPath))
        {
            bundledRoomsPath = null;
        }

        return (dataRoot, catalogPath, bundledRoomsPath);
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
