using System.Text;
using Auralizer.Application.Services;
using Auralizer.Domain.Entities;
using Auralizer.Domain.ValueObjects;
using Auralizer.Infrastructure.Assets;
using Auralizer.Infrastructure.Persistence;
using Auralizer.UI.ViewModels;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace Auralizer.Tests.UI;

public sealed class UsersViewModelTests : IDisposable
{
    private readonly string _tempDir = Path.Combine(Path.GetTempPath(), $"auralizer_uivm_{Guid.NewGuid():N}");
    private readonly string _dbPath;

    public UsersViewModelTests()
    {
        Directory.CreateDirectory(_tempDir);
        _dbPath = Path.Combine(_tempDir, "users.db");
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
    public async Task UsersViewModelSupportsCrudValidationAndHrtfActivation()
    {
        string sofaPath = Path.Combine(_tempDir, "ku100.sofa");
        byte[] sofaBytes = new byte[256];
        byte[] magic = [0x89, 0x48, 0x44, 0x46, 0x0D, 0x0A, 0x1A, 0x0A];
        magic.CopyTo(sofaBytes, 0);
        Encoding.ASCII.GetBytes("SOFAConventions=SimpleFreeFieldHRIR").CopyTo(sofaBytes, 32);
        await File.WriteAllBytesAsync(sofaPath, sofaBytes);

        string badSofa = Path.Combine(_tempDir, "bad.sofa");
        await File.WriteAllBytesAsync(badSofa, new byte[128]);

        await using AuralizerDbContext db = CreateDb();
        UserProfileService service = new(new SqliteUserProfileRepository(db), new SofaFileValidator());
        using FakeAudioEnginePort engine = new();
        FakeFilePickerService picker = new() { NextSofaPath = sofaPath };

        UsersViewModel vm = new(service, engine, picker);
        await vm.LoadAsync();
        Assert.Empty(vm.Users);

        vm.EditorName = "Bad User";
        vm.EditorHrtfPath = badSofa;
        await vm.SaveUserAsync();
        Assert.NotEmpty(vm.ErrorMessage);
        Assert.Empty(vm.Users);

        await vm.BrowseSofaAsync();
        Assert.Equal(sofaPath, vm.EditorHrtfPath);

        vm.EditorName = "Alice";
        vm.EditorIsDefault = true;
        await vm.SaveUserAsync();

        UserProfile created = Assert.Single(vm.Users);
        Assert.Equal("Alice", created.Name);
        Assert.Contains(sofaPath, engine.LoadedHrtfs);

        vm.SelectedUser = created;
        vm.EditorName = "Alice Updated";
        await vm.SaveUserAsync();
        Assert.Equal("Alice Updated", vm.Users[0].Name);

        await vm.DeleteSelectedUserAsync();
        Assert.Empty(vm.Users);
    }

    [Fact]
    public async Task PlayLocalizationTestPositionsSourceRelativeToListenerAndRestoresReverb()
    {
        await using AuralizerDbContext db = CreateDb();
        UserProfileService service = new(new SqliteUserProfileRepository(db), new SofaFileValidator());
        using FakeAudioEnginePort engine = new();
        FakeFilePickerService picker = new();
        UsersViewModel vm = new(service, engine, picker)
        {
            ListenerTransformProvider = () => new Transform3D(
                new Vector3D(20f, 2.5f, -5f),
                Vector3D.ForwardDefault,
                Vector3D.UnitY),
            ActiveRoomBoundsProvider = () => new BoundingBox3D(
                new Vector3D(10f, 0f, -15f),
                new Vector3D(30f, 12f, 5f)),
        };
        bool restored = false;
        vm.RestoreReverbSettingsAction = () =>
        {
            restored = true;
            engine.SetReverbWetMix(0.42f);
        };

        await vm.PlayLocalizationTestAsync();

        Assert.Equal(3, engine.RecordedSourcePositions.Count);
        Assert.Equal(new Vector3D(18f, 2.5f, -5f), engine.RecordedSourcePositions[0]);
        Assert.Equal(new Vector3D(20f, 2.5f, -7f), engine.RecordedSourcePositions[1]);
        Assert.Equal(new Vector3D(22f, 2.5f, -5f), engine.RecordedSourcePositions[2]);
        Assert.Equal(9990u, engine.LastRemovedSourceId);
        Assert.True(restored);
        Assert.True(engine.WetMixHistory.Count >= 2);
        Assert.Equal(0f, engine.WetMixHistory[0]);
        Assert.Equal(0.42f, engine.LastWetMix);
        Assert.False(vm.IsTestingLocalization);
        Assert.Equal(string.Empty, vm.ErrorMessage);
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
