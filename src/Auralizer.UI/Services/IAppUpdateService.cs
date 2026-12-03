namespace Auralizer.UI.Services;

/// <summary>
/// Contrat de vérification et d'application des mises à jour applicatives en arrière-plan.
/// </summary>
public interface IAppUpdateService
{
    bool IsInstalled { get; }

    string? CurrentVersion { get; }

    Task<string?> CheckAndDownloadUpdateAsync(CancellationToken cancellationToken = default);

    void ApplyPendingUpdateAndRestart();
}
