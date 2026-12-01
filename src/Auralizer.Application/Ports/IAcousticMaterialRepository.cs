using Auralizer.Domain.Entities;

namespace Auralizer.Application.Ports;

public interface IAcousticMaterialRepository
{
    Task<IReadOnlyList<AcousticMaterial>> GetAllAsync(CancellationToken cancellationToken = default);

    Task<AcousticMaterial?> GetByCatalogIdAsync(int catalogMaterialId, CancellationToken cancellationToken = default);

    Task UpsertRangeAsync(IEnumerable<AcousticMaterial> materials, CancellationToken cancellationToken = default);
}
