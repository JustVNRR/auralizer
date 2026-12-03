using Auralizer.Application.Services;
using Auralizer.Domain.ValueObjects;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace Auralizer.UI.ViewModels;

public sealed partial class SceneSourceItemViewModel : ViewModelBase
{
    public const float PositionStepMeters = 0.25f;
    public const float MinCoordinateMeters = -250f;
    public const float MaxCoordinateMeters = 250f;

    private readonly Action<SceneSourceItemViewModel>? _positionChanged;
    private readonly Action<SceneSourceItemViewModel>? _gainChanged;
    private readonly Action<SceneSourceItemViewModel>? _playbackChanged;
    private readonly Action<SceneSourceItemViewModel>? _removeRequested;
    private readonly Action<SceneSourceItemViewModel>? _displayChanged;
    private bool _suppressCallbacks;

    public SceneSourceItemViewModel(
        Guid placementId,
        Guid audioSourceId,
        uint engineVoiceId,
        string label,
        string audioFilePath,
        string category,
        string? instrumentType,
        string? visualModelPath,
        Vector3D initialPosition,
        double durationSeconds = 0.0,
        string? colorHex = null,
        Action<SceneSourceItemViewModel>? positionChanged = null,
        Action<SceneSourceItemViewModel>? gainChanged = null,
        Action<SceneSourceItemViewModel>? playbackChanged = null,
        Action<SceneSourceItemViewModel>? removeRequested = null,
        Action<SceneSourceItemViewModel>? displayChanged = null)
    {
        PlacementId = placementId;
        AudioSourceId = audioSourceId;
        EngineVoiceId = engineVoiceId;
        Label = label;
        AudioFilePath = audioFilePath;
        Category = category;
        InstrumentType = instrumentType;
        VisualModelPath = visualModelPath;
        DurationSeconds = Math.Max(0.0, durationSeconds);
        ColorHex = string.IsNullOrWhiteSpace(colorHex)
            ? OrchestraPresetService.InferSectionColorHex(instrumentType, category, label)
            : colorHex;
        _positionChanged = positionChanged;
        _gainChanged = gainChanged;
        _playbackChanged = playbackChanged;
        _removeRequested = removeRequested;
        _displayChanged = displayChanged;

        _suppressCallbacks = true;
        PosX = initialPosition.X;
        PosY = initialPosition.Y;
        PosZ = initialPosition.Z;
        LoopPlayback = true;
        ShowLabel = true;
        _suppressCallbacks = false;
    }

    public Guid PlacementId { get; }

    public Guid AudioSourceId { get; }

    public uint EngineVoiceId { get; }

    public string Label { get; }

    public string AudioFilePath { get; }

    public string Category { get; }

    public string? InstrumentType { get; }

    public string? VisualModelPath { get; }

    public double DurationSeconds { get; }

    [ObservableProperty]
    public partial string ColorHex { get; set; }

    [ObservableProperty]
    public partial float PosX { get; set; }

    [ObservableProperty]
    public partial float PosY { get; set; }

    [ObservableProperty]
    public partial float PosZ { get; set; }

    public decimal? PosXInput
    {
        get => (decimal)MathF.Round(PosX, 2);
        set
        {
            if (value is { } v)
            {
                float next = MathF.Round((float)v, 3);
                if (MathF.Abs(next - MathF.Round(PosX, 2)) > 1e-5f)
                {
                    PosX = next;
                }
            }
        }
    }

    public decimal? PosYInput
    {
        get => (decimal)MathF.Round(PosY, 2);
        set
        {
            if (value is { } v)
            {
                float next = MathF.Round((float)v, 3);
                if (MathF.Abs(next - MathF.Round(PosY, 2)) > 1e-5f)
                {
                    PosY = next;
                }
            }
        }
    }

    public decimal? PosZInput
    {
        get => (decimal)MathF.Round(PosZ, 2);
        set
        {
            if (value is { } v)
            {
                float next = MathF.Round((float)v, 3);
                if (MathF.Abs(next - MathF.Round(PosZ, 2)) > 1e-5f)
                {
                    PosZ = next;
                }
            }
        }
    }

    [ObservableProperty]
    public partial float GainDb { get; set; }

    [ObservableProperty]
    public partial bool IsPlaying { get; set; }

    [ObservableProperty]
    public partial bool IsMuted { get; set; }

    [ObservableProperty]
    public partial bool IsSolo { get; set; }

    [ObservableProperty]
    public partial bool LoopPlayback { get; set; }

    [ObservableProperty]
    public partial bool ShowLabel { get; set; } = true;

    [ObservableProperty]
    public partial bool IsSelected { get; set; }

    public string PlayToggleIcon => IsPlaying ? "⏸" : "▶";

