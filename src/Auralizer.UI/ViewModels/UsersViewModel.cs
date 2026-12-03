using System.Collections.ObjectModel;
using Auralizer.Application.Ports;
using Auralizer.Application.Services;
using Auralizer.Domain.Entities;
using Auralizer.Domain.ValueObjects;
using Auralizer.UI.Services;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace Auralizer.UI.ViewModels;

/// <summary>
/// ViewModel gérant les profils d'auditeurs, la sélection des fichiers HRTF SOFA et le test de localisation G/C/D.
/// </summary>
public sealed partial class UsersViewModel : ViewModelBase
{
    private const uint LocalizationTestVoiceId = 9990u;

    private readonly UserProfileService _userService;
    private readonly IAudioEnginePort _audioEngine;
    private readonly IFilePickerService _filePicker;

    public UsersViewModel(
        UserProfileService userService,
        IAudioEnginePort audioEngine,
        IFilePickerService filePicker)
    {
        _userService = userService ?? throw new ArgumentNullException(nameof(userService));
        _audioEngine = audioEngine ?? throw new ArgumentNullException(nameof(audioEngine));
        _filePicker = filePicker ?? throw new ArgumentNullException(nameof(filePicker));
    }

    public ObservableCollection<UserProfile> Users { get; } = [];

    [ObservableProperty]
    public partial UserProfile? SelectedUser { get; set; }

    [ObservableProperty]
    public partial UserProfile? ActiveUser { get; private set; }

