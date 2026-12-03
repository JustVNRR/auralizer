using Auralizer.Domain.Entities;

namespace Auralizer.Application.Ports;

/// <summary>
/// Port de persistance des sources audio anéchoïques et des œuvres groupées (concerts PHENICX).
/// </summary>
public interface IAudioSourceRepository
{
    Task<IReadOnlyList<AudioSource>> GetAllAsync(CancellationToken cancellationToken = default);

    Task<AudioSource?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<AudioSource>> GetByWorkGroupAsync(string workGroup, CancellationToken cancellationToken = default);

    Task<AudioSource?> GetByAudioFilePathAsync(string audioFilePath, CancellationToken cancellationToken = default);

    Task AddAsync(AudioSource source, CancellationToken cancellationToken = default);

    Task UpdateAsync(AudioSource source, CancellationToken cancellationToken = default);

    Task DeleteAsync(Guid id, CancellationToken cancellationToken = default);
}
