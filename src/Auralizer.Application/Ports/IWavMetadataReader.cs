using Auralizer.Domain.ValueObjects;

namespace Auralizer.Application.Ports;

public interface IWavMetadataReader
{
    AudioFormatInfo ReadMetadata(string wavFilePath);
}
