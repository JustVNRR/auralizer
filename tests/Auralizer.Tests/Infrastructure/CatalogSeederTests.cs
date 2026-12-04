using System.IO.Compression;
using System.Text;
using Auralizer.Application.Ports;
using Auralizer.Application.Services;
using Auralizer.Domain.Entities;
using Auralizer.Domain.ValueObjects;
using Auralizer.Infrastructure.Assets;
using Auralizer.Infrastructure.Persistence;
using Auralizer.Infrastructure.Seeding;
using Auralizer.Tests.UI;
using Auralizer.UI.ViewModels;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace Auralizer.Tests.Infrastructure;

public sealed class CatalogSeederTests : IDisposable
{
    private readonly string _tempDir = Path.Combine(Path.GetTempPath(), $"auralizer_seed_{Guid.NewGuid():N}");

    public CatalogSeederTests()
    {
        Directory.CreateDirectory(_tempDir);
    }

    [Fact]
    public async Task SeederPopulatesBundledAssetsScansAnechoicsAndIsIdempotent()
    {
        string bundledAssetsRoot = Path.Combine(_tempDir, "bundled_assets");
        string dataRoot = Path.Combine(_tempDir, "data");
        Directory.CreateDirectory(dataRoot);
        string dbPath = Path.Combine(dataRoot, "auralizer.db");
        string manifestPath = Path.Combine(bundledAssetsRoot, "hrtf", "catalog.json");
        string roomsDir = Path.Combine(bundledAssetsRoot, "rooms");

        PrepareSyntheticBundledAssets(bundledAssetsRoot, manifestPath);
        PrepareSyntheticAnechoicsInData(dataRoot);

        DbContextOptions<AuralizerDbContext> options = new DbContextOptionsBuilder<AuralizerDbContext>()
            .UseSqlite($"Data Source={dbPath}")
            .Options;

        await using AuralizerDbContext db = new(options);
        await db.Database.EnsureCreatedAsync();

        CatalogSeeder seeder = CreateSeeder(db);
        SeedOptions seedOptions = new(dataRoot, manifestPath, roomsDir);

        SeedSummary firstRun = await seeder.SeedAsync(seedOptions);
        SeedSummary secondRun = await seeder.SeedAsync(seedOptions);

        Assert.Equal(1, firstRun.UsersAdded);
        Assert.Equal(1, firstRun.MaterialsAdded);
        Assert.Equal(1, firstRun.RoomsAdded);
        Assert.Equal(4, firstRun.SourcesAdded);

        Assert.Equal(0, secondRun.UsersAdded);
        Assert.Equal(0, secondRun.MaterialsAdded);
        Assert.Equal(0, secondRun.RoomsAdded);
        Assert.Equal(0, secondRun.SourcesAdded);

        Assert.Single(await db.UserProfiles.ToListAsync());
        Assert.Single(await db.Rooms.ToListAsync());
        List<AudioSource> sources = await db.AudioSources.ToListAsync();
        Assert.Equal(4, sources.Count);
        Assert.Contains(sources, s => s.Category == "Solo / Reference" && s.Name == "solo_voice");
        Assert.Contains(sources, s => s.WorkGroup == "Mozart");
        Assert.Contains(sources, s => s.WorkGroup == "Beethoven");
        Assert.Contains(sources, s => s.WorkGroup == "Mahler");
    }

    [Fact]
    public async Task SeederExcludesStudioAndRemovesPreviouslySeededStudio()
    {
        string bundledAssetsRoot = Path.Combine(_tempDir, "bundled_studio");
        string dataRoot = Path.Combine(_tempDir, "data_studio");
        Directory.CreateDirectory(dataRoot);
        string dbPath = Path.Combine(dataRoot, "auralizer.db");
        string manifestPath = Path.Combine(bundledAssetsRoot, "hrtf", "catalog.json");
        string roomsDir = Path.Combine(bundledAssetsRoot, "rooms");

        PrepareSyntheticBundledAssets(bundledAssetsRoot, manifestPath);
        string studioGlb = Path.Combine(roomsDir, "Studio.glb");
        SharpGltfRoomGeometryLoaderTests.WriteSyntheticBoxRoomGlb(studioGlb, 5f, 3f, 6f);

        DbContextOptions<AuralizerDbContext> options = new DbContextOptionsBuilder<AuralizerDbContext>()
            .UseSqlite($"Data Source={dbPath}")
            .Options;

        await using AuralizerDbContext db = new(options);
        await db.Database.EnsureCreatedAsync();

        SqliteRoomRepository roomRepo = new(db);
        await roomRepo.AddAsync(new Room(
            Guid.NewGuid(),
            6,
            "Studio",
            "Seeded studio",
            studioGlb,
            studioGlb,
            null,
            19,
            38,
            90f,
            126f,
            new BoundingBox3D(new Vector3D(0f, 0f, -6f), new Vector3D(5f, 3f, 0f)),
            isSeeded: true));

        CatalogSeeder seeder = CreateSeeder(db);
        SeedSummary summary = await seeder.SeedAsync(new SeedOptions(dataRoot, manifestPath, roomsDir));

        Assert.Equal(1, summary.RoomsAdded);
        IReadOnlyList<Room> persistedRooms = await roomRepo.GetAllAsync();
        Room onlyRoom = Assert.Single(persistedRooms);
        Assert.DoesNotContain(persistedRooms, r => string.Equals(r.Name, "Studio", StringComparison.OrdinalIgnoreCase));
        Assert.NotEqual("Studio", onlyRoom.Name);
    }

