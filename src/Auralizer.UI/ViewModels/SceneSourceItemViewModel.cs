using Auralizer.Domain.ValueObjects;
using CommunityToolkit.Mvvm.ComponentModel;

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
