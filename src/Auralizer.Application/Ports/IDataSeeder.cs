namespace Auralizer.Application.Ports;

public sealed record SeedOptions(
    string DataRootPath,
    string? HrtfCatalogManifestPath = null,
    string? BundledRoomsRootPath = null);

public sealed record SeedSummary(
    int UsersAdded,
    int MaterialsAdded,
    int RoomsAdded,
    int SourcesAdded);

/// <summary>
/// Port d'initialisation du catalogue local (profils HRTF, matériaux, salles glTF et sources anéchoïques dans data/).
/// </summary>
public interface IDataSeeder
{
    Task<SeedSummary> SeedAsync(SeedOptions options, CancellationToken cancellationToken = default);
}