    public string PlayToggleToolTip =>
        IsPlaying ? "Mettre cette source en pause" : "Lire cette source";

    public string LabelToggleToolTip =>
        ShowLabel ? "Masquer l'étiquette 3D de cette source" : "Afficher l'étiquette 3D de cette source";

    [RelayCommand]
    public void TogglePlay() => IsPlaying = !IsPlaying;

    [RelayCommand]
    public void StopPlayback() => IsPlaying = false;

    [RelayCommand]
    public void ToggleMute() => IsMuted = !IsMuted;

    [RelayCommand]
    public void ToggleSolo() => IsSolo = !IsSolo;

    [RelayCommand]
    public void RequestRemove() => _removeRequested?.Invoke(this);

    [RelayCommand]
    public void IncrementPosX() => PosX = ClampCoordinate(PosX + PositionStepMeters);

    [RelayCommand]
    public void DecrementPosX() => PosX = ClampCoordinate(PosX - PositionStepMeters);

    [RelayCommand]
    public void IncrementPosY() => PosY = ClampCoordinate(PosY + PositionStepMeters);

    [RelayCommand]
    public void DecrementPosY() => PosY = ClampCoordinate(PosY - PositionStepMeters);

    [RelayCommand]
    public void IncrementPosZ() => PosZ = ClampCoordinate(PosZ + PositionStepMeters);

    [RelayCommand]
    public void DecrementPosZ() => PosZ = ClampCoordinate(PosZ - PositionStepMeters);

    private static float ClampCoordinate(float value)
        => MathF.Round(Math.Clamp(value, MinCoordinateMeters, MaxCoordinateMeters), 3);

    public Vector3D Position => new(PosX, PosY, PosZ);

    public string StateBadge
    {
        get
        {
            if (IsMuted)
            {
                return "Muet";
            }

            if (IsSolo)
            {
                return IsPlaying ? "Solo • Lecture" : "Solo";
            }

            return IsPlaying ? "Lecture" : "En pause";
        }
    }

    public void SetPositionWithoutNotify(Vector3D position)
    {
        _suppressCallbacks = true;
        try
        {
            PosX = MathF.Round(position.X, 3);
            PosY = MathF.Round(position.Y, 3);
            PosZ = MathF.Round(position.Z, 3);
        }
        finally
        {
            _suppressCallbacks = false;
        }
    }

    public void SetPlaybackWithoutNotify(bool isPlaying, bool isMuted, bool isSolo)
    {
        _suppressCallbacks = true;
        try
        {
            IsPlaying = isPlaying;
            IsMuted = isMuted;
            IsSolo = isSolo;
        }
        finally
        {
            _suppressCallbacks = false;
        }

        OnPropertyChanged(nameof(StateBadge));
        OnPropertyChanged(nameof(PlayToggleIcon));
        OnPropertyChanged(nameof(PlayToggleToolTip));
    }

    partial void OnPosXChanged(float value)
    {
        OnPropertyChanged(nameof(PosXInput));
        NotifyPositionChanged();
    }

    partial void OnPosYChanged(float value)
    {
        OnPropertyChanged(nameof(PosYInput));
        NotifyPositionChanged();
    }

    partial void OnPosZChanged(float value)
    {
        OnPropertyChanged(nameof(PosZInput));
        NotifyPositionChanged();
    }

    partial void OnGainDbChanged(float value)
    {
        if (!_suppressCallbacks)
        {
            _gainChanged?.Invoke(this);
        }
    }

    partial void OnIsPlayingChanged(bool value)
    {
        OnPropertyChanged(nameof(StateBadge));
        OnPropertyChanged(nameof(PlayToggleIcon));
        OnPropertyChanged(nameof(PlayToggleToolTip));
        if (!_suppressCallbacks)
        {
            _playbackChanged?.Invoke(this);
        }
    }

    partial void OnIsMutedChanged(bool value)
    {
        OnPropertyChanged(nameof(StateBadge));
        if (!_suppressCallbacks)
        {
            _playbackChanged?.Invoke(this);
        }
    }

    partial void OnIsSoloChanged(bool value)
    {
        OnPropertyChanged(nameof(StateBadge));
        if (!_suppressCallbacks)
        {
            _playbackChanged?.Invoke(this);
        }
    }

    partial void OnLoopPlaybackChanged(bool value)
    {
        if (!_suppressCallbacks)
        {
            _playbackChanged?.Invoke(this);
        }
    }

    partial void OnShowLabelChanged(bool value)
    {
        OnPropertyChanged(nameof(LabelToggleToolTip));
        if (!_suppressCallbacks)
        {
            _displayChanged?.Invoke(this);
        }
    }

    private void NotifyPositionChanged()
    {
        if (!_suppressCallbacks)
        {
            _positionChanged?.Invoke(this);
        }
    }
}
