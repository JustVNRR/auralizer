namespace Auralizer.Domain.ValueObjects;

/// <summary>
/// Métadonnées techniques d'un fichier audio anéchoïque.
/// </summary>
public readonly record struct AudioFormatInfo(
    int SampleRate,
    int Channels,
    int BitsPerSample,
    double DurationSeconds);
