using Auralizer.Application.Services;
using Auralizer.Infrastructure.Assets;
using Auralizer.Infrastructure.Persistence;
using Auralizer.Tests.Infrastructure;
using Auralizer.UI.ViewModels;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace Auralizer.Tests.UI;

public sealed class SourcesViewModelTests : IDisposable
{
    private readonly string _tempDir = Path.Combine(Path.GetTempPath(), $"auralizer_srcvm_{Guid.NewGuid():N}");
    private readonly string _dbPath;

    public SourcesViewModelTests()
    {
        Directory.CreateDirectory(_tempDir);
        _dbPath = Path.Combine(_tempDir, "sources.db");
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
    public async Task SourcesViewModelImportsFiltersAndPreviewsSources()
    {
        string wav1 = Path.Combine(_tempDir, "violin1.wav");
        string wav2 = Path.Combine(_tempDir, "horn1.wav");
        WavMetadataReaderTests.WriteSyntheticWav(wav1, 44100, 1, 16, 1.0);
        WavMetadataReaderTests.WriteSyntheticWav(wav2, 48000, 1, 16, 2.0);

        await using AuralizerDbContext db = CreateDb();
        AudioSourceService service = new(new SqliteAudioSourceRepository(db), new WavMetadataReader());
        using FakeAudioEnginePort engine = new();
        FakeFilePickerService picker = new() { NextWavPath = wav1 };

        SourcesViewModel vm = new(service, engine, picker);
        await vm.LoadAsync();

        await vm.BrowseWavAsync();
        vm.EditorCategory = "Strings";
        vm.EditorWorkGroup = "Mozart";
        vm.EditorInstrumentType = "violin";
        await vm.SaveSourceAsync();

        vm.StartNewSource();
        vm.EditorName = "Bruckner — horn1";
        vm.EditorWavPath = wav2;
        vm.EditorCategory = "Brass";
        vm.EditorWorkGroup = "Bruckner";
        vm.EditorInstrumentType = "horn";
        await vm.SaveSourceAsync();

        Assert.Equal(2, vm.Sources.Count);

        vm.SelectedWorkGroup = "Mozart";
        Assert.Single(vm.Sources);
        Assert.Equal("violin1", vm.Sources[0].Name);

        vm.PreviewSelectedSource();
        Assert.True(vm.IsPreviewing);
        Assert.Equal(9991u, engine.LastPlayedSourceId);

        vm.StopPreview();
        Assert.False(vm.IsPreviewing);
        Assert.Equal(9991u, engine.LastRemovedSourceId);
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
