using System.Collections.ObjectModel;
using System.Globalization;
using System.Numerics;
using Auralizer.Application.Ports;
using Auralizer.Application.Scenes;
using Auralizer.Application.Services;
using Auralizer.Domain.Acoustics;
using Auralizer.Domain.Entities;
using Auralizer.Domain.ValueObjects;
using Auralizer.UI.Rendering;
using Auralizer.UI.Services;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace Auralizer.UI.ViewModels;

public sealed record SceneExternalContext(
    UserProfile? ActiveUser,
    string ReverbPluginId,
    ReverbMode ReverbMode,
    float ReverbWetMix);

public enum StageCatalogItemKind
{
    ConcertPreset = 0,
    SoloSource = 1,
}

public sealed record SceneStageCatalogItem(
    StageCatalogItemKind Kind,
    string DisplayName,
    string Subtitle,
    string? WorkGroup,
    AudioSource? Source)
{
    public string KindBadge => Kind == StageCatalogItemKind.ConcertPreset ? "Concert" : "Solo";

    public string SummaryLabel => $"{DisplayName} ({Subtitle})";
}

/// <summary>
/// ViewModel du studio 3D gérant la scène active, les caméras, le catalogue unifié concert/source, le mixage et la persistance.
/// </summary>
public sealed partial class Scene3DViewModel : ViewModelBase
{
    private const double EngineSampleRate = 48000.0;

    private readonly IAudioEnginePort _audioEngine;
    private readonly IVisualMeshLoader _visualMeshLoader;
    private readonly IAcousticMaterialRepository _materialRepository;
    private readonly AudioSourceService _sourceService;
    private readonly OrchestraPresetService _presetService;
    private readonly ISceneFileStore _sceneFileStore;
    private readonly IBinauralWavExporter _wavExporter;
    private readonly IFilePickerService _filePicker;
    private readonly IRoomGeometryLoader _roomGeometryLoader;

    private readonly Dictionary<InstrumentArchetype, VisualMeshData> _archetypeMeshes = [];
    private readonly Dictionary<string, VisualMeshData> _customGlbMeshes = new(StringComparer.OrdinalIgnoreCase);

    private List<AudioSource> _allCatalogSources = [];
    private readonly AcousticScene _domainScene;
    private VisualMeshData? _visualRoomMesh;
    private VisualMeshData? _acousticRoomMesh;
    private uint _nextVoiceId = 1u;
    private long _roomMeshVersion;
    private bool _suppressSeekCallback;
    private bool _suppressQuickRoomLoad;

    public Scene3DViewModel(
        IAudioEnginePort audioEngine,
        IVisualMeshLoader visualMeshLoader,
        IAcousticMaterialRepository materialRepository,
        AudioSourceService sourceService,
        OrchestraPresetService presetService,
        ISceneFileStore sceneFileStore,
        IBinauralWavExporter wavExporter,
        IFilePickerService filePicker,
        IRoomGeometryLoader roomGeometryLoader)
    {
        _audioEngine = audioEngine ?? throw new ArgumentNullException(nameof(audioEngine));
        _visualMeshLoader = visualMeshLoader ?? throw new ArgumentNullException(nameof(visualMeshLoader));
        _materialRepository = materialRepository ?? throw new ArgumentNullException(nameof(materialRepository));
        _sourceService = sourceService ?? throw new ArgumentNullException(nameof(sourceService));
        _presetService = presetService ?? throw new ArgumentNullException(nameof(presetService));
        _sceneFileStore = sceneFileStore ?? throw new ArgumentNullException(nameof(sceneFileStore));
        _wavExporter = wavExporter ?? throw new ArgumentNullException(nameof(wavExporter));
        _filePicker = filePicker ?? throw new ArgumentNullException(nameof(filePicker));
        _roomGeometryLoader = roomGeometryLoader ?? throw new ArgumentNullException(nameof(roomGeometryLoader));

        Camera = new CameraController();
        MetricGridLines = ProceduralMeshFactory.BuildMetricGridLines(BoundingBox3D.Empty);
        _domainScene = new AcousticScene(Guid.NewGuid(), "Scène active", Guid.Empty, Guid.Empty);
        SyncListenerReadout();
    }

    public CameraController Camera { get; }

    public ObservableCollection<SceneSourceItemViewModel> PlacedSources { get; } = [];

    public ObservableCollection<AudioSource> CatalogSources { get; } = [];

    public ObservableCollection<OrchestraWorkPreset> AvailablePresets { get; } = [];

    public ObservableCollection<SceneStageCatalogItem> StageCatalogItems { get; } = [];

    public Func<SceneExternalContext>? ExternalContextProvider { get; set; }

    public Func<SceneDocument, Task>? ExternalContextRestorer { get; set; }

    [ObservableProperty]
    public partial RoomsViewModel? RoomsPanel { get; set; }

    [ObservableProperty]
    public partial AudioSettingsViewModel? AudioPanel { get; set; }

    [ObservableProperty]
    public partial Room? QuickSelectedRoom { get; set; }

    [ObservableProperty]
    public partial OrchestraWorkPreset? SelectedPreset { get; set; }

    [ObservableProperty]
    public partial SceneStageCatalogItem? SelectedStageCatalogItem { get; set; }

    public string StageCatalogLoadToolTip => SelectedStageCatalogItem?.Kind == StageCatalogItemKind.SoloSource
        ? "Placer cette source individuelle sur la scène"
        : "Charger le concert sélectionné sur la scène";

    partial void OnSelectedStageCatalogItemChanged(SceneStageCatalogItem? value) =>
        OnPropertyChanged(nameof(StageCatalogLoadToolTip));

    [ObservableProperty]
    public partial Room? ActiveRoom { get; private set; }

    [ObservableProperty]
    public partial VisualMeshData? ActiveRoomMesh { get; private set; }

