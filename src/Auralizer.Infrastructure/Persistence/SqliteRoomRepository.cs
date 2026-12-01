using Auralizer.Application.Ports;
using Auralizer.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace Auralizer.Infrastructure.Persistence;

public sealed class SqliteRoomRepository(AuralizerDbContext dbContext) : IRoomRepository
{
    private readonly AuralizerDbContext _dbContext =
        dbContext ?? throw new ArgumentNullException(nameof(dbContext));

    public async Task<IReadOnlyList<Room>> GetAllAsync(CancellationToken cancellationToken = default)
        => await _dbContext.Rooms.OrderBy(r => r.Name).ToListAsync(cancellationToken).ConfigureAwait(false);

    public Task<Room?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default)
        => _dbContext.Rooms.FirstOrDefaultAsync(r => r.Id == id, cancellationToken);

    public Task<Room?> GetByNameAsync(string name, CancellationToken cancellationToken = default)
        => _dbContext.Rooms.FirstOrDefaultAsync(r => r.Name == name, cancellationToken);

    public async Task AddAsync(Room room, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(room);
        await _dbContext.Rooms.AddAsync(room, cancellationToken).ConfigureAwait(false);
        await _dbContext.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task UpdateAsync(Room room, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(room);
        _dbContext.Rooms.Update(room);
        await _dbContext.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task DeleteAsync(Guid id, CancellationToken cancellationToken = default)
    {
        Room? existing = await GetByIdAsync(id, cancellationToken).ConfigureAwait(false);
        if (existing is null)
        {
            return;
        }

        _dbContext.Rooms.Remove(existing);
        await _dbContext.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }
}
