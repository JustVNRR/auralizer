using Auralizer.Application.Ports;
using Auralizer.Domain.Entities;
using Auralizer.Domain.ValueObjects;

namespace Auralizer.Application.Services;

/// <summary>
/// Service applicatif gérant le catalogue de sources sonores et l'import de fichiers WAV.
/// </summary>
public sealed class AudioSourceService
{
    private readonly IAudioSourceRepository _repository;
    private readonly IWavMetadataReader _wavReader;

    public AudioSourceService(IAudioSourceRepository repository, IWavMetadataReader wavReader)
    {
        _repository = repository ?? throw new ArgumentNullException(nameof(repository));
        _wavReader = wavReader ?? throw new ArgumentNullException(nameof(wavReader));
    }

    public Task<IReadOnlyList<AudioSource>> GetAllAsync(CancellationToken cancellationToken = default)
        => _repository.GetAllAsync(cancellationToken);

    public Task<IReadOnlyList<AudioSource>> GetByWorkGroupAsync(
        string workGroup,
        CancellationToken cancellationToken = default)
        => _repository.GetByWorkGroupAsync(workGroup, cancellationToken);

    public async Task<AudioSource> ImportWavAsync(
        string name,
        string wavFilePath,
        string? visualModelPath = null,
        string category = "General",
        string? workGroup = null,
        string? instrumentType = null,
        bool isSeeded = false,
        CancellationToken cancellationToken = default)
    {
        AudioFormatInfo format = _wavReader.ReadMetadata(wavFilePath);

        AudioSource source = new(
            Guid.NewGuid(),
            name,
            wavFilePath,
            visualModelPath,
            category,
            workGroup,
            instrumentType,
            format,
            isSeeded);

        await _repository.AddAsync(source, cancellationToken).ConfigureAwait(false);
        return source;
    }

    public async Task<AudioSource> UpdateDetailsAsync(
        Guid id,
        string name,
        string? visualModelPath,
        string category,
        string? workGroup,
        string? instrumentType,
        CancellationToken cancellationToken = default)
    {
        AudioSource existing = await _repository.GetByIdAsync(id, cancellationToken).ConfigureAwait(false)
            ?? throw new KeyNotFoundException($"Source audio '{id}' introuvable.");

        existing.UpdateDetails(name, visualModelPath, category, workGroup, instrumentType);
        await _repository.UpdateAsync(existing, cancellationToken).ConfigureAwait(false);
        return existing;
    }

    public Task DeleteAsync(Guid id, CancellationToken cancellationToken = default)
        => _repository.DeleteAsync(id, cancellationToken);
}
