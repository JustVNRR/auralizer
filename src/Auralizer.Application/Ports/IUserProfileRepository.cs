using Auralizer.Domain.Entities;

namespace Auralizer.Application.Ports;

public interface IUserProfileRepository
{
    Task<IReadOnlyList<UserProfile>> GetAllAsync(CancellationToken cancellationToken = default);

    Task<UserProfile?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default);

    Task<UserProfile?> GetByNameAsync(string name, CancellationToken cancellationToken = default);

    Task<UserProfile?> GetDefaultAsync(CancellationToken cancellationToken = default);

    Task AddAsync(UserProfile profile, CancellationToken cancellationToken = default);

    Task UpdateAsync(UserProfile profile, CancellationToken cancellationToken = default);

    Task DeleteAsync(Guid id, CancellationToken cancellationToken = default);
}
