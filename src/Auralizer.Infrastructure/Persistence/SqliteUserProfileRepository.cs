using Auralizer.Application.Ports;
using Auralizer.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace Auralizer.Infrastructure.Persistence;

public sealed class SqliteUserProfileRepository(AuralizerDbContext dbContext) : IUserProfileRepository
{
    private readonly AuralizerDbContext _dbContext =
        dbContext ?? throw new ArgumentNullException(nameof(dbContext));

    public async Task<IReadOnlyList<UserProfile>> GetAllAsync(CancellationToken cancellationToken = default)
        => await _dbContext.UserProfiles.OrderBy(u => u.Name).ToListAsync(cancellationToken).ConfigureAwait(false);

    public Task<UserProfile?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default)
        => _dbContext.UserProfiles.FirstOrDefaultAsync(u => u.Id == id, cancellationToken);

    public Task<UserProfile?> GetByNameAsync(string name, CancellationToken cancellationToken = default)
        => _dbContext.UserProfiles.FirstOrDefaultAsync(u => u.Name == name, cancellationToken);

    public Task<UserProfile?> GetDefaultAsync(CancellationToken cancellationToken = default)
        => _dbContext.UserProfiles.FirstOrDefaultAsync(u => u.IsDefault, cancellationToken);

    public async Task AddAsync(UserProfile profile, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(profile);
        await _dbContext.UserProfiles.AddAsync(profile, cancellationToken).ConfigureAwait(false);
        await _dbContext.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task UpdateAsync(UserProfile profile, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(profile);
        _dbContext.UserProfiles.Update(profile);
        await _dbContext.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task DeleteAsync(Guid id, CancellationToken cancellationToken = default)
    {
        UserProfile? existing = await GetByIdAsync(id, cancellationToken).ConfigureAwait(false);
        if (existing is null)
        {
            return;
        }

        _dbContext.UserProfiles.Remove(existing);
        await _dbContext.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }
}
