namespace Auralizer.Application.Ports;

public sealed record SeedOptions(
    string DataRootPath,
    string? LegacyAssetsRootPath = null,
    string? HrtfCatalogManifestPath = null,
    string? VisualRoomsRootPath = null);

public sealed record SeedSummary(
    int UsersAdded,
    int MaterialsAdded,
    int RoomsAdded,
    int SourcesAdded);

/// <summary>
/// Port d'initialisation de la base locale (utilisateurs HRTF, matériaux, salles glTF et catalogue PHENICX).
/// </summary>
public interface IDataSeeder
{
    Task<SeedSummary> SeedAsync(SeedOptions options, CancellationToken cancellationToken = default);
}
