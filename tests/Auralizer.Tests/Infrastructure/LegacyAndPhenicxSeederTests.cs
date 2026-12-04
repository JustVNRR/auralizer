using System.IO.Compression;
using System.Text;
using Auralizer.Application.Ports;
using Auralizer.Domain.Entities;
using Auralizer.Domain.ValueObjects;
using Auralizer.Infrastructure.Assets;
using Auralizer.Infrastructure.Persistence;
using Auralizer.Infrastructure.Seeding;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace Auralizer.Tests.Infrastructure;

public sealed class LegacyAndPhenicxSeederTests : IDisposable
{
    private readonly string _tempDir = Path.Combine(Path.GetTempPath(), $"auralizer_seed_{Guid.NewGuid():N}");

    public LegacyAndPhenicxSeederTests()
    {
        Directory.CreateDirectory(_tempDir);
    }

    [Fact]
    public async Task SeederPopulatesEntitiesAndIsIdempotent()
    {
        string legacyRoot = Path.Combine(_tempDir, "legacy_assets");
        string dataRoot = Path.Combine(_tempDir, "data");
        Directory.CreateDirectory(dataRoot);
        string dbPath = Path.Combine(dataRoot, "auralizer.db");
        string manifestPath = Path.Combine(_tempDir, "catalog.json");

        PrepareSyntheticLegacyTree(legacyRoot, manifestPath);

        DbContextOptions<AuralizerDbContext> options = new DbContextOptionsBuilder<AuralizerDbContext>()
            .UseSqlite($"Data Source={dbPath}")
            .Options;

        await using AuralizerDbContext db = new(options);
        await db.Database.EnsureCreatedAsync();

        LegacyAndPhenicxSeeder seeder = new(
            new SqliteUserProfileRepository(db),
            new SqliteAcousticMaterialRepository(db),
            new SqliteRoomRepository(db),
            new SqliteAudioSourceRepository(db),
            new SharpGltfRoomGeometryLoader(),
            new SofaFileValidator(),
            new WavMetadataReader());

        SeedOptions seedOptions = new(dataRoot, legacyRoot, manifestPath);

        SeedSummary firstRun = await seeder.SeedAsync(seedOptions);
        SeedSummary secondRun = await seeder.SeedAsync(seedOptions);

        Assert.Equal(1, firstRun.UsersAdded);
        Assert.Equal(1, firstRun.MaterialsAdded);
        Assert.Equal(1, firstRun.RoomsAdded);
        Assert.Equal(3, firstRun.SourcesAdded);

        Assert.Equal(0, secondRun.UsersAdded);
        Assert.Equal(0, secondRun.MaterialsAdded);
        Assert.Equal(0, secondRun.RoomsAdded);
        Assert.Equal(0, secondRun.SourcesAdded);

        Assert.Single(await db.UserProfiles.ToListAsync());
        Assert.Single(await db.Rooms.ToListAsync());
        Assert.Equal(3, (await db.AudioSources.ToListAsync()).Count);
    }