    [ObservableProperty]
    public partial string EditorName { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string EditorHrtfPath { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string EditorHrtfDisplayName { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string EditorHeadphoneEq { get; set; } = string.Empty;

    [ObservableProperty]
    public partial bool EditorIsDefault { get; set; }

    [ObservableProperty]
    public partial bool IsEditingExisting { get; private set; }

    [ObservableProperty]
    public partial bool IsTestingLocalization { get; private set; }

    public Func<Transform3D>? ListenerTransformProvider { get; set; }

    public Func<BoundingBox3D?>? ActiveRoomBoundsProvider { get; set; }

    public Action? RestoreReverbSettingsAction { get; set; }

    public event Action<UserProfile>? ActiveUserChanged;

    partial void OnSelectedUserChanged(UserProfile? value)
    {
        if (value is null)
        {
            return;
        }

        IsEditingExisting = true;
        EditorName = value.Name;
        EditorHrtfPath = value.HrtfFilePath;
        EditorHrtfDisplayName = value.HrtfDisplayName ?? string.Empty;
        EditorHeadphoneEq = value.HeadphoneEqProfile ?? string.Empty;
        EditorIsDefault = value.IsDefault;
        ClearMessages();
    }

    [RelayCommand]
    public async Task LoadAsync()
    {
        ClearMessages();
        IReadOnlyList<UserProfile> all = await _userService.GetAllAsync().ConfigureAwait(true);
        Users.Clear();
        foreach (UserProfile user in all)
        {
            Users.Add(user);
        }

        UserProfile? target = SelectedUser is not null
            ? Users.FirstOrDefault(u => u.Id == SelectedUser.Id)
            : Users.FirstOrDefault(u => u.IsDefault) ?? Users.FirstOrDefault();

        if (target is not null)
        {
            SelectedUser = target;
            ActiveUser ??= Users.FirstOrDefault(u => u.IsDefault) ?? target;
        }
        else
        {
            StartNewUser();
        }
    }

    [RelayCommand]
    public void StartNewUser()
    {
        SelectedUser = null;
        IsEditingExisting = false;
        EditorName = string.Empty;
        EditorHrtfPath = string.Empty;
        EditorHrtfDisplayName = string.Empty;
        EditorHeadphoneEq = string.Empty;
        EditorIsDefault = Users.Count == 0;
        ClearMessages();
    }

    [RelayCommand]
    public async Task BrowseSofaAsync()
    {
        string? path = await _filePicker.PickSofaFileAsync().ConfigureAwait(true);
        if (!string.IsNullOrWhiteSpace(path))
        {
            EditorHrtfPath = path;
            if (string.IsNullOrWhiteSpace(EditorHrtfDisplayName))
            {
                EditorHrtfDisplayName = Path.GetFileNameWithoutExtension(path);
            }
        }
    }

    [RelayCommand]
    public async Task SaveUserAsync()
    {
        ClearMessages();
        try
        {
            UserProfile saved;
            if (IsEditingExisting && SelectedUser is not null)
            {
                saved = await _userService.UpdateAsync(
                    SelectedUser.Id,
                    EditorName,
                    EditorHrtfPath,
                    EditorHrtfDisplayName,
                    EditorHeadphoneEq,
                    EditorIsDefault).ConfigureAwait(true);
                StatusMessage = $"Profil '{saved.Name}' mis à jour.";
            }
            else
            {
                saved = await _userService.CreateAsync(
                    EditorName,
                    EditorHrtfPath,
                    EditorHrtfDisplayName,
                    EditorHeadphoneEq,
                    EditorIsDefault).ConfigureAwait(true);
                StatusMessage = $"Profil '{saved.Name}' créé.";
            }

            await LoadAsync().ConfigureAwait(true);
            SelectedUser = Users.FirstOrDefault(u => u.Id == saved.Id);
            if (saved.IsDefault)
            {
                ActivateProfile(saved);
            }
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidDataException or FileNotFoundException or IOException or KeyNotFoundException or InvalidOperationException)
        {
            ErrorMessage = ex.Message;
        }
    }

    [RelayCommand]
    public async Task DeleteSelectedUserAsync()
    {
        ClearMessages();
        if (SelectedUser is null)
        {
            return;
        }

        string deletedName = SelectedUser.Name;
        await _userService.DeleteAsync(SelectedUser.Id).ConfigureAwait(true);
        SelectedUser = null;
        await LoadAsync().ConfigureAwait(true);
        StatusMessage = $"Profil '{deletedName}' supprimé.";
    }

    [RelayCommand]
    public void ActivateSelectedHrtf()
    {
        ClearMessages();
        if (SelectedUser is null)
        {
            ErrorMessage = "Sélectionnez un profil utilisateur à activer.";
            return;
        }

        ActivateProfile(SelectedUser);
    }

    public void ActivateProfile(UserProfile profile)
    {
        ArgumentNullException.ThrowIfNull(profile);
        try
        {
            _audioEngine.LoadHrtfSofa(profile.HrtfFilePath);
            ActiveUser = profile;
            ActiveUserChanged?.Invoke(profile);
            StatusMessage = $"HRTF activée : {profile.HrtfDisplayName ?? profile.Name}.";
        }
        catch (Exception ex) when (ex is InvalidOperationException or FileNotFoundException or IOException)
        {
            ErrorMessage = $"Impossible de charger l'HRTF : {ex.Message}";
        }
    }

    [RelayCommand]
    public async Task PlayLocalizationTestAsync()
    {
        if (IsTestingLocalization)
        {
            return;
        }

        ClearMessages();
        IsTestingLocalization = true;
        Transform3D originalListener = (ListenerTransformProvider?.Invoke() ?? Transform3D.DefaultListener).Normalized();
        bool temporarilyMovedListener = false;
        bool reverbTemporarilyMuted = false;
        bool voiceAdded = false;
        try
        {
            const uint sampleRate = 48000;
            int totalSamples = (int)(sampleRate * 1.2f);
            float[] signal = new float[totalSamples];
            for (int i = 0; i < totalSamples; i++)
            {
                float env = 1f;
                if (i < 960)
                {
                    env = i / 960f;
                }
                else if (i > totalSamples - 960)
                {
                    env = (totalSamples - i) / 960f;
                }

                // Signal multi-harmonique (440/880/1760/3520 Hz) pour solliciter ILD, ITD et encoches HRTF.
                float phase = MathF.Tau * 440f * i / sampleRate;
                float wave = (0.50f * MathF.Sin(phase))
                    + (0.25f * MathF.Sin(2f * phase))
                    + (0.15f * MathF.Sin(4f * phase))
                    + (0.10f * MathF.Sin(8f * phase));
                signal[i] = 0.35f * env * wave;
            }

            Vector3D forward = originalListener.Forward;
            Vector3D up = originalListener.Up;
            Vector3D right = Vector3D.Cross(forward, up).Normalize();
            if (right.Length() < 1e-4f)
            {
                right = new Vector3D(1f, 0f, 0f);
            }

            Transform3D activeListener = originalListener;
            BoundingBox3D? roomBounds = ActiveRoomBoundsProvider?.Invoke();
            if (roomBounds is { } bounds && bounds.Size.Length() > 1e-3f && !bounds.Contains(originalListener.Position))
            {
                float safeY = Math.Clamp(bounds.Min.Y + 1.7f, bounds.Min.Y, bounds.Max.Y);
                activeListener = new Transform3D(
                    new Vector3D(bounds.Center.X, safeY, bounds.Center.Z),
                    forward,
                    up);
                _audioEngine.SetListenerTransform(activeListener);
                temporarilyMovedListener = true;
            }

            Vector3D origin = activeListener.Position;
            Vector3D leftPos = origin - (right * 2.0f);
            Vector3D centerPos = origin + (forward * 2.0f);
            Vector3D rightPos = origin + (right * 2.0f);

            _audioEngine.SetReverbWetMix(0f);
            reverbTemporarilyMuted = true;

            _audioEngine.AddSourceFromPcm(
                LocalizationTestVoiceId,
                signal,
                sampleRate,
                leftPos);
            voiceAdded = true;
            _audioEngine.SetSourcePlayback(
                LocalizationTestVoiceId,
                isPlaying: true,
                isMuted: false,
                isSolo: false,
                loopPlayback: false);

            StatusMessage = "Test HRTF : Gauche -> Centre -> Droite...";
            await Task.Delay(400).ConfigureAwait(true);
            _audioEngine.SetSourcePosition(LocalizationTestVoiceId, centerPos);
            await Task.Delay(400).ConfigureAwait(true);
            _audioEngine.SetSourcePosition(LocalizationTestVoiceId, rightPos);
            await Task.Delay(450).ConfigureAwait(true);

            _audioEngine.RemoveSource(LocalizationTestVoiceId);
            voiceAdded = false;
            StatusMessage = "Test de localisation terminé.";
        }
        catch (InvalidOperationException ex)
        {
            ErrorMessage = ex.Message;
        }
        finally
        {
            if (voiceAdded)
            {
                try
                {
                    _audioEngine.RemoveSource(LocalizationTestVoiceId);
                }
                catch (InvalidOperationException)
                {
                }
            }

            if (temporarilyMovedListener)
            {
                _audioEngine.SetListenerTransform(originalListener);
            }

            if (reverbTemporarilyMuted)
            {
                RestoreReverbSettingsAction?.Invoke();
            }

            IsTestingLocalization = false;
        }
    }
}