    [Fact]
    public async Task SeedAsyncFromRepoBundledAssetsSeedsDefaultHrtfMaterialsAndFiveRooms()
    {
        string assetsDir = FindRepoAssetsDirectory();
        string dataRoot = Path.Combine(_tempDir, "repo_bundled_data");
        Directory.CreateDirectory(dataRoot);
        string dbPath = Path.Combine(dataRoot, "auralizer.db");

        DbContextOptions<AuralizerDbContext> options = new DbContextOptionsBuilder<AuralizerDbContext>()
            .UseSqlite($"Data Source={dbPath}")
            .Options;

        await using AuralizerDbContext db = new(options);
        await db.Database.EnsureCreatedAsync();

        CatalogSeeder seeder = CreateSeeder(db);
        SeedOptions seedOptions = new(
            dataRoot,
            HrtfCatalogManifestPath: Path.Combine(assetsDir, "hrtf", "catalog.json"),
            BundledRoomsRootPath: Path.Combine(assetsDir, "rooms"));

        SeedSummary firstRun = await seeder.SeedAsync(seedOptions);
        SeedSummary secondRun = await seeder.SeedAsync(seedOptions);

        Assert.Equal(1, firstRun.UsersAdded);
        Assert.Equal(69, firstRun.MaterialsAdded);
        Assert.Equal(5, firstRun.RoomsAdded);
        Assert.Equal(0, firstRun.SourcesAdded);

        Assert.Equal(0, secondRun.UsersAdded);
        Assert.Equal(0, secondRun.MaterialsAdded);
        Assert.Equal(0, secondRun.RoomsAdded);
        Assert.Equal(0, secondRun.SourcesAdded);

        UserProfile defaultUser = Assert.Single(await db.UserProfiles.ToListAsync());
        Assert.True(defaultUser.IsDefault);
        Assert.True(File.Exists(defaultUser.HrtfFilePath));
        Assert.Equal("hrtfGardnerDiff.sofa", Path.GetFileName(defaultUser.HrtfFilePath));

        List<Room> rooms = await db.Rooms.ToListAsync();
        Assert.Equal(5, rooms.Count);
        foreach (Room room in rooms)
        {
            Assert.True(File.Exists(room.AcousticModelPath), $"Maquette acoustique manquante : {room.AcousticModelPath}");
            Assert.True(File.Exists(room.VisualModelPath), $"Maquette visuelle manquante : {room.VisualModelPath}");
            Assert.NotEqual(room.AcousticModelPath, room.VisualModelPath);
        }
    }

    [Fact]
    public async Task SourcesViewModelImportConcertZipExtractsAndIndexesSafely()
    {
        string dataRoot = Path.Combine(_tempDir, "zip_import_data");
        string anechoicsDir = Path.Combine(dataRoot, "anechoics");
        Directory.CreateDirectory(dataRoot);
        string dbPath = Path.Combine(dataRoot, "auralizer.db");

        string zipPath = Path.Combine(_tempDir, "concert.zip");
        string tempWav1 = Path.Combine(_tempDir, "imp_violin.wav");
        string tempWav2 = Path.Combine(_tempDir, "imp_horn.wav");
        WavMetadataReaderTests.WriteSyntheticWav(tempWav1, 48000, 1, 16, 1.0);
        WavMetadataReaderTests.WriteSyntheticWav(tempWav2, 48000, 1, 16, 1.0);

        using (ZipArchive zip = ZipFile.Open(zipPath, ZipArchiveMode.Create))
        {
            zip.CreateEntryFromFile(tempWav1, "bruckner/violin1.wav");
            zip.CreateEntryFromFile(tempWav2, "bruckner/horn1.wav");
            zip.CreateEntryFromFile(tempWav1, "../../evil_traversal.wav");
        }

        DbContextOptions<AuralizerDbContext> options = new DbContextOptionsBuilder<AuralizerDbContext>()
            .UseSqlite($"Data Source={dbPath}")
            .Options;

        await using AuralizerDbContext db = new(options);
        await db.Database.EnsureCreatedAsync();

        SqliteAudioSourceRepository sourceRepo = new(db);
        WavMetadataReader wavReader = new();
        ConcertArchiveImporter importer = new(sourceRepo, wavReader);
        FakeFilePickerService picker = new() { NextZipPath = zipPath };
        using FakeAudioEnginePort engine = new();

        SourcesViewModel vm = new(
            new AudioSourceService(sourceRepo, wavReader),
            engine,
            picker,
            importer,
            anechoicsDir);

        await vm.ImportConcertZipCommand.ExecuteAsync(null);

        Assert.Equal(string.Empty, vm.ErrorMessage);
        Assert.Contains("2 piste(s)", vm.StatusMessage, StringComparison.Ordinal);
        Assert.Equal(2, vm.Sources.Count);
        Assert.False(File.Exists(Path.Combine(_tempDir, "evil_traversal.wav")));
    }

