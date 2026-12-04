using Auralizer.Application.Ports;
using Auralizer.Domain.Acoustics;
using Auralizer.Domain.Entities;
using Auralizer.Infrastructure.Assets;
using Xunit;

namespace Auralizer.Tests.Infrastructure;

public sealed class BundledAssetsTests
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

    [Fact]
    public void BundledRoomsMaterialsAndDefaultHrtfParseCleanly()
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
    }
}
