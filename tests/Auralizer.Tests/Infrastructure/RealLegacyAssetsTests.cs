using System.IO.Compression;
using Auralizer.Application.Ports;
using Auralizer.Domain.Acoustics;
using Auralizer.Domain.Entities;
using Auralizer.Domain.ValueObjects;
using Auralizer.Infrastructure.Assets;
using Xunit;

namespace Auralizer.Tests.Infrastructure;

public sealed class RealLegacyAssetsTests
{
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

    private static string? FindLegacyAssetsDirectory()
    {
        DirectoryInfo? dir = new(AppContext.BaseDirectory);
        while (dir is not null)
        {
            string candidate = Path.Combine(dir.FullName, "auralisateur-legacy", "assets");
            if (Directory.Exists(candidate))
            {
                return candidate;
            }

            dir = dir.Parent;
        }

        return null;
    }

    [Fact]
    public void RealLegacyRoomsMaterialsHrtfAndPhenicxArchiveParseCleanlyWhenPresent()
    {
        string assetsDir = FindRepoAssetsDirectory();

        SofaFileValidator sofaValidator = new();
        SofaValidationResult sofaResult = sofaValidator.Validate(Path.Combine(assetsDir, "hrtf", "hrtfGardnerDiff.sofa"));
        Assert.True(sofaResult.IsValid, sofaResult.ErrorMessage);

        SharpGltfRoomGeometryLoader gltfLoader = new();
        IReadOnlyList<AcousticMaterial> materials = gltfLoader.LoadMaterialCatalog(
            Path.Combine(assetsDir, "rooms", "materials.glb"));
        Assert.Equal(69, materials.Count);

        Dictionary<string, int> expectedSurfaceCounts = new(StringComparer.OrdinalIgnoreCase)
        {
            ["Amphitheater.glb"] = 72,
            ["BeauxArts.glb"] = 135,
            ["Elmia.glb"] = 98,
            ["Musikverein.glb"] = 49,
            ["Pleyel.glb"] = 105,
        };

        string roomsDir = Path.Combine(assetsDir, "rooms");
        foreach ((string fileName, int expectedSurfaces) in expectedSurfaceCounts)
        {
            AcousticRoomGeometry geometry = gltfLoader.LoadRoomGeometry(Path.Combine(roomsDir, fileName));
            Assert.Equal(expectedSurfaces, geometry.Surfaces.Count);
            Assert.True(geometry.TotalSurfaceAreaM2 > 10f, $"{fileName} devrait avoir une aire > 10 m².");
            Assert.True(geometry.ApproximateVolumeM3 > 10f, $"{fileName} devrait avoir un volume > 10 m³.");

            string visualFileName = $"{Path.GetFileNameWithoutExtension(fileName)}_visual.glb";
            Assert.True(File.Exists(Path.Combine(roomsDir, visualFileName)), $"Maquette visuelle manquante : {visualFileName}");
        }

        string? legacyAssets = FindLegacyAssetsDirectory();
        if (legacyAssets is null)
        {
            return;
        }

        string phenicxZip = Path.Combine(legacyAssets, "soundstage", "anechoics", "PHENICX-Anechoic_1.zip");
        if (!File.Exists(phenicxZip))
        {
            return;
        }

        using ZipArchive archive = ZipFile.OpenRead(phenicxZip);
        List<ZipArchiveEntry> wavEntries = archive.Entries
            .Where(e => e.FullName.EndsWith(".wav", StringComparison.OrdinalIgnoreCase))
            .ToList();

        Assert.Equal(99, wavEntries.Count);

        using Stream firstWavStream = wavEntries[0].Open();
        using MemoryStream copy = new();
        firstWavStream.CopyTo(copy);
        copy.Position = 0;
        AudioFormatInfo wavFormat = WavMetadataReader.ReadMetadataFromStream(copy);
        Assert.Equal(44100, wavFormat.SampleRate);
        Assert.Equal(1, wavFormat.Channels);
        Assert.True(wavFormat.DurationSeconds > 10.0);
    }
}