    private static CatalogSeeder CreateSeeder(AuralizerDbContext db)
    {
        SqliteAudioSourceRepository sourceRepo = new(db);
        WavMetadataReader wavReader = new();
        return new CatalogSeeder(
            new SqliteUserProfileRepository(db),
            new SqliteAcousticMaterialRepository(db),
            new SqliteRoomRepository(db),
            sourceRepo,
            new SharpGltfRoomGeometryLoader(),
            new SofaFileValidator(),
            wavReader,
            new ConcertArchiveImporter(sourceRepo, wavReader));
    }

    private static string FindRepoAssetsDirectory()
    {
        DirectoryInfo? dir = new(AppContext.BaseDirectory);
        while (dir is not null)
        {
            string candidate = Path.Combine(dir.FullName, "assets");
            if (Directory.Exists(Path.Combine(candidate, "rooms")) &&
                Directory.Exists(Path.Combine(candidate, "hrtf")))
            {
                return candidate;
            }

            dir = dir.Parent;
        }

        throw new DirectoryNotFoundException("Répertoire 'assets/' introuvable depuis le dossier de test.");
    }

    private static void PrepareSyntheticBundledAssets(string bundledRoot, string manifestPath)
    {
        string hrtfDir = Path.Combine(bundledRoot, "hrtf");
        string roomsDir = Path.Combine(bundledRoot, "rooms");
        Directory.CreateDirectory(hrtfDir);
        Directory.CreateDirectory(roomsDir);

        byte[] sofaBytes = new byte[256];
        byte[] magic = [0x89, 0x48, 0x44, 0x46, 0x0D, 0x0A, 0x1A, 0x0A];
        magic.CopyTo(sofaBytes, 0);
        Encoding.ASCII.GetBytes("SOFAConventions=SimpleFreeFieldHRIR").CopyTo(sofaBytes, 32);
        File.WriteAllBytes(Path.Combine(hrtfDir, "hrtfGardnerDiff.sofa"), sofaBytes);

        File.WriteAllText(manifestPath, """
            [
              {
                "id": "gardner-diff",
                "displayName": "Gardner Diffuse-Field",
                "fileName": "hrtfGardnerDiff.sofa",
                "isDefault": true
              }
            ]
            """);

        SharpGltfRoomGeometryLoaderTests.WriteSyntheticMaterialsGlb(Path.Combine(roomsDir, "materials.glb"));
        SharpGltfRoomGeometryLoaderTests.WriteSyntheticBoxRoomGlb(Path.Combine(roomsDir, "Hall.glb"), 4f, 3f, 5f);
    }

    private void PrepareSyntheticAnechoicsInData(string dataRoot)
    {
        string anechoicsDir = Path.Combine(dataRoot, "anechoics");
        string folderConcertDir = Path.Combine(anechoicsDir, "mahler");
        Directory.CreateDirectory(anechoicsDir);
        Directory.CreateDirectory(folderConcertDir);

        WavMetadataReaderTests.WriteSyntheticWav(Path.Combine(anechoicsDir, "solo_voice.wav"), 48000, 1, 16, 1.0);
        WavMetadataReaderTests.WriteSyntheticWav(Path.Combine(folderConcertDir, "cello1.wav"), 48000, 1, 16, 1.0);

        string tempWav1 = Path.Combine(_tempDir, "violin1.wav");
        string tempWav2 = Path.Combine(_tempDir, "trumpet1.wav");
        WavMetadataReaderTests.WriteSyntheticWav(tempWav1, 44100, 1, 16, 1.0);
        WavMetadataReaderTests.WriteSyntheticWav(tempWav2, 44100, 1, 16, 1.0);

        using ZipArchive zip = ZipFile.Open(Path.Combine(anechoicsDir, "PHENICX-Anechoic_1.zip"), ZipArchiveMode.Create);
        zip.CreateEntryFromFile(tempWav1, "PHENICX-Anechoic/audio/mozart/violin1.wav");
        zip.CreateEntryFromFile(tempWav2, "PHENICX-Anechoic/audio/beethoven/trumpet1.wav");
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
