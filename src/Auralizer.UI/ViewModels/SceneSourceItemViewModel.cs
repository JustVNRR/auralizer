using Auralizer.Application.Services;
using Auralizer.Domain.ValueObjects;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace Auralizer.UI.ViewModels;

public sealed partial class SceneSourceItemViewModel : ViewModelBase
{
    private readonly Action<SceneSourceItemViewModel>? _positionChanged;
    private readonly Action<SceneSourceItemViewModel>? _gainChanged;
    private readonly Action<SceneSourceItemViewModel>? _playbackChanged;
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
        Action<SceneSourceItemViewModel>? playbackChanged = null)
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

        _suppressCallbacks = true;
        PosX = initialPosition.X;
        PosY = initialPosition.Y;
        PosZ = initialPosition.Z;
        LoopPlayback = true;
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
    public partial bool IsSelected { get; set; }

    public string PlayToggleIcon => IsPlaying ? "⏸" : "▶";

    [RelayCommand]
    public void TogglePlay() => IsPlaying = !IsPlaying;

    [RelayCommand]
    public void StopPlayback() => IsPlaying = false;

    [RelayCommand]
    public void ToggleMute() => IsMuted = !IsMuted;

    [RelayCommand]
    public void ToggleSolo() => IsSolo = !IsSolo;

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
    }

    partial void OnPosXChanged(float value) => NotifyPositionChanged();

    partial void OnPosYChanged(float value) => NotifyPositionChanged();

    partial void OnPosZChanged(float value) => NotifyPositionChanged();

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

    private void NotifyPositionChanged()
    {
        if (!_suppressCallbacks)
        {
            _positionChanged?.Invoke(this);
        }
    }
}
