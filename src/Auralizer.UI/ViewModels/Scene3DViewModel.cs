using System.Collections.ObjectModel;
using System.Globalization;
using System.Numerics;
using Auralizer.Application.Ports;
using Auralizer.Application.Services;
using Auralizer.Domain.Acoustics;
using Auralizer.Domain.Entities;
using Auralizer.Domain.ValueObjects;
using Auralizer.UI.Rendering;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace Auralizer.UI.ViewModels;

public sealed partial class Scene3DViewModel : ViewModelBase
{
    private readonly IAudioEnginePort _audioEngine;
    private readonly IVisualMeshLoader _visualMeshLoader;
    private readonly IAcousticMaterialRepository _materialRepository;
    private readonly AudioSourceService _sourceService;

    private readonly Dictionary<InstrumentArchetype, VisualMeshData> _archetypeMeshes = [];
    private readonly Dictionary<string, VisualMeshData> _customGlbMeshes = new(StringComparer.OrdinalIgnoreCase);

    private List<AudioSource> _allCatalogSources = [];
    private AcousticScene _domainScene;
    private uint _nextVoiceId = 1u;
    private long _roomMeshVersion;

    public Scene3DViewModel(
        IAudioEnginePort audioEngine,
        IVisualMeshLoader visualMeshLoader,
        IAcousticMaterialRepository materialRepository,
        AudioSourceService sourceService)
    {
        _audioEngine = audioEngine ?? throw new ArgumentNullException(nameof(audioEngine));
        _visualMeshLoader = visualMeshLoader ?? throw new ArgumentNullException(nameof(visualMeshLoader));
        _materialRepository = materialRepository ?? throw new ArgumentNullException(nameof(materialRepository));
        _sourceService = sourceService ?? throw new ArgumentNullException(nameof(sourceService));

        Camera = new CameraController();
        MetricGridLines = ProceduralMeshFactory.BuildMetricGridLines(BoundingBox3D.Empty);
        _domainScene = new AcousticScene(Guid.NewGuid(), "Scène active", Guid.Empty, Guid.Empty);
        SyncListenerReadout();
    }

    public CameraController Camera { get; }

    public ObservableCollection<SceneSourceItemViewModel> PlacedSources { get; } = [];

    public ObservableCollection<AudioSource> CatalogSources { get; } = [];

    [ObservableProperty]
    public partial Room? ActiveRoom { get; private set; }

    [ObservableProperty]
    public partial VisualMeshData? ActiveRoomMesh { get; private set; }

    public long RoomMeshVersion => _roomMeshVersion;

    public float[] MetricGridLines { get; private set; }

    [ObservableProperty]
    public partial SceneSourceItemViewModel? SelectedPlacedSource { get; set; }

    [ObservableProperty]
    public partial string CatalogSearchQuery { get; set; } = string.Empty;

    [ObservableProperty]
    public partial AudioSource? SelectedCatalogSource { get; set; }

    [ObservableProperty]
    public partial CameraMode CameraMode { get; set; } = CameraMode.Orbit;

    public bool IsFirstPersonMode => CameraMode == CameraMode.FirstPerson;

    public bool IsOrbitMode => CameraMode == CameraMode.Orbit;

    [ObservableProperty]
    public partial bool ShowGrid { get; set; } = true;

    [ObservableProperty]
    public partial bool RoomTranslucent { get; set; }

    [ObservableProperty]
    public partial GizmoAxis HighlightedGizmoAxis { get; set; }

    [ObservableProperty]
    public partial float ListenerX { get; private set; }

    [ObservableProperty]
    public partial float ListenerY { get; private set; }

    [ObservableProperty]
    public partial float ListenerZ { get; private set; }

    [ObservableProperty]
    public partial float ListenerYawDeg { get; private set; }

    [ObservableProperty]
    public partial float ListenerPitchDeg { get; private set; }

    [ObservableProperty]
    public partial string RoomHudLabel { get; private set; } = "Aucune salle chargée";

    public event Action? ViewportInvalidated;

    partial void OnCatalogSearchQueryChanged(string value) => ApplyCatalogFilter();

    partial void OnCameraModeChanged(CameraMode value)
    {
        Camera.Mode = value;
        OnPropertyChanged(nameof(IsFirstPersonMode));
        OnPropertyChanged(nameof(IsOrbitMode));
        ViewportInvalidated?.Invoke();
    }

    partial void OnShowGridChanged(bool value) => ViewportInvalidated?.Invoke();

    partial void OnRoomTranslucentChanged(bool value) => ViewportInvalidated?.Invoke();

