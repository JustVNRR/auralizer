using Auralizer.Domain.ValueObjects;

namespace Auralizer.Application.Ports;

/// <summary>
/// Port de lecture des caractéristiques audio RIFF/WAVE (fréquence, canaux, durée, quantification).
/// </summary>
public interface IWavMetadataReader
{
    AudioFormatInfo ReadMetadata(string wavFilePath);
}
