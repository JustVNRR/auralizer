using System.Net.Http;
using Velopack;
using Velopack.Sources;

namespace Auralizer.UI.Services;

/// <summary>
/// Service de mise à jour automatique s'appuyant sur Velopack et les GitHub Releases du dépôt.
/// </summary>
public sealed class VelopackAppUpdateService : IAppUpdateService
{
    private const string DefaultRepositoryUrl = "https://github.com/JustVNRR/auralizer";

    private readonly UpdateManager _updateManager;
    private UpdateInfo? _pendingUpdate;

    public VelopackAppUpdateService()
        : this(DefaultRepositoryUrl)
    {
    }

    public VelopackAppUpdateService(string repositoryUrl)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(repositoryUrl);
        GithubSource source = new(repositoryUrl, accessToken: null, prerelease: false);
        _updateManager = new UpdateManager(source);
    }

    public bool IsInstalled => _updateManager.IsInstalled;

    public string? CurrentVersion => _updateManager.CurrentVersion?.ToString();

    public async Task<string?> CheckAndDownloadUpdateAsync(CancellationToken cancellationToken = default)
    {
        if (!_updateManager.IsInstalled)
        {
            return null;
        }

        try
        {
            UpdateInfo? update = await _updateManager.CheckForUpdatesAsync().ConfigureAwait(false);
            if (update is null)
            {
                return null;
            }

            await _updateManager.DownloadUpdatesAsync(update, cancelToken: cancellationToken).ConfigureAwait(false);
            _pendingUpdate = update;
            return update.TargetFullRelease.Version.ToString();
        }
        catch (Exception ex) when (ex is HttpRequestException
                                       or IOException
                                       or InvalidOperationException
                                       or NotSupportedException
                                       or OperationCanceledException
                                       or TimeoutException)
        {
            return null;
        }
    }

    public void ApplyPendingUpdateAndRestart()
    {
        if (!_updateManager.IsInstalled || _pendingUpdate is null)
        {
            return;
        }

        _updateManager.ApplyUpdatesAndRestart(_pendingUpdate);
    }
}
