using Auralizer.Domain.ValueObjects;

namespace Auralizer.Domain.Entities;

/// <summary>
/// Entité décrivant une ressource audio anéchoïque du catalogue (piste d'orchestre PHENICX ou source individuelle) et ses métadonnées.
/// </summary>
public sealed class AudioSource
{
    private AudioSource()
    {
        Name = string.Empty;
        AudioFilePath = string.Empty;
        Category = string.Empty;
    }

    public AudioSource(
        Guid id,
        string name,
        string audioFilePath,
        string? visualModelPath,
        string category,
        string? workGroup,
        string? instrumentType,
        AudioFormatInfo format,
        bool isSeeded = false,
        DateTimeOffset? createdAtUtc = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentException.ThrowIfNullOrWhiteSpace(audioFilePath);

        Id = id == Guid.Empty ? Guid.NewGuid() : id;
        Name = name.Trim();
        AudioFilePath = audioFilePath.Trim();
        VisualModelPath = string.IsNullOrWhiteSpace(visualModelPath) ? null : visualModelPath.Trim();
        Category = string.IsNullOrWhiteSpace(category) ? "General" : category.Trim();
        WorkGroup = string.IsNullOrWhiteSpace(workGroup) ? null : workGroup.Trim();
        InstrumentType = string.IsNullOrWhiteSpace(instrumentType) ? null : instrumentType.Trim();
        Format = format;
        IsSeeded = isSeeded;
        CreatedAtUtc = createdAtUtc ?? DateTimeOffset.UtcNow;
    }

    public Guid Id { get; private set; }

    public string Name { get; private set; }

    public string AudioFilePath { get; private set; }

    public string? VisualModelPath { get; private set; }

    public string Category { get; private set; }

    public string? WorkGroup { get; private set; }

    public string? InstrumentType { get; private set; }

    public AudioFormatInfo Format { get; private set; }

    public bool IsSeeded { get; private set; }

    public DateTimeOffset CreatedAtUtc { get; private set; }

    public void UpdateDetails(
        string name,
        string? visualModelPath,
        string category,
        string? workGroup,
        string? instrumentType)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);

        Name = name.Trim();
        VisualModelPath = string.IsNullOrWhiteSpace(visualModelPath) ? null : visualModelPath.Trim();
        Category = string.IsNullOrWhiteSpace(category) ? "General" : category.Trim();
        WorkGroup = string.IsNullOrWhiteSpace(workGroup) ? null : workGroup.Trim();
        InstrumentType = string.IsNullOrWhiteSpace(instrumentType) ? null : instrumentType.Trim();
    }
}
