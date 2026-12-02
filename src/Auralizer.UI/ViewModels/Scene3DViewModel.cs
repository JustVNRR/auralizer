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
    private AcousticScene _domainScene;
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
    public partial CameraMode CameraMode { get; set; } = CameraMode.FirstPerson;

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

    [ObservableProperty]
    public partial double ConcertPositionSeconds { get; set; }

    [ObservableProperty]
    public partial double ConcertDurationSeconds { get; private set; }

    [ObservableProperty]
    public partial bool IsConcertPlaying { get; private set; }

    [ObservableProperty]
    public partial bool IsExportingWav { get; private set; }

    public string ConcertTimeLabel =>
        $"{FormatTime(ConcertPositionSeconds)} / {FormatTime(ConcertDurationSeconds)}";

    public event Action? ViewportInvalidated;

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

        string? previousWork = SelectedPreset?.WorkGroup;
        AvailablePresets.Clear();
        foreach (OrchestraWorkPreset preset in OrchestraPresetService.GetAvailablePresets(_allCatalogSources))
        {
            AvailablePresets.Add(preset);
        }

        SelectedPreset = previousWork is not null
            ? AvailablePresets.FirstOrDefault(p => string.Equals(p.WorkGroup, previousWork, StringComparison.OrdinalIgnoreCase))
            : AvailablePresets.FirstOrDefault();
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
            _suppressQuickRoomLoad = true;
            try
            {
                QuickSelectedRoom = room;
            }
            finally
            {
                _suppressQuickRoomLoad = false;
            }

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

    public int LoadOrchestraPreset(string workGroup)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(workGroup);
        ClearMessages();

        BoundingBox3D bounds = ActiveRoomMesh?.Bounds ?? ActiveRoom?.Bounds ?? BoundingBox3D.Empty;
        Transform3D listener = Camera.GetListenerTransform();
        IReadOnlyList<OrchestraDeskPlacement> layout = OrchestraPresetService.BuildOrchestraLayout(
            workGroup,
            _allCatalogSources,
            bounds,
            listener.Position,
            listener.Forward);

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
        RecalculateConcertDuration();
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
        IsConcertPlaying = true;
        foreach (SceneSourceItemViewModel item in PlacedSources)
        {
            item.SetPlaybackWithoutNotify(isPlaying: true, item.IsMuted, item.IsSolo);
            _domainScene.SetSourcePlayback(item.PlacementId, true, item.IsMuted, item.IsSolo);
        }

        StatusMessage = $"Lecture Concert démarrée ({PlacedSources.Count} piste(s)).";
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

        StatusMessage = "Concert en pause.";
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

        StatusMessage = "Concert arrêté.";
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

        SceneSourceItemViewModel item = new(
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
            OnItemPositionChanged,
            OnItemGainChanged,
            OnItemPlaybackChanged);

        item.SetPlaybackWithoutNotify(isPlaying, isMuted, isSolo);
        item.GainDb = gainDb;
        item.LoopPlayback = loopPlayback;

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

        PlacedSources.Add(item);
        return item;
    }

    private void RestoreListenerFromSnapshot(SceneListenerSnapshot snapshot)
    {
        Transform3D transform = snapshot.ToTransform3D();
        Camera.ListenerPosition = new Vector3(transform.Position.X, transform.Position.Y, transform.Position.Z);
        Vector3D fwd = transform.Forward;
        Camera.YawRadians = MathF.Atan2(-fwd.X, -fwd.Z);
        Camera.PitchRadians = Math.Clamp(MathF.Asin(Math.Clamp(fwd.Y, -0.99f, 0.99f)), CameraController.MinPitchRadians, CameraController.MaxPitchRadians);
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

    private static string FormatTime(double seconds)
    {
        int total = Math.Max(0, (int)Math.Floor(seconds));
        return string.Format(CultureInfo.InvariantCulture, "{0:D2}:{1:D2}", total / 60, total % 60);
    }
}
