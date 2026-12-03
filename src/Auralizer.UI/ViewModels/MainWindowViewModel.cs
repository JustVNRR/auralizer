using System.Globalization;
using System.Reflection;
using Auralizer.Application.Ports;
using Auralizer.Application.Scenes;
using Auralizer.Domain.Entities;
using Auralizer.UI.Services;
using Avalonia.Styling;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace Auralizer.UI.ViewModels;

/// <summary>
/// ViewModel principal orchestrant la navigation entre sections, le cycle d'initialisation, le thème, le plein écran et la télémétrie.
/// </summary>
public sealed partial class MainWindowViewModel : ViewModelBase
{
    private readonly IAudioEnginePort _audioEngine;
    private readonly IDataSeeder _seeder;
    private readonly SeedOptions _seedOptions;
    private readonly IAppUpdateService? _updateService;
    private bool _isRestoringSceneContext;

    public MainWindowViewModel(
        UsersViewModel users,
        RoomsViewModel rooms,
        SourcesViewModel sources,
        AudioSettingsViewModel audioSettings,
        Scene3DViewModel scene3D,
        IAudioEnginePort audioEngine,
        IDataSeeder seeder,
        SeedOptions seedOptions,
        IAppUpdateService? updateService = null)
    {
        Users = users ?? throw new ArgumentNullException(nameof(users));
        Rooms = rooms ?? throw new ArgumentNullException(nameof(rooms));
        Sources = sources ?? throw new ArgumentNullException(nameof(sources));
        AudioSettings = audioSettings ?? throw new ArgumentNullException(nameof(audioSettings));
        Scene3D = scene3D ?? throw new ArgumentNullException(nameof(scene3D));
        _audioEngine = audioEngine ?? throw new ArgumentNullException(nameof(audioEngine));
        _seeder = seeder ?? throw new ArgumentNullException(nameof(seeder));
        _seedOptions = seedOptions ?? throw new ArgumentNullException(nameof(seedOptions));
        _updateService = updateService;

        Users.ActiveUserChanged += user =>
            ActiveUserSummary = $"HRTF : {user.HrtfDisplayName ?? user.Name}";
        Rooms.ActiveRoomChanged += room =>
        {
            ActiveRoomSummary = $"Salle : {room.Name}";
            if (!_isRestoringSceneContext)
            {
                _ = Scene3D.LoadRoomVisualAsync(room);
            }
        };

        Scene3D.ExternalContextProvider = () => new SceneExternalContext(
            Users.ActiveUser,
            AudioSettings.SelectedReverbPlugin?.PluginId ?? "steamaudio",
            AudioSettings.SelectedReverbMode,
            AudioSettings.ReverbWetMix);
        Scene3D.ExternalContextRestorer = RestoreSceneContextAsync;
        Scene3D.RoomsPanel = Rooms;
        Scene3D.AudioPanel = AudioSettings;
        Users.ListenerTransformProvider = () => Scene3D.Camera.GetListenerTransform();
        Users.ActiveRoomBoundsProvider = () => Scene3D.ActiveRoomMesh?.Bounds;
        Users.RestoreReverbSettingsAction = () =>
        {
            if (AudioSettings.SelectedReverbPlugin is not null)
            {
                AudioSettings.ApplyReverbSettings();
            }
            else
            {
                _audioEngine.SetReverbWetMix(AudioSettings.IsReverbEnabled ? AudioSettings.ReverbWetMix : 0f);
            }
        };
        Sources.ListenerTransformProvider = () => Scene3D.Camera.GetListenerTransform();

        CurrentSectionViewModel = Scene3D;
        EngineSummary = string.Format(
            CultureInfo.InvariantCulture,
            "{0} API v{1} / Reverb ABI v{2}",
            _audioEngine.GetEngineName(),
            _audioEngine.GetApiVersion(),
            _audioEngine.GetReverbAbiVersion());
        AppVersion = ResolveAppVersion(updateService);
    }

    public string AppVersion { get; }

    public string AppVersionTag => $"v{AppVersion}";

    public string WindowTitle => $"Auralizer v{AppVersion}";

    public string AppVersionToolTip => $"Auralizer v{AppVersion} · {EngineSummary}";

    public UsersViewModel Users { get; }

    public RoomsViewModel Rooms { get; }

    public SourcesViewModel Sources { get; }

    public AudioSettingsViewModel AudioSettings { get; }

    public Scene3DViewModel Scene3D { get; }

    [ObservableProperty]
    public partial int SelectedSectionIndex { get; set; }

    public bool IsScene3DSelected => SelectedSectionIndex == 0;

    public bool IsRoomsSelected => SelectedSectionIndex == 1;

    public bool IsSourcesSelected => SelectedSectionIndex == 2;

    public bool IsUsersSelected => SelectedSectionIndex == 3;

    [ObservableProperty]
    public partial ViewModelBase CurrentSectionViewModel { get; private set; }

