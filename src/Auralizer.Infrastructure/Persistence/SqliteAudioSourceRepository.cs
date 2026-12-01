using Auralizer.Application.Ports;
using Auralizer.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace Auralizer.Infrastructure.Persistence;

public sealed class SqliteAudioSourceRepository(AuralizerDbContext dbContext) : IAudioSourceRepository
{
    private readonly AuralizerDbContext _dbContext =
        dbContext ?? throw new ArgumentNullException(nameof(dbContext));

    public async Task<IReadOnlyList<AudioSource>> GetAllAsync(CancellationToken cancellationToken = default)
        => await _dbContext.AudioSources
            .OrderBy(s => s.WorkGroup)
            .ThenBy(s => s.Name)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

    public Task<AudioSource?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default)
        => _dbContext.AudioSources.FirstOrDefaultAsync(s => s.Id == id, cancellationToken);

    public async Task<IReadOnlyList<AudioSource>> GetByWorkGroupAsync(
        string workGroup,
        CancellationToken cancellationToken = default)
        => await _dbContext.AudioSources
            .Where(s => s.WorkGroup == workGroup)
            .OrderBy(s => s.Name)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

    public Task<AudioSource?> GetByAudioFilePathAsync(
        string audioFilePath,
        CancellationToken cancellationToken = default)
        => _dbContext.AudioSources.FirstOrDefaultAsync(s => s.AudioFilePath == audioFilePath, cancellationToken);

    public async Task AddAsync(AudioSource source, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(source);
        await _dbContext.AudioSources.AddAsync(source, cancellationToken).ConfigureAwait(false);
        await _dbContext.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task UpdateAsync(AudioSource source, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(source);
        _dbContext.AudioSources.Update(source);
        await _dbContext.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task DeleteAsync(Guid id, CancellationToken cancellationToken = default)
    {
        AudioSource? existing = await GetByIdAsync(id, cancellationToken).ConfigureAwait(false);
        if (existing is null)
        {
            return;
        }

        _dbContext.AudioSources.Remove(existing);
        await _dbContext.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }
}