    public long RoomMeshVersion => _roomMeshVersion;

    public RoomStageZone? ActiveStageZone { get; private set; }

    public float[] AcousticEdgeLines { get; private set; } = [];

    public float[] ActiveRoomEdgeLines => ShowAcousticModel ? AcousticEdgeLines : [];

    public float[] MetricGridLines { get; private set; }

    [ObservableProperty]
    public partial SceneSourceItemViewModel? SelectedPlacedSource { get; set; }

    [ObservableProperty]
    public partial string CatalogSearchQuery { get; set; } = string.Empty;

    [ObservableProperty]
    public partial AudioSource? SelectedCatalogSource { get; set; }

    [ObservableProperty]
    public partial CameraMode CameraMode { get; set; } = CameraMode.FirstPerson;

    public bool IsFirstPersonMode => CameraMode == CameraMode.FirstPerson;

    public bool IsOrbitMode => CameraMode == CameraMode.Orbit;

    public string CameraModeToolTip => IsOrbitMode
        ? "Point de vue : Orbite — cliquer pour passer en 1re personne (V)"
        : "Point de vue : 1re personne — cliquer pour passer en vue Orbite (V)";

    public string AcousticModelToolTip => ShowAcousticModel
        ? "Maquette acoustique (Embree) — cliquer pour afficher la maquette visuelle (M)"
        : "Maquette visuelle — cliquer pour afficher la maquette acoustique (Embree) (M)";

    [ObservableProperty]
    public partial bool ShowAcousticModel { get; set; }

    public float StageSourceYawRadians => ActiveStageZone is { IsValid: true } stage
        ? MathF.Atan2(stage.NormalizedForward.X, stage.NormalizedForward.Z)
        : 0f;

    public bool RoomTranslucent => CameraMode == CameraMode.Orbit;

    public bool ShowGrid => CameraMode == CameraMode.Orbit;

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

    [ObservableProperty]
    public partial double ConcertPositionSeconds { get; set; }

    [ObservableProperty]
    public partial double ConcertDurationSeconds { get; private set; }

    [ObservableProperty]
    public partial bool IsConcertPlaying { get; private set; }

    public string ConcertPlayPauseToolTip =>
        IsConcertPlaying ? "Mettre en pause (Espace)" : "Démarrer la lecture (Espace)";

    partial void OnIsConcertPlayingChanged(bool value) =>
        OnPropertyChanged(nameof(ConcertPlayPauseToolTip));

    [ObservableProperty]
    public partial bool IsExportingWav { get; private set; }

    [ObservableProperty]
    public partial bool IsLoadingConcert { get; private set; }

    [ObservableProperty]
    public partial double LoadingProgress { get; private set; }

    [ObservableProperty]
    public partial bool IsFullScreen { get; set; }

    public bool IsBusy => IsLoadingConcert || IsExportingWav;

    partial void OnIsExportingWavChanged(bool value) =>
        OnPropertyChanged(nameof(IsBusy));

    partial void OnIsLoadingConcertChanged(bool value) =>
        OnPropertyChanged(nameof(IsBusy));

    public string ConcertTimeLabel =>
        $"{FormatTime(ConcertPositionSeconds)} / {FormatTime(ConcertDurationSeconds)}";

    public event Action? ViewportInvalidated;

    public event Action? CameraPoseChanged;

    public void NotifyCameraPoseChanged() => CameraPoseChanged?.Invoke();

    partial void OnCatalogSearchQueryChanged(string value) => ApplyCatalogFilter();

    partial void OnQuickSelectedRoomChanged(Room? value)
    {
        if (_suppressQuickRoomLoad || value is null || RoomsPanel is null)
        {
            return;
        }

        RoomsPanel.SelectedRoom = value;
        _ = RoomsPanel.LoadRoomIntoEngineAsync(value);
    }

    partial void OnConcertDurationSecondsChanged(double value) =>
        OnPropertyChanged(nameof(ConcertTimeLabel));

    partial void OnConcertPositionSecondsChanged(double value)
    {
        OnPropertyChanged(nameof(ConcertTimeLabel));
        if (!_suppressSeekCallback)
        {
            SeekConcert(value);
        }
    }

    partial void OnCameraModeChanged(CameraMode value)
    {
        Camera.Mode = value;
        if (value == CameraMode.Orbit)
        {
            Camera.FrameOrbitOverListener(GetActiveRoomBounds());
        }

        OnPropertyChanged(nameof(IsFirstPersonMode));
        OnPropertyChanged(nameof(IsOrbitMode));
        OnPropertyChanged(nameof(CameraModeToolTip));
        OnPropertyChanged(nameof(RoomTranslucent));
        OnPropertyChanged(nameof(ShowGrid));
        ViewportInvalidated?.Invoke();
    }

    partial void OnShowAcousticModelChanged(bool value)
    {
        OnPropertyChanged(nameof(AcousticModelToolTip));
        VisualMeshData? nextMesh = value && _acousticRoomMesh is not null
            ? _acousticRoomMesh
            : _visualRoomMesh;
        if (nextMesh is null)
        {
            return;
        }

        ActiveRoomMesh = nextMesh;
        _roomMeshVersion++;
        UpdateRoomHudLabel();
        OnPropertyChanged(nameof(ActiveRoomEdgeLines));
        ViewportInvalidated?.Invoke();
    }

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

        string? previousWork = SelectedPreset?.WorkGroup;
        AvailablePresets.Clear();
        foreach (OrchestraWorkPreset preset in OrchestraPresetService.GetAvailablePresets(_allCatalogSources))
        {
            AvailablePresets.Add(preset);
        }

        SelectedPreset = previousWork is not null
            ? AvailablePresets.FirstOrDefault(p => string.Equals(p.WorkGroup, previousWork, StringComparison.OrdinalIgnoreCase))
            : AvailablePresets.FirstOrDefault();

