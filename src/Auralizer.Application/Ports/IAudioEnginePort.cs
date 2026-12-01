namespace Auralizer.Application.Ports;

/// <summary>
/// Port d'application vers le moteur audio et acoustique natif.
/// </summary>
public interface IAudioEnginePort
{
    uint GetApiVersion();

    uint GetReverbAbiVersion();

    string GetEngineName();
}