    [Fact]
    public async Task SeederExcludesStudioAndRemovesPreviouslySeededStudio()
    {
        string legacyRoot = Path.Combine(_tempDir, "legacy_studio");
        string dataRoot = Path.Combine(_tempDir, "data_studio");
        Directory.CreateDirectory(dataRoot);
        string dbPath = Path.Combine(dataRoot, "auralizer.db");
        string manifestPath = Path.Combine(_tempDir, "catalog_studio.json");

        PrepareSyntheticLegacyTree(legacyRoot, manifestPath);
        string studioGlb = Path.Combine(legacyRoot, "soundstage", "rooms", "Studio.glb");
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
            "Legacy seeded studio",
            studioGlb,
            studioGlb,
            null,
            19,
            38,
            90f,
            126f,
            new BoundingBox3D(new Vector3D(0f, 0f, -6f), new Vector3D(5f, 3f, 0f)),
            isSeeded: true));

        LegacyAndPhenicxSeeder seeder = new(
            new SqliteUserProfileRepository(db),
            new SqliteAcousticMaterialRepository(db),
            roomRepo,
            new SqliteAudioSourceRepository(db),
            new SharpGltfRoomGeometryLoader(),
            new SofaFileValidator(),
            new WavMetadataReader());

        SeedSummary summary = await seeder.SeedAsync(new SeedOptions(dataRoot, legacyRoot, manifestPath));

        Assert.Equal(1, summary.RoomsAdded);
        IReadOnlyList<Room> persistedRooms = await roomRepo.GetAllAsync();
        Room onlyRoom = Assert.Single(persistedRooms);
        Assert.DoesNotContain(persistedRooms, r => string.Equals(r.Name, "Studio", StringComparison.OrdinalIgnoreCase));
        Assert.NotEqual("Studio", onlyRoom.Name);
    }

    [Fact]
    public async Task SeedAsyncFromBundledAssetsSeedsDefaultHrtfMaterialsAndFiveRooms()
    {
        string assetsDir = FindRepoAssetsDirectory();
        string dataRoot = Path.Combine(_tempDir, "bundled_data");
        Directory.CreateDirectory(dataRoot);
        string dbPath = Path.Combine(dataRoot, "auralizer.db");

        DbContextOptions<AuralizerDbContext> options = new DbContextOptionsBuilder<AuralizerDbContext>()
            .UseSqlite($"Data Source={dbPath}")
            .Options;

        await using AuralizerDbContext db = new(options);
        await db.Database.EnsureCreatedAsync();

        LegacyAndPhenicxSeeder seeder = new(
            new SqliteUserProfileRepository(db),
            new SqliteAcousticMaterialRepository(db),
            new SqliteRoomRepository(db),
            new SqliteAudioSourceRepository(db),
            new SharpGltfRoomGeometryLoader(),
            new SofaFileValidator(),
            new WavMetadataReader());

        SeedOptions seedOptions = new(
            dataRoot,
            LegacyAssetsRootPath: null,
            HrtfCatalogManifestPath: Path.Combine(assetsDir, "hrtf", "catalog.json"),
            VisualRoomsRootPath: Path.Combine(assetsDir, "rooms"));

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

    private static void PrepareSyntheticLegacyTree(string legacyRoot, string manifestPath)
    {
        string hrtfDir = Path.Combine(legacyRoot, "hrtf");
        string soundstageDir = Path.Combine(legacyRoot, "soundstage");
        string roomsDir = Path.Combine(soundstageDir, "rooms");
        string anechoicsDir = Path.Combine(soundstageDir, "anechoics");
        Directory.CreateDirectory(hrtfDir);
        Directory.CreateDirectory(roomsDir);
        Directory.CreateDirectory(anechoicsDir);

        byte[] sofaBytes = new byte[256];
        byte[] magic = [0x89, 0x48, 0x44, 0x46, 0x0D, 0x0A, 0x1A, 0x0A];
        magic.CopyTo(sofaBytes, 0);
        Encoding.ASCII.GetBytes("SOFAConventions=SimpleFreeFieldHRIR").CopyTo(sofaBytes, 32);
        File.WriteAllBytes(Path.Combine(hrtfDir, "hrtfGardnerDiff.sofa"), sofaBytes);

        File.WriteAllText(manifestPath, """
            [
              {
                "id": "gardner-diff",
                "displayName": "Gardner Diffuse-Field (Legacy)",
                "fileName": "hrtfGardnerDiff.sofa",
                "isDefault": true
              }
            ]
            """);

        SharpGltfRoomGeometryLoaderTests.WriteSyntheticMaterialsGlb(Path.Combine(soundstageDir, "materials.glb"));
        SharpGltfRoomGeometryLoaderTests.WriteSyntheticBoxRoomGlb(Path.Combine(roomsDir, "Hall.glb"), 4f, 3f, 5f);

        WavMetadataReaderTests.WriteSyntheticWav(Path.Combine(anechoicsDir, "solo_voice.wav"), 48000, 1, 16, 1.0);

        string tempWav1 = Path.Combine(legacyRoot, "violin1.wav");
        string tempWav2 = Path.Combine(legacyRoot, "trumpet1.wav");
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
