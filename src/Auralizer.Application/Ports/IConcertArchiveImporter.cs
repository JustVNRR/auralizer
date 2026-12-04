namespace Auralizer.Application.Ports;

/// <summary>
/// Importe une archive ZIP de sources audio anéchoïques (.wav) dans le répertoire local et les indexe dans le catalogue.
/// </summary>
public interface IConcertArchiveImporter
{
    Task<int> ImportZipAsync(
        string zipFilePath,
        string targetAnechoicsDir,
        CancellationToken cancellationToken = default);
}