    partial void OnSelectedPlacedSourceChanged(SceneSourceItemViewModel? value)
    {
        foreach (SceneSourceItemViewModel item in PlacedSources)
        {
            item.IsSelected = ReferenceEquals(item, value);
        }

        ViewportInvalidated?.Invoke();
    }

    [RelayCommand]
    public async Task LoadCatalogAsync()
    {
        _allCatalogSources = [.. await _sourceService.GetAllAsync().ConfigureAwait(true)];
        ApplyCatalogFilter();
        SelectedCatalogSource ??= CatalogSources.FirstOrDefault();
    }

    public async Task LoadRoomVisualAsync(Room room)
    {
        ArgumentNullException.ThrowIfNull(room);
        ClearMessages();

        try
        {
            IReadOnlyList<AcousticMaterial> materials = await _materialRepository.GetAllAsync().ConfigureAwait(true);
            Dictionary<int, string> colorsById = materials
                .Where(m => !string.IsNullOrWhiteSpace(m.ColorHex))
                .GroupBy(m => m.CatalogMaterialId)
                .ToDictionary(g => g.Key, g => g.First().ColorHex!);

            string path = File.Exists(room.VisualModelPath)
                ? room.VisualModelPath
                : room.AcousticModelPath;

            VisualMeshData mesh = await Task.Run(() => _visualMeshLoader.LoadMesh(path, colorsById)).ConfigureAwait(true);

            ActiveRoom = room;
            ActiveRoomMesh = mesh;
            _roomMeshVersion++;
            MetricGridLines = ProceduralMeshFactory.BuildMetricGridLines(mesh.Bounds);
            _domainScene = new AcousticScene(Guid.NewGuid(), room.Name, room.Id, _domainScene.UserProfileId);

            Camera.FrameRoom(mesh.Bounds);
            ApplyListenerTransform(Camera.GetListenerTransform());

            RoomHudLabel = string.Format(
                CultureInfo.InvariantCulture,
                "{0} — {1} triangles — {2:F0} m³",
                room.Name,
                mesh.TotalTriangleCount,
                room.ApproximateVolumeM3);
            StatusMessage = $"Scène 3D prête pour '{room.Name}'.";
            ViewportInvalidated?.Invoke();
        }
        catch (Exception ex) when (ex is FileNotFoundException or InvalidDataException or InvalidOperationException or IOException)
        {
            ErrorMessage = $"Impossible de charger le modèle 3D : {ex.Message}";
        }
    }

    [RelayCommand]
    public void AddSelectedCatalogSource()
    {
        ClearMessages();
        if (SelectedCatalogSource is null)
        {
            ErrorMessage = "Sélectionnez une source dans le catalogue.";
            return;
        }

        AddSourceToScene(SelectedCatalogSource);
    }

    public SceneSourceItemViewModel AddSourceToScene(AudioSource source, Vector3D? position = null)
    {
        ArgumentNullException.ThrowIfNull(source);
        ClearMessages();

        Vector3D spawnPos = position ?? ComputeDefaultSpawnPosition();
        SceneSourcePlacement placement = _domainScene.AddSource(source.Id, source.Name, spawnPos);
        uint voiceId = _nextVoiceId++;

        SceneSourceItemViewModel item = new(
            placement.Id,
            source.Id,
            voiceId,
            source.Name,
            source.AudioFilePath,
            source.Category,
            source.InstrumentType,
            source.VisualModelPath,
            spawnPos,
            OnItemPositionChanged,
            OnItemGainChanged,
            OnItemPlaybackChanged);

        try
        {
            _audioEngine.AddSourceFromWav(voiceId, source.AudioFilePath, spawnPos);
            _audioEngine.SetSourceGainDb(voiceId, item.GainDb);
            _audioEngine.SetSourcePlayback(voiceId, item.IsPlaying, item.IsMuted, item.IsSolo, item.LoopPlayback);
        }
        catch (Exception ex) when (ex is FileNotFoundException or InvalidOperationException or IOException)
        {
            _domainScene.RemoveSource(placement.Id);
            ErrorMessage = $"Impossible de charger la source audio : {ex.Message}";
            throw;
        }

        PlacedSources.Add(item);
        SelectedPlacedSource = item;
        StatusMessage = $"Source '{source.Name}' placée en scène ({spawnPos.X:F2}, {spawnPos.Y:F2}, {spawnPos.Z:F2}).";
        ViewportInvalidated?.Invoke();
        return item;
    }