    [ObservableProperty]
    public partial bool IsDarkTheme { get; set; } = true;

    public string ThemeToggleToolTip =>
        IsDarkTheme ? "Passer en thème clair" : "Passer en thème sombre";

    partial void OnIsDarkThemeChanged(bool value) =>
        OnPropertyChanged(nameof(ThemeToggleToolTip));

    [ObservableProperty]
    public partial bool IsFullScreen { get; set; }

    public string FullScreenToolTip =>
        IsFullScreen ? "Quitter le plein écran (Échap / F11)" : "Mode plein écran (F11)";

    partial void OnIsFullScreenChanged(bool value)
    {
        OnPropertyChanged(nameof(FullScreenToolTip));
        Scene3D.IsFullScreen = value;
        if (value && !IsScene3DSelected)
        {
            SelectScene3D();
        }
    }

    [ObservableProperty]
    public partial string EngineSummary { get; private set; } = string.Empty;

    [ObservableProperty]
    public partial string ActiveUserSummary { get; private set; } = "HRTF : Défaut";

    [ObservableProperty]
    public partial string ActiveRoomSummary { get; private set; } = "Salle : Aucune";

    [ObservableProperty]
    public partial string GlobalStatusMessage { get; private set; } = "Initialisation...";

    [ObservableProperty]
    public partial string? PendingUpdateVersion { get; private set; }

    public bool HasPendingUpdate => !string.IsNullOrWhiteSpace(PendingUpdateVersion);

    public string PendingUpdateLabel =>
        HasPendingUpdate ? $"Mettre à jour v{PendingUpdateVersion}" : string.Empty;

    partial void OnPendingUpdateVersionChanged(string? value)
    {
        OnPropertyChanged(nameof(HasPendingUpdate));
        OnPropertyChanged(nameof(PendingUpdateLabel));
    }

    partial void OnSelectedSectionIndexChanged(int value)
    {
        CurrentSectionViewModel = value switch
        {
            0 => Scene3D,
            1 => Rooms,
            2 => Sources,
            3 => Users,
            _ => Scene3D,
        };

        OnPropertyChanged(nameof(IsScene3DSelected));
        OnPropertyChanged(nameof(IsRoomsSelected));
        OnPropertyChanged(nameof(IsSourcesSelected));
        OnPropertyChanged(nameof(IsUsersSelected));

        if (value == 0)
        {
            _ = Scene3D.LoadCatalogAsync();
        }
    }

    [RelayCommand]
    public void SelectSection(int index)
    {
        SelectedSectionIndex = index;
    }

    [RelayCommand]
    public void SelectScene3D() => SelectedSectionIndex = 0;

    [RelayCommand]
    public void SelectRooms() => SelectedSectionIndex = 1;

    [RelayCommand]
    public void SelectSources() => SelectedSectionIndex = 2;

    [RelayCommand]
    public void SelectUsers() => SelectedSectionIndex = 3;

    [RelayCommand]
    public void ToggleTheme()
    {
        IsDarkTheme = !IsDarkTheme;
        if (Avalonia.Application.Current is { } app)
        {
            app.RequestedThemeVariant = IsDarkTheme ? ThemeVariant.Dark : ThemeVariant.Light;
        }
    }

    [RelayCommand]
    public void ToggleFullScreen() =>
        IsFullScreen = !IsFullScreen;

    [RelayCommand]
    public void ExitFullScreen() =>
        IsFullScreen = false;

    [RelayCommand]
    public void ApplyPendingUpdate()
    {
        if (!HasPendingUpdate || _updateService is null)
        {
            return;
        }

        try
        {
            _audioEngine.StopAudio();
        }
        catch (InvalidOperationException)
        {
            // Moteur déjà arrêté.
        }

        _updateService.ApplyPendingUpdateAndRestart();
    }

    public async Task CheckForUpdatesInBackgroundAsync(CancellationToken cancellationToken = default)
    {
        if (_updateService is not { IsInstalled: true })
        {
            return;
        }

        string? downloadedVersion = await _updateService.CheckAndDownloadUpdateAsync(cancellationToken)
            .ConfigureAwait(true);
        if (!string.IsNullOrWhiteSpace(downloadedVersion))
        {
            PendingUpdateVersion = downloadedVersion;
        }
    }