        string? prevStageWork = SelectedStageCatalogItem?.WorkGroup;
        Guid? prevStageSourceId = SelectedStageCatalogItem?.Source?.Id;

        StageCatalogItems.Clear();
        foreach (OrchestraWorkPreset preset in AvailablePresets)
        {
            StageCatalogItems.Add(new SceneStageCatalogItem(
                StageCatalogItemKind.ConcertPreset,
                preset.DisplayName,
                string.Format(CultureInfo.InvariantCulture, "{0} pistes · {1:F0} s", preset.TrackCount, preset.DurationSeconds),
                preset.WorkGroup,
                Source: null));
        }

        foreach (AudioSource solo in _allCatalogSources
            .Where(s => string.IsNullOrWhiteSpace(s.WorkGroup))
            .OrderBy(s => s.Name, StringComparer.OrdinalIgnoreCase))
        {
            StageCatalogItems.Add(new SceneStageCatalogItem(
                StageCatalogItemKind.SoloSource,
                solo.Name,
                string.Format(CultureInfo.InvariantCulture, "{0} · {1:F0} s", solo.Category, solo.Format.DurationSeconds),
                WorkGroup: null,
                solo));
        }

        SelectedStageCatalogItem = StageCatalogItems.FirstOrDefault(item =>
                (prevStageWork is not null && string.Equals(item.WorkGroup, prevStageWork, StringComparison.OrdinalIgnoreCase))
                || (prevStageSourceId is { } srcId && item.Source?.Id == srcId))
            ?? StageCatalogItems.FirstOrDefault();
    }

    public async Task LoadRoomVisualAsync(Room room, bool frameCamera = true)
    {
        ArgumentNullException.ThrowIfNull(room);
        ClearMessages();

        try
        {
            IReadOnlyList<AcousticMaterial> materials = await _materialRepository.GetAllAsync().ConfigureAwait(true);
            Dictionary<int, string> visualColorsById = materials
                .Where(m => !string.IsNullOrWhiteSpace(m.ColorHex)
                    && !string.Equals(m.ColorHex.Trim(), "#FFFFFF", StringComparison.OrdinalIgnoreCase))
                .GroupBy(m => m.CatalogMaterialId)
                .ToDictionary(g => g.Key, g => g.First().ColorHex!);

            Dictionary<int, string> acousticColorsById = materials
                .GroupBy(m => m.CatalogMaterialId)
                .ToDictionary(
                    g => g.Key,
                    g =>
                    {
                        AcousticMaterial material = g.First();
                        (float low, float mid, float high) = material.Absorption.ToThreeBandAbsorption();
                        return ProceduralMeshFactory.ComputeAcousticAbsorptionColorHex(
                            (low + mid + high) / 3f,
                            material.CatalogMaterialId);
                    });

            string visualPath = File.Exists(room.VisualModelPath)
                ? room.VisualModelPath
                : room.AcousticModelPath;

            VisualMeshData visualMesh = await Task.Run(() => _visualMeshLoader.LoadMesh(visualPath, visualColorsById))
                .ConfigureAwait(true);

            VisualMeshData acousticMesh;
            float[] acousticEdges;
            if (File.Exists(room.AcousticModelPath))
            {
                (acousticMesh, acousticEdges) = await Task.Run(() =>
                {
                    VisualMeshData mesh = _visualMeshLoader.LoadMesh(room.AcousticModelPath, acousticColorsById);
                    float[] edges = ProceduralMeshFactory.BuildAcousticSurfaceEdgeLines(mesh);
                    return (mesh, edges);
                }).ConfigureAwait(true);
            }
            else
            {
                acousticMesh = visualMesh;
                acousticEdges = await Task.Run(() => ProceduralMeshFactory.BuildAcousticSurfaceEdgeLines(visualMesh))
                    .ConfigureAwait(true);
            }

            AcousticRoomGeometry? detectedGeometry = null;
            if (!RoomStageResolver.IsKnownSeededHall(room.Name) && File.Exists(room.AcousticModelPath))
            {
                try
                {
                    detectedGeometry = await Task.Run(() => _roomGeometryLoader.LoadRoomGeometry(room.AcousticModelPath))
                        .ConfigureAwait(true);
                }
                catch (Exception ex) when (ex is FileNotFoundException or InvalidDataException or InvalidOperationException or IOException)
                {
                    detectedGeometry = null;
                }
            }

            ActiveRoom = room;
            _suppressQuickRoomLoad = true;
            try
            {
                QuickSelectedRoom = room;
            }
            finally
            {
                _suppressQuickRoomLoad = false;
            }

            _visualRoomMesh = visualMesh;
            _acousticRoomMesh = acousticMesh;
            AcousticEdgeLines = acousticEdges;
            ActiveRoomMesh = ShowAcousticModel ? acousticMesh : visualMesh;
            _roomMeshVersion++;
            OnPropertyChanged(nameof(ActiveRoomEdgeLines));
            ActiveStageZone = RoomStageResolver.ResolveStage(room.Name, visualMesh.Bounds, detectedGeometry, materials);
            MetricGridLines = ProceduralMeshFactory.BuildMetricGridLines(visualMesh.Bounds, ActiveStageZone);
            _domainScene.SetRoom(room.Name, room.Id);

            if (frameCamera)
            {
                Camera.FrameRoom(visualMesh.Bounds, ActiveStageZone);
                ApplyListenerTransform(Camera.GetListenerTransform());
            }

            UpdateRoomHudLabel();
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
        SceneSourceItemViewModel item = AddSourceInternal(
            source.Id,
            source.Name,
            source.AudioFilePath,
            source.Category,
            source.InstrumentType,
            source.VisualModelPath,
            spawnPos,
            source.Format.DurationSeconds,
            OrchestraPresetService.InferSectionColorHex(source.InstrumentType, source.Category, source.Name),
            gainDb: 0f,
            isPlaying: true,
            isMuted: false,
            isSolo: false,
            loopPlayback: true);

        SelectedPlacedSource = item;
        RecalculateConcertDuration();
        StatusMessage = $"Source '{source.Name}' placée en scène ({spawnPos.X:F2}, {spawnPos.Y:F2}, {spawnPos.Z:F2}).";
        ViewportInvalidated?.Invoke();
        return item;
    }

    public async Task<SceneSourceItemViewModel> AddSourceToSceneAsync(AudioSource source, Vector3D? position = null)
    {
        ArgumentNullException.ThrowIfNull(source);
        ClearMessages();

        Vector3D spawnPos = position ?? ComputeDefaultSpawnPosition();
        StatusMessage = $"Chargement de la source '{source.Name}'…";
        await Task.Yield();

        SceneSourceItemViewModel item = await AddSourceInternalAsync(
            source.Id,
            source.Name,
            source.AudioFilePath,
            source.Category,
            source.InstrumentType,
            source.VisualModelPath,
            spawnPos,
            source.Format.DurationSeconds,
            OrchestraPresetService.InferSectionColorHex(source.InstrumentType, source.Category, source.Name),
            gainDb: 0f,
            isPlaying: true,
            isMuted: false,
            isSolo: false,
            loopPlayback: true);

        LoadingProgress = 100.0;
        SelectedPlacedSource = item;
        RecalculateConcertDuration();
        StatusMessage = $"Source '{source.Name}' placée en scène ({spawnPos.X:F2}, {spawnPos.Y:F2}, {spawnPos.Z:F2}).";
        ViewportInvalidated?.Invoke();
        return item;
    }

    [RelayCommand]
    public void LoadSelectedOrchestraPreset()
    {
        ClearMessages();
        if (SelectedPreset is null)
        {
            ErrorMessage = "Aucun preset d'orchestre PHENICX disponible.";
            return;
        }

        if (LoadOrchestraPreset(SelectedPreset.WorkGroup) > 0)
        {
            ConcertPlayAll();
        }
    }

    [RelayCommand]
    public async Task LoadSelectedStageCatalogItemAsync()
    {
        if (IsLoadingConcert)
        {
            return;
        }

        ClearMessages();
        if (SelectedStageCatalogItem is null)
        {
            ErrorMessage = "Sélectionnez un concert ou une source à charger.";
            return;
        }

        if (SelectedStageCatalogItem.Kind == StageCatalogItemKind.ConcertPreset &&
            !string.IsNullOrWhiteSpace(SelectedStageCatalogItem.WorkGroup))
        {
            if (await LoadOrchestraPresetAsync(SelectedStageCatalogItem.WorkGroup) > 0)
            {
                ConcertPlayAll();
            }

            return;
        }

        if (SelectedStageCatalogItem.Source is { } soloSource)
        {
            IsLoadingConcert = true;
            LoadingProgress = 0;
            try
            {
                await AddSourceToSceneAsync(soloSource);
            }
            catch (Exception ex) when (ex is FileNotFoundException or InvalidOperationException or IOException)
            {
                ErrorMessage = $"Impossible de charger la source '{soloSource.Name}' : {ex.Message}";
            }
            finally
            {
                IsLoadingConcert = false;
            }
        }
    }

    public async Task<int> LoadOrchestraPresetAsync(string workGroup)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(workGroup);
        if (IsLoadingConcert)
        {
            return 0;
        }

        ClearMessages();
        IsLoadingConcert = true;
        LoadingProgress = 0;

        try
        {
            BoundingBox3D bounds = (_visualRoomMesh ?? ActiveRoomMesh)?.Bounds ?? ActiveRoom?.Bounds ?? BoundingBox3D.Empty;
            RoomStageZone stage = ActiveStageZone ?? RoomStageResolver.ResolveStage(ActiveRoom?.Name, bounds);
            VisualMeshData? stageMesh = _visualRoomMesh ?? ActiveRoomMesh;

            IReadOnlyList<OrchestraDeskPlacement> layout = await Task.Run(() =>
                OrchestraPresetService.BuildOrchestraLayoutOnStage(
                    workGroup,
                    _allCatalogSources,
                    stage,
                    bounds,
                    (x, z, fallbackY) => RoomStageResolver.SampleStageFloorY(stageMesh, x, z, fallbackY)));

            if (layout.Count == 0)
            {
                ErrorMessage = $"Aucune piste trouvée pour le concert '{workGroup}'.";
                return 0;
            }

            ClearAllSources();
            StatusMessage = $"Chargement du concert '{workGroup}' (0/{layout.Count})…";
            await Task.Yield();

            float defaultGainDb = layout.Count > 6 ? -6f : 0f;
            for (int i = 0; i < layout.Count; i++)
            {
                OrchestraDeskPlacement desk = layout[i];
                SceneSourceItemViewModel item = await AddSourceInternalAsync(
                    desk.Source.Id,
                    desk.Source.Name,
                    desk.Source.AudioFilePath,
                    desk.Source.Category,
                    desk.Source.InstrumentType,
                    desk.Source.VisualModelPath,
                    desk.Position,
                    desk.Source.Format.DurationSeconds,
                    desk.ColorHex,
                    gainDb: defaultGainDb,
                    isPlaying: false,
                    isMuted: false,
                    isSolo: false,
                    loopPlayback: true);

                LoadingProgress = (i + 1) * 100.0 / layout.Count;
                StatusMessage = $"Chargement du concert '{workGroup}' ({i + 1}/{layout.Count} : {item.Label})…";
                await Task.Yield();
            }

            SelectedPlacedSource = PlacedSources.FirstOrDefault();
            _audioEngine.ConcertSeek(0ul);
            SetConcertPositionWithoutSeek(0.0);
            RecalculateConcertDuration();
            IsConcertPlaying = false;

            StatusMessage = $"Concert '{workGroup}' déployé ({PlacedSources.Count} pupitres).";
            ViewportInvalidated?.Invoke();
            return PlacedSources.Count;
        }
        catch (Exception ex) when (ex is FileNotFoundException or InvalidOperationException or IOException)
        {
            ErrorMessage = $"Impossible de charger le concert '{workGroup}' : {ex.Message}";
            return 0;
        }
        finally
        {
            IsLoadingConcert = false;
        }
    }

    public int LoadOrchestraPreset(string workGroup)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(workGroup);
        ClearMessages();

        BoundingBox3D bounds = (_visualRoomMesh ?? ActiveRoomMesh)?.Bounds ?? ActiveRoom?.Bounds ?? BoundingBox3D.Empty;
        RoomStageZone stage = ActiveStageZone ?? RoomStageResolver.ResolveStage(ActiveRoom?.Name, bounds);
        IReadOnlyList<OrchestraDeskPlacement> layout = OrchestraPresetService.BuildOrchestraLayoutOnStage(
            workGroup,
            _allCatalogSources,
            stage,
            bounds,
            (x, z, fallbackY) => RoomStageResolver.SampleStageFloorY(_visualRoomMesh ?? ActiveRoomMesh, x, z, fallbackY));

        if (layout.Count == 0)
        {
            ErrorMessage = $"Aucune piste trouvée pour le concert '{workGroup}'.";
            return 0;
        }

        ClearAllSources();

        float defaultGainDb = layout.Count > 6 ? -6f : 0f;
        foreach (OrchestraDeskPlacement desk in layout)
        {
            AddSourceInternal(
                desk.Source.Id,
                desk.Source.Name,
                desk.Source.AudioFilePath,
                desk.Source.Category,
                desk.Source.InstrumentType,
                desk.Source.VisualModelPath,
                desk.Position,
                desk.Source.Format.DurationSeconds,
                desk.ColorHex,
                gainDb: defaultGainDb,
                isPlaying: false,
                isMuted: false,
                isSolo: false,
                loopPlayback: true);
        }

        SelectedPlacedSource = PlacedSources.FirstOrDefault();
        _audioEngine.ConcertSeek(0ul);
        SetConcertPositionWithoutSeek(0.0);
        RecalculateConcertDuration();
        IsConcertPlaying = false;

        StatusMessage = $"Concert '{workGroup}' déployé ({PlacedSources.Count} pupitres).";
        ViewportInvalidated?.Invoke();
        return PlacedSources.Count;
    }

    [RelayCommand]
    public void ClearAllSources()
    {
        _audioEngine.ConcertStop();
        IsConcertPlaying = false;
        SetConcertPositionWithoutSeek(0.0);

        foreach (SceneSourceItemViewModel item in PlacedSources)
        {
            _audioEngine.RemoveSource(item.EngineVoiceId);
            _domainScene.RemoveSource(item.PlacementId);
        }

        PlacedSources.Clear();
        SelectedPlacedSource = null;
        RecalculateConcertDuration();
        ViewportInvalidated?.Invoke();
    }

    [RelayCommand]
    public void RemoveSelectedSource()
    {
        if (SelectedPlacedSource is not null)
        {
            RemoveSource(SelectedPlacedSource);
        }
    }

    public void RemoveSource(SceneSourceItemViewModel target)
    {
        ArgumentNullException.ThrowIfNull(target);
        ClearMessages();
        if (!PlacedSources.Contains(target))
        {
            return;
        }

        bool wasSelected = ReferenceEquals(SelectedPlacedSource, target);
        _audioEngine.RemoveSource(target.EngineVoiceId);
        _domainScene.RemoveSource(target.PlacementId);
        PlacedSources.Remove(target);
        if (wasSelected)
        {
            SelectedPlacedSource = PlacedSources.FirstOrDefault();
        }

        RecalculateConcertDuration();
        StatusMessage = $"Source '{target.Label}' retirée de la scène.";
        ViewportInvalidated?.Invoke();
    }

    [RelayCommand]
    public void ToggleCameraMode() => CameraMode = IsFirstPersonMode ? CameraMode.Orbit : CameraMode.FirstPerson;

    [RelayCommand]
    public void ToggleAcousticModel() => ShowAcousticModel = !ShowAcousticModel;

    [RelayCommand]
    public void SetFirstPersonMode() => CameraMode = CameraMode.FirstPerson;

    [RelayCommand]
    public void SetOrbitMode() => CameraMode = CameraMode.Orbit;

    [RelayCommand]
    public void ResetCamera()
    {
        Camera.FrameRoom(GetActiveRoomBounds(), ActiveStageZone);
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
    public void ConcertTogglePlayPause()
    {
        if (IsConcertPlaying)
        {
            ConcertPauseAll();
        }
        else
        {
            ConcertPlayAll();
        }
    }

    [RelayCommand]
    public void ConcertPlayAll()
    {
        _audioEngine.ConcertPlay();
        IsConcertPlaying = true;
        foreach (SceneSourceItemViewModel item in PlacedSources)
        {
            item.SetPlaybackWithoutNotify(isPlaying: true, item.IsMuted, item.IsSolo);
            _domainScene.SetSourcePlayback(item.PlacementId, true, item.IsMuted, item.IsSolo);
        }

        StatusMessage = $"Lecture démarrée ({PlacedSources.Count} piste(s)).";
        ViewportInvalidated?.Invoke();
    }

    [RelayCommand]
    public void ConcertPauseAll()
    {
        _audioEngine.ConcertPause();
        IsConcertPlaying = false;
        foreach (SceneSourceItemViewModel item in PlacedSources)
        {
            item.SetPlaybackWithoutNotify(isPlaying: false, item.IsMuted, item.IsSolo);
            _domainScene.SetSourcePlayback(item.PlacementId, false, item.IsMuted, item.IsSolo);
        }

        StatusMessage = "Lecture en pause.";
        ViewportInvalidated?.Invoke();
    }

    [RelayCommand]
    public void ConcertStopAll()
    {
        _audioEngine.ConcertStop();
        IsConcertPlaying = false;
        SetConcertPositionWithoutSeek(0.0);
        foreach (SceneSourceItemViewModel item in PlacedSources)
        {
            item.SetPlaybackWithoutNotify(isPlaying: false, item.IsMuted, item.IsSolo);
            _domainScene.SetSourcePlayback(item.PlacementId, false, item.IsMuted, item.IsSolo);
        }

        StatusMessage = "Lecture arrêtée.";
        ViewportInvalidated?.Invoke();
    }

    public void SeekConcert(double positionSeconds)
    {
        double clamped = Math.Clamp(positionSeconds, 0.0, Math.Max(0.0, ConcertDurationSeconds));
        ulong frameIndex = (ulong)Math.Round(clamped * EngineSampleRate);
        _audioEngine.ConcertSeek(frameIndex);
        SetConcertPositionWithoutSeek(clamped);
    }

    public void RefreshConcertClock()
    {
        AudioEngineStats stats = _audioEngine.GetStats();
        double seconds = stats.ConcertFrameCursor / EngineSampleRate;
        if (ConcertDurationSeconds > 0.0)
        {
            seconds %= ConcertDurationSeconds;
        }

        SetConcertPositionWithoutSeek(seconds);
    }

    public SceneDocument BuildSceneDocument(string? sceneName = null)
    {
        SceneExternalContext? ctx = ExternalContextProvider?.Invoke();

        SceneRoomReference? roomRef = ActiveRoom is { } room
            ? new SceneRoomReference(
                room.Id,
                room.Name,
                room.VisualModelPath,
                room.AcousticModelPath,
                room.MaterialsCatalogPath)
            : null;

        SceneUserReference? userRef = ctx?.ActiveUser is { } user
            ? new SceneUserReference(user.Id, user.Name, user.HrtfFilePath, user.HrtfDisplayName)
            : null;

        SceneReverbSettings reverbRef = ctx is not null
            ? new SceneReverbSettings(ctx.ReverbPluginId, ctx.ReverbMode, ctx.ReverbWetMix)
            : new SceneReverbSettings("steamaudio", ReverbMode.Hybrid, 0.35f);

        SceneListenerSnapshot listenerSnap = SceneListenerSnapshot.FromTransform(Camera.GetListenerTransform());

        List<SceneSourceDocument> sourceDocs = PlacedSources.Select(s => new SceneSourceDocument(
            s.AudioSourceId,
            s.Label,
            s.AudioFilePath,
            s.VisualModelPath,
            s.Category,
            s.InstrumentType,
            s.PosX,
            s.PosY,
            s.PosZ,
            s.GainDb,
            s.IsPlaying,
            s.IsMuted,
            s.IsSolo,
            s.LoopPlayback,
            s.ColorHex)).ToList();

        string resolvedName = !string.IsNullOrWhiteSpace(sceneName)
            ? sceneName.Trim()
            : (ActiveRoom?.Name ?? "Scène Auralizer");

        return new SceneDocument(
            SceneDocument.CurrentSchemaVersion,
            resolvedName,
            DateTimeOffset.UtcNow,
            roomRef,
            userRef,
            reverbRef,
            listenerSnap,
            sourceDocs);
    }

    [RelayCommand]
    public async Task SaveSceneAsync()
    {
        ClearMessages();
        string suggested = string.Format(
            CultureInfo.InvariantCulture,
            "{0}.auralscene.json",
            ActiveRoom?.Name ?? "auralizer_scene");

        string? filePath = await _filePicker.PickSaveSceneFileAsync(suggested).ConfigureAwait(true);
        if (string.IsNullOrWhiteSpace(filePath))
        {
            return;
        }

        await SaveSceneToFileAsync(filePath).ConfigureAwait(true);
    }

    public async Task SaveSceneToFileAsync(string filePath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(filePath);
        ClearMessages();

        try
        {
            SceneDocument doc = BuildSceneDocument(Path.GetFileNameWithoutExtension(filePath));
            await _sceneFileStore.SaveAsync(filePath, doc).ConfigureAwait(true);
            StatusMessage = $"Scène enregistrée ({doc.Sources.Count} source(s)) : {Path.GetFileName(filePath)}";
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            ErrorMessage = $"Échec de sauvegarde : {ex.Message}";
        }
    }

    [RelayCommand]
    public async Task LoadSceneAsync()
    {
        ClearMessages();
        string? filePath = await _filePicker.PickOpenSceneFileAsync().ConfigureAwait(true);
        if (string.IsNullOrWhiteSpace(filePath))
        {
            return;
        }

        await LoadSceneFromFileAsync(filePath).ConfigureAwait(true);
    }

    public async Task LoadSceneFromFileAsync(string filePath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(filePath);
        ClearMessages();

        try
        {
            SceneDocument doc = await _sceneFileStore.LoadAsync(filePath).ConfigureAwait(true);
            ClearAllSources();

            if (ExternalContextRestorer is not null)
            {
                await ExternalContextRestorer(doc).ConfigureAwait(true);
            }

            RestoreListenerFromSnapshot(doc.Listener);

            foreach (SceneSourceDocument src in doc.Sources)
            {
                if (!File.Exists(src.AudioFilePath))
                {
                    continue;
                }

                double duration = _allCatalogSources
                    .FirstOrDefault(c => c.Id == src.AudioSourceId)?.Format.DurationSeconds ?? 0.0;

                AddSourceInternal(
                    src.AudioSourceId,
                    src.Label,
                    src.AudioFilePath,
                    src.Category,
                    src.InstrumentType,
                    src.VisualModelPath,
                    new Vector3D(src.PosX, src.PosY, src.PosZ),
                    duration,
                    src.ColorHex,
                    src.GainDb,
                    src.IsPlaying,
                    src.IsMuted,
                    src.IsSolo,
                    src.LoopPlayback);
            }

            SelectedPlacedSource = PlacedSources.FirstOrDefault();
            IsConcertPlaying = PlacedSources.Any(s => s.IsPlaying);
            RecalculateConcertDuration();
            StatusMessage = $"Scène '{doc.Name}' rechargée ({PlacedSources.Count} source(s)).";
            ViewportInvalidated?.Invoke();
        }
        catch (Exception ex) when (ex is FileNotFoundException or InvalidDataException or IOException or InvalidOperationException)
        {
            ErrorMessage = $"Échec du chargement de scène : {ex.Message}";
        }
    }

    [RelayCommand]
    public async Task ExportBinauralWavAsync()
    {
        ClearMessages();
        if (PlacedSources.Count == 0)
        {
            ErrorMessage = "Placez au moins une source en scène avant d'exporter en WAV.";
            return;
        }

        string suggested = string.Format(
            CultureInfo.InvariantCulture,
            "{0}_binaural.wav",
            ActiveRoom?.Name ?? "auralizer");

        string? outputPath = await _filePicker.PickSaveWavFileAsync(suggested).ConfigureAwait(true);
        if (string.IsNullOrWhiteSpace(outputPath))
        {
            return;
        }

        await ExportBinauralWavToFileAsync(outputPath).ConfigureAwait(true);
    }

    public async Task<BinauralExportResult?> ExportBinauralWavToFileAsync(
        string outputWavPath,
        double? durationSeconds = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(outputWavPath);
        ClearMessages();

        IsExportingWav = true;
        try
        {
            SceneDocument doc = BuildSceneDocument();
            AcousticRoomGeometry? geometry = null;
            IReadOnlyList<AcousticMaterial>? materials = null;

            if (ActiveRoom is { } room && File.Exists(room.AcousticModelPath))
            {
                geometry = _roomGeometryLoader.LoadRoomGeometry(room.AcousticModelPath);
                materials = await _materialRepository.GetAllAsync().ConfigureAwait(true);
            }

            double resolvedDuration = durationSeconds
                ?? Math.Clamp(ConcertDurationSeconds > 0.1 ? ConcertDurationSeconds : 5.0, 0.5, 300.0);

            BinauralExportResult result = await _wavExporter.ExportSceneOfflineAsync(
                doc,
                geometry,
                materials,
                new BinauralExportOptions(outputWavPath, resolvedDuration)).ConfigureAwait(true);

            StatusMessage = string.Format(
                CultureInfo.InvariantCulture,
                "Export binaural réussi : {0} ({1:F1} s, pic {2:F2}).",
                Path.GetFileName(result.OutputWavPath),
                result.DurationSeconds,
                result.PeakLinear);

            return result;
        }
        catch (Exception ex) when (ex is IOException or InvalidOperationException or ArgumentException or FileNotFoundException)
        {
            ErrorMessage = $"Échec de l'export WAV : {ex.Message}";
            return null;
        }
        finally
        {
            IsExportingWav = false;
        }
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

    private SceneSourceItemViewModel CreateSourceItemViewModel(
        Guid placementId,
        Guid audioSourceId,
        uint voiceId,
        string label,
        string audioFilePath,
        string category,
        string? instrumentType,
        string? visualModelPath,
        Vector3D position,
        double durationSeconds,
        string colorHex,
        float gainDb,
        bool isPlaying,
        bool isMuted,
        bool isSolo,
        bool loopPlayback)
    {
        SceneSourceItemViewModel item = new(
            placementId,
            audioSourceId,
            voiceId,
            label,
            audioFilePath,
            category,
            instrumentType,
            visualModelPath,
            position,
            durationSeconds,
            colorHex,
            OnItemPositionChanged,
            OnItemGainChanged,
            OnItemPlaybackChanged,
            RemoveSource,
            OnItemDisplayChanged);

        item.SetPlaybackWithoutNotify(isPlaying, isMuted, isSolo);
        item.GainDb = gainDb;
        item.LoopPlayback = loopPlayback;
        return item;
    }

    private async Task<SceneSourceItemViewModel> AddSourceInternalAsync(
        Guid audioSourceId,
        string label,
        string audioFilePath,
        string category,
        string? instrumentType,
        string? visualModelPath,
        Vector3D position,
        double durationSeconds,
        string colorHex,
        float gainDb,
        bool isPlaying,
        bool isMuted,
        bool isSolo,
        bool loopPlayback)
    {
        SceneSourcePlacement placement = _domainScene.AddSource(audioSourceId, label, position);
        uint voiceId = _nextVoiceId++;

        try
        {
            await Task.Run(() =>
            {
                _audioEngine.AddSourceFromWav(voiceId, audioFilePath, position);
                _audioEngine.SetSourceGainDb(voiceId, gainDb);
                _audioEngine.SetSourcePlayback(voiceId, isPlaying, isMuted, isSolo, loopPlayback);
            });
        }
        catch (Exception ex) when (ex is FileNotFoundException or InvalidOperationException or IOException)
        {
            _domainScene.RemoveSource(placement.Id);
            ErrorMessage = $"Impossible de charger la source audio : {ex.Message}";
            throw;
        }

        SceneSourceItemViewModel item = CreateSourceItemViewModel(
            placement.Id,
            audioSourceId,
            voiceId,
            label,
            audioFilePath,
            category,
            instrumentType,
            visualModelPath,
            position,
            durationSeconds,
            colorHex,
            gainDb,
            isPlaying,
            isMuted,
            isSolo,
            loopPlayback);

        PlacedSources.Add(item);
        return item;
    }

    private SceneSourceItemViewModel AddSourceInternal(
        Guid audioSourceId,
        string label,
        string audioFilePath,
        string category,
        string? instrumentType,
        string? visualModelPath,
        Vector3D position,
        double durationSeconds,
        string colorHex,
        float gainDb,
        bool isPlaying,
        bool isMuted,
        bool isSolo,
        bool loopPlayback)
    {
        SceneSourcePlacement placement = _domainScene.AddSource(audioSourceId, label, position);
        uint voiceId = _nextVoiceId++;

        try
        {
            _audioEngine.AddSourceFromWav(voiceId, audioFilePath, position);
            _audioEngine.SetSourceGainDb(voiceId, gainDb);
            _audioEngine.SetSourcePlayback(voiceId, isPlaying, isMuted, isSolo, loopPlayback);
        }
        catch (Exception ex) when (ex is FileNotFoundException or InvalidOperationException or IOException)
        {
            _domainScene.RemoveSource(placement.Id);
            ErrorMessage = $"Impossible de charger la source audio : {ex.Message}";
            throw;
        }

        SceneSourceItemViewModel item = CreateSourceItemViewModel(
            placement.Id,
            audioSourceId,
            voiceId,
            label,
            audioFilePath,
            category,
            instrumentType,
            visualModelPath,
            position,
            durationSeconds,
            colorHex,
            gainDb,
            isPlaying,
            isMuted,
            isSolo,
            loopPlayback);

        PlacedSources.Add(item);
        return item;
    }

    private BoundingBox3D GetActiveRoomBounds() =>
        (_visualRoomMesh ?? ActiveRoomMesh)?.Bounds ?? ActiveRoom?.Bounds ?? BoundingBox3D.Empty;

    private void RestoreListenerFromSnapshot(SceneListenerSnapshot snapshot)
    {
        Transform3D transform = snapshot.ToTransform3D();
        Camera.ListenerPosition = new Vector3(transform.Position.X, transform.Position.Y, transform.Position.Z);
        Vector3D fwd = transform.Forward;
        Camera.YawRadians = MathF.Atan2(-fwd.X, -fwd.Z);
        Camera.PitchRadians = Math.Clamp(MathF.Asin(Math.Clamp(fwd.Y, -0.99f, 0.99f)), CameraController.MinPitchRadians, CameraController.MaxPitchRadians);
        if (Camera.Mode == CameraMode.Orbit)
        {
            Camera.FrameOrbitOverListener(GetActiveRoomBounds());
        }

        ApplyListenerTransform(transform);
    }

    private void SetConcertPositionWithoutSeek(double seconds)
    {
        _suppressSeekCallback = true;
        try
        {
            ConcertPositionSeconds = seconds;
        }
        finally
        {
            _suppressSeekCallback = false;
        }
    }

    private void RecalculateConcertDuration()
    {
        ConcertDurationSeconds = PlacedSources.Count > 0
            ? Math.Max(1.0, PlacedSources.Max(s => s.DurationSeconds))
            : 0.0;
    }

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

    private void OnItemDisplayChanged(SceneSourceItemViewModel _) => ViewportInvalidated?.Invoke();

    private Vector3D ComputeDefaultSpawnPosition()
    {
        int index = PlacedSources.Count;
        float lateralOffset = ((index % 5) - 2) * 1.15f;

        if (ActiveStageZone is { IsValid: true } stage)
        {
            Vector3D toBackstage = stage.NormalizedForward * -1f;
            float clampedLateral = Math.Clamp(lateralOffset, -stage.WidthMeters * 0.42f, stage.WidthMeters * 0.42f);
            float rowOffset = Math.Clamp(((index / 5) - 0.5f) * 1.1f, -stage.DepthMeters * 0.35f, stage.DepthMeters * 0.38f);
            Vector3D stageSpawn = stage.Center
                + (stage.AudienceRight * clampedLateral)
                + (toBackstage * rowOffset);
            float y = RoomStageResolver.SampleStageFloorY(_visualRoomMesh ?? ActiveRoomMesh, stageSpawn.X, stageSpawn.Z, stage.Center.Y);
            return new Vector3D(MathF.Round(stageSpawn.X, 2), MathF.Round(y, 2), MathF.Round(stageSpawn.Z, 2));
        }

        float floorY = (_visualRoomMesh ?? ActiveRoomMesh) is { } mesh && mesh.Bounds.Size.Length() > 1e-3f
            ? mesh.Bounds.Min.Y
            : 0f;

        (Vector3 fwd, Vector3 right, _) = CoordinateSystemConverter.ComputeBasisFromYawPitch(Camera.YawRadians, 0f);
        float depthOffset = 2.6f + ((index / 5) * 1.1f);

        Vector3 spawn = Camera.ListenerPosition + (fwd * depthOffset) + (right * lateralOffset);
        return new Vector3D(MathF.Round(spawn.X, 2), MathF.Round(floorY, 2), MathF.Round(spawn.Z, 2));
    }

    private void UpdateRoomHudLabel()
    {
        if (ActiveRoom is null || ActiveRoomMesh is null)
        {
            return;
        }

        string viewMode = ShowAcousticModel ? "Acoustique" : "Visuel";
        RoomHudLabel = string.Format(
            CultureInfo.InvariantCulture,
            "{0} [{1}] — {2} triangles — {3:F0} m³",
            ActiveRoom.Name,
            viewMode,
            ActiveRoomMesh.TotalTriangleCount,
            ActiveRoom.ApproximateVolumeM3);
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

    private static string FormatTime(double seconds)
    {
        int total = Math.Max(0, (int)Math.Floor(seconds));
        return string.Format(CultureInfo.InvariantCulture, "{0:D2}:{1:D2}", total / 60, total % 60);
    }
}