    [RelayCommand]
    public void RemoveSelectedSource()
    {
        ClearMessages();
        if (SelectedPlacedSource is null)
        {
            return;
        }

        SceneSourceItemViewModel target = SelectedPlacedSource;
        _audioEngine.RemoveSource(target.EngineVoiceId);
        _domainScene.RemoveSource(target.PlacementId);
        PlacedSources.Remove(target);
        SelectedPlacedSource = PlacedSources.FirstOrDefault();
        StatusMessage = $"Source '{target.Label}' retirée de la scène.";
        ViewportInvalidated?.Invoke();
    }

    [RelayCommand]
    public void SetFirstPersonMode() => CameraMode = CameraMode.FirstPerson;

    [RelayCommand]
    public void SetOrbitMode() => CameraMode = CameraMode.Orbit;

    [RelayCommand]
    public void ResetCamera()
    {
        BoundingBox3D bounds = ActiveRoomMesh?.Bounds ?? ActiveRoom?.Bounds ?? BoundingBox3D.Empty;
        Camera.FrameRoom(bounds);
        ApplyListenerTransform(Camera.GetListenerTransform());
        ViewportInvalidated?.Invoke();
    }

    [RelayCommand]
    public void TogglePlaySelectedSource()
    {
        if (SelectedPlacedSource is not null)
        {
            SelectedPlacedSource.IsPlaying = !SelectedPlacedSource.IsPlaying;
        }
    }

    [RelayCommand]
    public void ToggleMuteSelectedSource()
    {
        if (SelectedPlacedSource is not null)
        {
            SelectedPlacedSource.IsMuted = !SelectedPlacedSource.IsMuted;
        }
    }

    [RelayCommand]
    public void ToggleSoloSelectedSource()
    {
        if (SelectedPlacedSource is not null)
        {
            SelectedPlacedSource.IsSolo = !SelectedPlacedSource.IsSolo;
        }
    }

    [RelayCommand]
    public void ConcertPlayAll()
    {
        _audioEngine.ConcertPlay();
        foreach (SceneSourceItemViewModel item in PlacedSources)
        {
            item.SetPlaybackWithoutNotify(isPlaying: true, item.IsMuted, item.IsSolo);
            _domainScene.SetSourcePlayback(item.PlacementId, true, item.IsMuted, item.IsSolo);
        }

        StatusMessage = "Lecture Concert démarrée.";
        ViewportInvalidated?.Invoke();
    }

    [RelayCommand]
    public void ConcertPauseAll()
    {
        _audioEngine.ConcertPause();
        foreach (SceneSourceItemViewModel item in PlacedSources)
        {
            item.SetPlaybackWithoutNotify(isPlaying: false, item.IsMuted, item.IsSolo);
            _domainScene.SetSourcePlayback(item.PlacementId, false, item.IsMuted, item.IsSolo);
        }

        StatusMessage = "Concert en pause.";
        ViewportInvalidated?.Invoke();
    }

    [RelayCommand]
    public void ConcertStopAll()
    {
        _audioEngine.ConcertStop();
        foreach (SceneSourceItemViewModel item in PlacedSources)
        {
            item.SetPlaybackWithoutNotify(isPlaying: false, item.IsMuted, item.IsSolo);
            _domainScene.SetSourcePlayback(item.PlacementId, false, item.IsMuted, item.IsSolo);
        }

        StatusMessage = "Concert arrêté.";
        ViewportInvalidated?.Invoke();
    }

    public void ApplyListenerTransform(Transform3D transform)
    {
        _domainScene.MoveListener(transform);
        _audioEngine.SetListenerTransform(transform);
        SyncListenerReadout();
    }

    public void SelectSourceById(Guid? placementId)
    {
        SelectedPlacedSource = placementId is Guid id
            ? PlacedSources.FirstOrDefault(s => s.PlacementId == id)
            : null;
    }

    public void MoveSource(Guid placementId, Vector3D newPosition)
    {
        SceneSourceItemViewModel? item = PlacedSources.FirstOrDefault(s => s.PlacementId == placementId);
        if (item is null)
        {
            return;
        }

        item.SetPositionWithoutNotify(newPosition);
        _domainScene.MoveSource(item.PlacementId, newPosition);
        _audioEngine.SetSourcePosition(item.EngineVoiceId, newPosition);
        ViewportInvalidated?.Invoke();
    }

