using Auralizer.Application.Services;
using Auralizer.Domain.Entities;
using Auralizer.Infrastructure.Assets;
using Auralizer.Infrastructure.Persistence;
using Auralizer.Tests.Infrastructure;
using Auralizer.UI.ViewModels;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace Auralizer.Tests.UI;

public sealed class RoomsViewModelTests : IDisposable
{
    private readonly string _tempDir = Path.Combine(Path.GetTempPath(), $"auralizer_roomvm_{Guid.NewGuid():N}");
    private readonly string _dbPath;

    public RoomsViewModelTests()
    {
        Directory.CreateDirectory(_tempDir);
        _dbPath = Path.Combine(_tempDir, "rooms.db");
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
    public async Task RoomsViewModelImportsEditsLoadsIntoEngineAndDeletesRoom()
    {
        string roomGlb = Path.Combine(_tempDir, "hall.glb");
        SharpGltfRoomGeometryLoaderTests.WriteSyntheticBoxRoomGlb(roomGlb, 6f, 4f, 8f);

        await using AuralizerDbContext db = CreateDb();
        SqliteRoomRepository roomRepo = new(db);
        SqliteAcousticMaterialRepository matRepo = new(db);
        SharpGltfRoomGeometryLoader loader = new();
        RoomService roomService = new(roomRepo, loader);
        using FakeAudioEnginePort engine = new();
        FakeFilePickerService picker = new() { NextGlbPath = roomGlb };

        RoomsViewModel vm = new(roomService, matRepo, loader, engine, picker);
        await vm.LoadAsync();
        await vm.BrowseVisualGlbAsync();
        vm.EditorDescription = "Salle synthétique";
        await vm.SaveRoomAsync();

        Room imported = Assert.Single(vm.Rooms);
        Assert.Equal("hall", imported.Name);

        await vm.LoadSelectedRoomIntoEngineAsync();
        Assert.Contains("SyntheticHall", engine.LoadedRoomNames);
        Assert.True(engine.FlushCalled);

        vm.EditorDescription = "Description mise à jour";
        await vm.SaveRoomAsync();
        Assert.Equal("Description mise à jour", vm.Rooms[0].Description);

        await vm.DeleteSelectedRoomAsync();
        Assert.Empty(vm.Rooms);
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