    public async Task InitializeAsync()
    {
        GlobalStatusMessage = "Indexation des salles, HRTF et sources anéchoïques...";
        try
        {
            SeedSummary summary = await Task.Run(() => _seeder.SeedAsync(_seedOptions)).ConfigureAwait(true);

            await Users.LoadAsync().ConfigureAwait(true);
            await Rooms.LoadAsync().ConfigureAwait(true);
            await Sources.LoadAsync().ConfigureAwait(true);
            await Scene3D.LoadCatalogAsync().ConfigureAwait(true);
            AudioSettings.RefreshHardware();

            if (Users.ActiveUser is not null)
            {
                Users.ActivateProfile(Users.ActiveUser);
            }

            Room? initialRoom = Rooms.Rooms.FirstOrDefault(
                r => string.Equals(r.Name, "Musikverein", StringComparison.OrdinalIgnoreCase))
                ?? Rooms.SelectedRoom;

            if (initialRoom is not null)
            {
                Rooms.SelectedRoom = initialRoom;
                await Rooms.LoadRoomIntoEngineAsync(initialRoom).ConfigureAwait(true);
            }

            if (AudioSettings.SelectedReverbPlugin is not null)
            {
                AudioSettings.ApplyReverbSettings();
            }

            if (!AudioSettings.IsAudioRunning && AudioSettings.OutputDevices.Count > 0)
            {
                try
                {
                    AudioSettings.StartAudio();
                }
                catch (InvalidOperationException)
                {
                    // Sortie audio non disponible dans cet environnement (ex. mode headless).
                }
            }

            GlobalStatusMessage = string.Format(
                CultureInfo.InvariantCulture,
                "Prêt — {0} utilisateur(s), {1} salle(s), {2} source(s) (ajoutés au démarrage : +{3}/+{4}/+{5}).",
                Users.Users.Count,
                Rooms.Rooms.Count,
                Sources.Sources.Count,
                summary.UsersAdded,
                summary.RoomsAdded,
                summary.SourcesAdded);

            if (_updateService is { IsInstalled: true })
            {
                _ = CheckForUpdatesInBackgroundAsync();
            }
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or InvalidOperationException)
        {
            GlobalStatusMessage = $"Erreur d'initialisation : {ex.Message}";
        }
    }

    private async Task RestoreSceneContextAsync(SceneDocument doc)
    {
        if (doc.User is { } userRef)
        {
            UserProfile? matchedUser = Users.Users.FirstOrDefault(u => u.Id == userRef.UserProfileId)
                ?? Users.Users.FirstOrDefault(u => string.Equals(u.Name, userRef.Name, StringComparison.OrdinalIgnoreCase));

            if (matchedUser is not null)
            {
                Users.SelectedUser = matchedUser;
                Users.ActivateProfile(matchedUser);
            }
            else if (!string.IsNullOrWhiteSpace(userRef.HrtfFilePath) && File.Exists(userRef.HrtfFilePath))
            {
                _audioEngine.LoadHrtfSofa(userRef.HrtfFilePath);
                ActiveUserSummary = $"HRTF : {userRef.HrtfDisplayName ?? userRef.Name}";
            }
        }

        if (doc.Room is { } roomRef)
        {
            Room? matchedRoom = Rooms.Rooms.FirstOrDefault(r => r.Id == roomRef.RoomId)
                ?? Rooms.Rooms.FirstOrDefault(r => string.Equals(r.Name, roomRef.Name, StringComparison.OrdinalIgnoreCase));

            if (matchedRoom is not null)
            {
                Rooms.SelectedRoom = matchedRoom;
                _isRestoringSceneContext = true;
                try
                {
                    await Rooms.LoadRoomIntoEngineAsync(matchedRoom).ConfigureAwait(true);
                }
                finally
                {
                    _isRestoringSceneContext = false;
                }

                await Scene3D.LoadRoomVisualAsync(matchedRoom, frameCamera: false).ConfigureAwait(true);
            }
        }

        if (!string.IsNullOrWhiteSpace(doc.Reverb.PluginId))
        {
            ReverbPluginDescriptor? matchedPlugin = AudioSettings.ReverbPlugins.FirstOrDefault(
                p => string.Equals(p.PluginId, doc.Reverb.PluginId, StringComparison.OrdinalIgnoreCase));
            if (matchedPlugin is not null)
            {
                AudioSettings.SelectedReverbPlugin = matchedPlugin;
            }

            AudioSettings.SelectedReverbMode = doc.Reverb.Mode;
            AudioSettings.ReverbWetMix = doc.Reverb.WetMix;
            AudioSettings.ApplyReverbSettings();
        }
    }

    private static string ResolveAppVersion(IAppUpdateService? updateService)
    {
        if (!string.IsNullOrWhiteSpace(updateService?.CurrentVersion))
        {
            return updateService.CurrentVersion.Trim();
        }

        Assembly assembly = typeof(MainWindowViewModel).Assembly;
        string? infoVersion = assembly
            .GetCustomAttribute<AssemblyInformationalVersionAttribute>()
            ?.InformationalVersion;
        if (!string.IsNullOrWhiteSpace(infoVersion))
        {
            int plusIndex = infoVersion.IndexOf('+', StringComparison.Ordinal);
            return plusIndex > 0 ? infoVersion[..plusIndex] : infoVersion;
        }

        Version? asmVersion = assembly.GetName().Version;
        return asmVersion is not null
            ? $"{asmVersion.Major}.{asmVersion.Minor}.{asmVersion.Build}"
            : "1.1.0";
    }
}
