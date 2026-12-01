using Auralizer.Domain.Entities;
using Auralizer.Domain.ValueObjects;
using Auralizer.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace Auralizer.Tests.Infrastructure;

public sealed class SqliteRepositoriesTests : IDisposable
{
    private readonly string _dbPath = Path.Combine(Path.GetTempPath(), $"auralizer_test_{Guid.NewGuid():N}.db");

    private AuralizerDbContext CreateDbContext()
    {
        DbContextOptions<AuralizerDbContext> options = new DbContextOptionsBuilder<AuralizerDbContext>()
            .UseSqlite($"Data Source={_dbPath}")
            .Options;

        AuralizerDbContext context = new(options);
        context.Database.EnsureCreated();
        return context;
    }

    [Fact]
    public async Task RepositoriesSupportFullCrudRoundTrip()
    {
        await using (AuralizerDbContext db = CreateDbContext())
        {
            SqliteUserProfileRepository userRepo = new(db);
            SqliteAcousticMaterialRepository matRepo = new(db);
            SqliteRoomRepository roomRepo = new(db);
            SqliteAudioSourceRepository sourceRepo = new(db);

            UserProfile user = new(Guid.NewGuid(), "Alice", @"C:\hrtf\alice.sofa", "Alice HRTF", isDefault: true);
            await userRepo.AddAsync(user);

            AcousticMaterial material = new(
                Guid.NewGuid(),
                10,
                "MAT_010",
                AcousticSpectrum.Uniform(0.25f),
                AcousticSpectrum.Uniform(0.15f),
                colorHex: "#AABBCC");
            await matRepo.UpsertRangeAsync([material]);

            Room room = new(
                Guid.NewGuid(),
                7,
                "Musikverein",
                "Grande salle",
                @"C:\rooms\Musikverein.glb",
                @"C:\rooms\Musikverein.glb",
                @"C:\rooms\materials.glb",
                49,
                98,
                15000f,
                4000f,
                new BoundingBox3D(new Vector3D(-10f, 0f, -20f), new Vector3D(10f, 18f, 25f)),
                isSeeded: true);
            await roomRepo.AddAsync(room);

            AudioSource source = new(
                Guid.NewGuid(),
                "Mozart — violin1",
                @"C:\audio\mozart\violin1.wav",
                null,
                "Strings",
                "Mozart",
                "violin",
                new AudioFormatInfo(48000, 1, 24, 110.5),
                isSeeded: true);
            await sourceRepo.AddAsync(source);
        }

        await using (AuralizerDbContext db = CreateDbContext())
        {
            SqliteUserProfileRepository userRepo = new(db);
            SqliteAcousticMaterialRepository matRepo = new(db);
            SqliteRoomRepository roomRepo = new(db);
            SqliteAudioSourceRepository sourceRepo = new(db);

            UserProfile? loadedUser = await userRepo.GetDefaultAsync();
            Assert.NotNull(loadedUser);
            Assert.Equal("Alice", loadedUser.Name);

            AcousticMaterial? loadedMat = await matRepo.GetByCatalogIdAsync(10);
            Assert.NotNull(loadedMat);
            Assert.Equal(0.25f, loadedMat.Absorption[0], precision: 4);

            Room? loadedRoom = await roomRepo.GetByNameAsync("Musikverein");
            Assert.NotNull(loadedRoom);
            Assert.Equal(49, loadedRoom.SurfaceCount);
            Assert.Equal(15000f, loadedRoom.ApproximateVolumeM3);

            IReadOnlyList<AudioSource> mozartSources = await sourceRepo.GetByWorkGroupAsync("Mozart");
            Assert.Single(mozartSources);
            Assert.Equal(48000, mozartSources[0].Format.SampleRate);
        }
    }

    public void Dispose()
    {
        Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
        if (File.Exists(_dbPath))
        {
            File.Delete(_dbPath);
        }
    }
}