    public VisualMeshData ResolveSourceVisualMesh(SceneSourceItemViewModel item)
    {
        ArgumentNullException.ThrowIfNull(item);

        if (!string.IsNullOrWhiteSpace(item.VisualModelPath) && File.Exists(item.VisualModelPath))
        {
            if (_customGlbMeshes.TryGetValue(item.VisualModelPath, out VisualMeshData? cachedCustom))
            {
                return cachedCustom;
            }

            try
            {
                VisualMeshData loaded = _visualMeshLoader.LoadMesh(
                    item.VisualModelPath,
                    normalizeToUnitHeight: true);
                if (loaded.SubMeshes.Count > 0)
                {
                    _customGlbMeshes[item.VisualModelPath] = loaded;
                    return loaded;
                }
            }
            catch (Exception ex) when (ex is FileNotFoundException or InvalidDataException or InvalidOperationException or IOException)
            {
                // Repli vers le maillage procédural de l'archétype.
            }
        }

        InstrumentArchetype archetype = ProceduralMeshFactory.InferArchetype(
            item.InstrumentType,
            item.Category,
            item.Label);

        if (!_archetypeMeshes.TryGetValue(archetype, out VisualMeshData? mesh))
        {
            mesh = ProceduralMeshFactory.CreateInstrumentMesh(archetype);
            _archetypeMeshes[archetype] = mesh;
        }

        return mesh;
    }

    public string GetSourceCacheKey(SceneSourceItemViewModel item)
    {
        ArgumentNullException.ThrowIfNull(item);
        if (!string.IsNullOrWhiteSpace(item.VisualModelPath) &&
            _customGlbMeshes.ContainsKey(item.VisualModelPath))
        {
            return $"glb:{item.VisualModelPath}";
        }

        InstrumentArchetype archetype = ProceduralMeshFactory.InferArchetype(
            item.InstrumentType,
            item.Category,
            item.Label);
        return $"arch:{archetype}";
    }

    public void RequestViewportRefresh() => ViewportInvalidated?.Invoke();

    private void OnItemPositionChanged(SceneSourceItemViewModel item)
    {
        Vector3D pos = item.Position;
        _domainScene.MoveSource(item.PlacementId, pos);
        _audioEngine.SetSourcePosition(item.EngineVoiceId, pos);
        ViewportInvalidated?.Invoke();
    }

    private void OnItemGainChanged(SceneSourceItemViewModel item)
    {
        _domainScene.SetSourceGain(item.PlacementId, item.GainDb);
        _audioEngine.SetSourceGainDb(item.EngineVoiceId, item.GainDb);
    }

    private void OnItemPlaybackChanged(SceneSourceItemViewModel item)
    {
        _domainScene.SetSourcePlayback(item.PlacementId, item.IsPlaying, item.IsMuted, item.IsSolo);
        _audioEngine.SetSourcePlayback(item.EngineVoiceId, item.IsPlaying, item.IsMuted, item.IsSolo, item.LoopPlayback);
        ViewportInvalidated?.Invoke();
    }

    private Vector3D ComputeDefaultSpawnPosition()
    {
        float floorY = ActiveRoomMesh is { } mesh && mesh.Bounds.Size.Length() > 1e-3f
            ? mesh.Bounds.Min.Y
            : 0f;

        (Vector3 fwd, Vector3 right, _) = CoordinateSystemConverter.ComputeBasisFromYawPitch(Camera.YawRadians, 0f);
        int index = PlacedSources.Count;
        float lateralOffset = ((index % 5) - 2) * 1.15f;
        float depthOffset = 2.6f + ((index / 5) * 1.1f);

        Vector3 spawn = Camera.ListenerPosition + (fwd * depthOffset) + (right * lateralOffset);
        return new Vector3D(MathF.Round(spawn.X, 2), MathF.Round(floorY, 2), MathF.Round(spawn.Z, 2));
    }

    private void SyncListenerReadout()
    {
        ListenerX = MathF.Round(Camera.ListenerPosition.X, 2);
        ListenerY = MathF.Round(Camera.ListenerPosition.Y, 2);
        ListenerZ = MathF.Round(Camera.ListenerPosition.Z, 2);
        ListenerYawDeg = MathF.Round(Camera.YawRadians * (180f / MathF.PI), 1);
        ListenerPitchDeg = MathF.Round(Camera.PitchRadians * (180f / MathF.PI), 1);
    }

    private void ApplyCatalogFilter()
    {
        CatalogSources.Clear();
        string query = CatalogSearchQuery.Trim();
        foreach (AudioSource src in _allCatalogSources)
        {
            if (string.IsNullOrEmpty(query) ||
                src.Name.Contains(query, StringComparison.OrdinalIgnoreCase) ||
                (src.InstrumentType?.Contains(query, StringComparison.OrdinalIgnoreCase) ?? false) ||
                (src.WorkGroup?.Contains(query, StringComparison.OrdinalIgnoreCase) ?? false))
            {
                CatalogSources.Add(src);
            }
        }
    }
}
