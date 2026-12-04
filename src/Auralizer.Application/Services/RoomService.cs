using Auralizer.Application.Ports;
using Auralizer.Domain.Acoustics;
using Auralizer.Domain.Entities;

namespace Auralizer.Application.Services;

/// <summary>
/// Service applicatif assurant la gestion du catalogue de salles et l'import de modèles glTF 2.0 (.glb).
/// </summary>
public sealed class RoomService
{
    private readonly IRoomRepository _repository;
    private readonly IRoomGeometryLoader _geometryLoader;

    public RoomService(IRoomRepository repository, IRoomGeometryLoader geometryLoader)
    {
        _repository = repository ?? throw new ArgumentNullException(nameof(repository));
        _geometryLoader = geometryLoader ?? throw new ArgumentNullException(nameof(geometryLoader));
    }

    public Task<IReadOnlyList<Room>> GetAllAsync(CancellationToken cancellationToken = default)
        => _repository.GetAllAsync(cancellationToken);

    public Task<Room?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default)
        => _repository.GetByIdAsync(id, cancellationToken);

    public async Task<Room> ImportFromGlbAsync(
        string name,
        string description,
        string visualModelPath,
        string acousticModelPath,
        string? materialsCatalogPath = null,
        bool isSeeded = false,
        CancellationToken cancellationToken = default)
    {
        AcousticRoomGeometry geometry = _geometryLoader.LoadRoomGeometry(acousticModelPath);

        Room room = new(
            Guid.NewGuid(),
            geometry.CatalogRoomId,
            string.IsNullOrWhiteSpace(name) ? geometry.RoomName : name,
            description,
            visualModelPath,
            acousticModelPath,
            materialsCatalogPath,
            geometry.Surfaces.Count,
            geometry.TotalTriangleCount,
            geometry.ApproximateVolumeM3,
            geometry.TotalSurfaceAreaM2,
            geometry.Bounds,
            isSeeded);

        await _repository.AddAsync(room, cancellationToken).ConfigureAwait(false);
        return room;
    }

    public async Task<Room> UpdateMetadataAsync(
        Guid id,
        string name,
        string description,
        CancellationToken cancellationToken = default)
    {
        Room existing = await _repository.GetByIdAsync(id, cancellationToken).ConfigureAwait(false)
            ?? throw new KeyNotFoundException($"Salle '{id}' introuvable.");

        existing.UpdateMetadata(name, description);
        await _repository.UpdateAsync(existing, cancellationToken).ConfigureAwait(false);
        return existing;
    }

    public Task DeleteAsync(Guid id, CancellationToken cancellationToken = default)
        => _repository.DeleteAsync(id, cancellationToken);
}
