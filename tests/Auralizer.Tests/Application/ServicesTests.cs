using System.Text;
using Auralizer.Application.Services;
using Auralizer.Domain.Entities;
using Auralizer.Infrastructure.Assets;
using Auralizer.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace Auralizer.Tests.Application;

public sealed class ServicesTests : IDisposable
{
    private readonly string _tempDir = Path.Combine(Path.GetTempPath(), $"auralizer_svc_{Guid.NewGuid():N}");
    private readonly string _dbPath;

    public ServicesTests()
    {
        Directory.CreateDirectory(_tempDir);
        _dbPath = Path.Combine(_tempDir, "services.db");
    }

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
    public async Task UserProfileServiceValidatesSofaAndManagesSingleDefault()
    {
        string sofa1 = CreateValidSofaFile("u1.sofa");
        string sofa2 = CreateValidSofaFile("u2.sofa");
        string badSofa = Path.Combine(_tempDir, "invalid.sofa");
        await File.WriteAllBytesAsync(badSofa, new byte[128]);

        await using AuralizerDbContext db = CreateDbContext();
        UserProfileService service = new(new SqliteUserProfileRepository(db), new SofaFileValidator());

        await Assert.ThrowsAsync<InvalidDataException>(() => service.CreateAsync("Invalid", badSofa));

        UserProfile first = await service.CreateAsync("User 1", sofa1, isDefault: true);
        UserProfile second = await service.CreateAsync("User 2", sofa2, isDefault: true);

        IReadOnlyList<UserProfile> all = await service.GetAllAsync();
        Assert.Equal(2, all.Count);
        Assert.False(all.Single(u => u.Id == first.Id).IsDefault);
        Assert.True(all.Single(u => u.Id == second.Id).IsDefault);
    }

    [Fact]
    public async Task RoomAndSourceServicesImportAssetsIntoRepository()
    {
        string roomGlb = Path.Combine(_tempDir, "hall.glb");
        Infrastructure.SharpGltfRoomGeometryLoaderTests.WriteSyntheticBoxRoomGlb(roomGlb, 4f, 3f, 5f);

        string wavPath = Path.Combine(_tempDir, "cello.wav");
        Infrastructure.WavMetadataReaderTests.WriteSyntheticWav(wavPath, 44100, 1, 16, 1.5);

        await using AuralizerDbContext db = CreateDbContext();
        RoomService roomService = new(new SqliteRoomRepository(db), new SharpGltfRoomGeometryLoader());
        AudioSourceService sourceService = new(new SqliteAudioSourceRepository(db), new WavMetadataReader());

        Room room = await roomService.ImportFromGlbAsync(string.Empty, "Test room", roomGlb, roomGlb);
        AudioSource source = await sourceService.ImportWavAsync("Cello", wavPath, category: "Strings");

        Assert.Equal("SyntheticHall", room.Name);
        Assert.Equal(60f, room.ApproximateVolumeM3, precision: 3);
        Assert.Equal(44100, source.Format.SampleRate);
        Assert.Equal(1.5, source.Format.DurationSeconds, precision: 2);
    }

    private string CreateValidSofaFile(string fileName)
    {
        string path = Path.Combine(_tempDir, fileName);
        byte[] content = new byte[256];
        byte[] magic = [0x89, 0x48, 0x44, 0x46, 0x0D, 0x0A, 0x1A, 0x0A];
        magic.CopyTo(content, 0);
        Encoding.ASCII.GetBytes("SOFAConventions=SimpleFreeFieldHRIR").CopyTo(content, 32);
        File.WriteAllBytes(path, content);
        return path;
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
