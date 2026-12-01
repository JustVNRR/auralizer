using Auralizer.Application.Ports;
using Auralizer.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace Auralizer.Infrastructure.Persistence;

public sealed class SqliteAcousticMaterialRepository(AuralizerDbContext dbContext) : IAcousticMaterialRepository
{
    private readonly AuralizerDbContext _dbContext =
        dbContext ?? throw new ArgumentNullException(nameof(dbContext));

    public async Task<IReadOnlyList<AcousticMaterial>> GetAllAsync(CancellationToken cancellationToken = default)
        => await _dbContext.AcousticMaterials
            .OrderBy(m => m.CatalogMaterialId)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

    public Task<AcousticMaterial?> GetByCatalogIdAsync(
        int catalogMaterialId,
        CancellationToken cancellationToken = default)
        => _dbContext.AcousticMaterials
            .FirstOrDefaultAsync(m => m.CatalogMaterialId == catalogMaterialId, cancellationToken);

    public async Task UpsertRangeAsync(
        IEnumerable<AcousticMaterial> materials,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(materials);

        foreach (AcousticMaterial material in materials)
        {
            AcousticMaterial? existing = await GetByCatalogIdAsync(material.CatalogMaterialId, cancellationToken)
                .ConfigureAwait(false);

            if (existing is null)
            {
                await _dbContext.AcousticMaterials.AddAsync(material, cancellationToken).ConfigureAwait(false);
            }
            else
            {
                existing.UpdateProperties(
                    material.Name,
                    material.Absorption,
                    material.Scattering,
                    material.Transmission,
                    material.ColorHex);
            }
        }

        await _dbContext.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }
}
