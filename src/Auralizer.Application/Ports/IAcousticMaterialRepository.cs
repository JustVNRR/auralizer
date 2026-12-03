using Auralizer.Domain.Entities;

namespace Auralizer.Application.Ports;

/// <summary>
/// Port de persistance en lecture et mise à jour du catalogue de matériaux acoustiques.
/// </summary>
public interface IAcousticMaterialRepository
{
    Task<IReadOnlyList<AcousticMaterial>> GetAllAsync(CancellationToken cancellationToken = default);

    Task<AcousticMaterial?> GetByCatalogIdAsync(int catalogMaterialId, CancellationToken cancellationToken = default);

    Task UpsertRangeAsync(IEnumerable<AcousticMaterial> materials, CancellationToken cancellationToken = default);
}
