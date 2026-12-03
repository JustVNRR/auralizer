using System.Collections.ObjectModel;
using Auralizer.Application.Ports;
using Auralizer.Application.Services;
using Auralizer.Domain.Acoustics;
using Auralizer.Domain.Entities;
using Auralizer.UI.Services;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace Auralizer.UI.ViewModels;

/// <summary>
/// ViewModel dédié à la gestion, l'inspection métrique et le chargement moteur des salles glTF 2.0 (.glb).
/// </summary>
public sealed partial class RoomsViewModel : ViewModelBase
{
    private readonly RoomService _roomService;
    private readonly IAcousticMaterialRepository _materialRepository;
    private readonly IRoomGeometryLoader _geometryLoader;
    private readonly IAudioEnginePort _audioEngine;
    private readonly IFilePickerService _filePicker;
    private List<Room> _allRooms = [];

    public RoomsViewModel(
        RoomService roomService,
        IAcousticMaterialRepository materialRepository,
        IRoomGeometryLoader geometryLoader,
        IAudioEnginePort audioEngine,
        IFilePickerService filePicker)
    {
        _roomService = roomService ?? throw new ArgumentNullException(nameof(roomService));
        _materialRepository = materialRepository ?? throw new ArgumentNullException(nameof(materialRepository));
        _geometryLoader = geometryLoader ?? throw new ArgumentNullException(nameof(geometryLoader));
        _audioEngine = audioEngine ?? throw new ArgumentNullException(nameof(audioEngine));
        _filePicker = filePicker ?? throw new ArgumentNullException(nameof(filePicker));
    }

    public ObservableCollection<Room> Rooms { get; } = [];

    public ObservableCollection<AcousticMaterial> CatalogMaterials { get; } = [];

    [ObservableProperty]
    public partial string SearchQuery { get; set; } = string.Empty;

    [ObservableProperty]
    public partial Room? SelectedRoom { get; set; }

    [ObservableProperty]
    public partial Room? ActiveRoom { get; private set; }

    [ObservableProperty]
    public partial string EditorName { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string EditorDescription { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string EditorVisualModelPath { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string EditorAcousticModelPath { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string EditorMaterialsCatalogPath { get; set; } = string.Empty;

    [ObservableProperty]
    public partial bool IsEditingExisting { get; private set; }

    public event Action<Room>? ActiveRoomChanged;

    partial void OnSearchQueryChanged(string value) => ApplyFilter();

    partial void OnSelectedRoomChanged(Room? value)
    {
        if (value is null)
        {
            return;
        }

        IsEditingExisting = true;
        EditorName = value.Name;
        EditorDescription = value.Description;
        EditorVisualModelPath = value.VisualModelPath;
        EditorAcousticModelPath = value.AcousticModelPath;
        EditorMaterialsCatalogPath = value.MaterialsCatalogPath ?? string.Empty;
        ClearMessages();
    }

    [RelayCommand]
    public async Task LoadAsync()
    {
        ClearMessages();
        _allRooms = [.. await _roomService.GetAllAsync().ConfigureAwait(true)];
        ApplyFilter();

        IReadOnlyList<AcousticMaterial> materials = await _materialRepository.GetAllAsync().ConfigureAwait(true);
        CatalogMaterials.Clear();
        foreach (AcousticMaterial mat in materials.Take(24))
        {
            CatalogMaterials.Add(mat);
        }

        if (SelectedRoom is not null)
        {
            SelectedRoom = Rooms.FirstOrDefault(r => r.Id == SelectedRoom.Id);
        }

        SelectedRoom ??= Rooms.FirstOrDefault();
    }

    [RelayCommand]
    public void StartNewRoom()
    {
        SelectedRoom = null;
        IsEditingExisting = false;
        EditorName = string.Empty;
        EditorDescription = string.Empty;
        EditorVisualModelPath = string.Empty;
        EditorAcousticModelPath = string.Empty;
        EditorMaterialsCatalogPath = string.Empty;
        ClearMessages();
    }

    [RelayCommand]
    public async Task BrowseVisualGlbAsync()
    {
        string? path = await _filePicker.PickGlbFileAsync().ConfigureAwait(true);
        if (!string.IsNullOrWhiteSpace(path))
        {
            EditorVisualModelPath = path;
            if (string.IsNullOrWhiteSpace(EditorAcousticModelPath))
            {
                EditorAcousticModelPath = path;
            }
            if (string.IsNullOrWhiteSpace(EditorName))
            {
                EditorName = Path.GetFileNameWithoutExtension(path);
            }
        }
    }

    [RelayCommand]
    public async Task BrowseAcousticGlbAsync()
    {
        string? path = await _filePicker.PickGlbFileAsync().ConfigureAwait(true);
        if (!string.IsNullOrWhiteSpace(path))
        {
            EditorAcousticModelPath = path;
        }
    }

    [RelayCommand]
    public async Task SaveRoomAsync()
    {
        ClearMessages();
        try
        {
            Room saved;
            if (IsEditingExisting && SelectedRoom is not null)
            {
                saved = await _roomService.UpdateMetadataAsync(
                    SelectedRoom.Id,
                    EditorName,
                    EditorDescription).ConfigureAwait(true);
                StatusMessage = $"Salle '{saved.Name}' mise à jour.";
            }
            else
            {
                string acousticPath = string.IsNullOrWhiteSpace(EditorAcousticModelPath)
                    ? EditorVisualModelPath
                    : EditorAcousticModelPath;
                string visualPath = string.IsNullOrWhiteSpace(EditorVisualModelPath)
                    ? acousticPath
                    : EditorVisualModelPath;

                saved = await _roomService.ImportFromGlbAsync(
                    EditorName,
                    EditorDescription,
                    visualPath,
                    acousticPath,
                    string.IsNullOrWhiteSpace(EditorMaterialsCatalogPath) ? null : EditorMaterialsCatalogPath)
                    .ConfigureAwait(true);
                StatusMessage = $"Salle '{saved.Name}' importée ({saved.SurfaceCount} surfaces).";
            }

            await LoadAsync().ConfigureAwait(true);
            SelectedRoom = Rooms.FirstOrDefault(r => r.Id == saved.Id);
        }
        catch (Exception ex) when (ex is ArgumentException or FileNotFoundException or InvalidDataException or InvalidOperationException or KeyNotFoundException or IOException)
        {
            ErrorMessage = ex.Message;
        }
    }

    [RelayCommand]
    public async Task DeleteSelectedRoomAsync()
    {
        ClearMessages();
        if (SelectedRoom is null)
        {
            return;
        }

        string name = SelectedRoom.Name;
        await _roomService.DeleteAsync(SelectedRoom.Id).ConfigureAwait(true);
        SelectedRoom = null;
        await LoadAsync().ConfigureAwait(true);
        StatusMessage = $"Salle '{name}' supprimée.";
    }

    [RelayCommand]
    public async Task LoadSelectedRoomIntoEngineAsync()
    {
        ClearMessages();
        if (SelectedRoom is null)
        {
            ErrorMessage = "Sélectionnez une salle avant de la charger.";
            return;
        }

        await LoadRoomIntoEngineAsync(SelectedRoom).ConfigureAwait(true);
    }

    public async Task LoadRoomIntoEngineAsync(Room room)
    {
        ArgumentNullException.ThrowIfNull(room);
        try
        {
            AcousticRoomGeometry geometry = _geometryLoader.LoadRoomGeometry(room.AcousticModelPath);
            IReadOnlyList<AcousticMaterial> materials = await _materialRepository.GetAllAsync().ConfigureAwait(true);
            if (materials.Count == 0 && !string.IsNullOrWhiteSpace(room.MaterialsCatalogPath) &&
                File.Exists(room.MaterialsCatalogPath))
            {
                materials = _geometryLoader.LoadMaterialCatalog(room.MaterialsCatalogPath);
            }

            _audioEngine.SetRoomGeometry(geometry, materials);
            _audioEngine.FlushReverbSimulation();

            ActiveRoom = room;
            ActiveRoomChanged?.Invoke(room);
            StatusMessage = $"Salle '{room.Name}' chargée dans le moteur acoustique.";
        }
        catch (Exception ex) when (ex is FileNotFoundException or InvalidOperationException or IOException)
        {
            ErrorMessage = $"Échec chargement salle : {ex.Message}";
        }
    }

    private void ApplyFilter()
    {
        Rooms.Clear();
        foreach (Room room in _allRooms)
        {
            if (string.IsNullOrWhiteSpace(SearchQuery) ||
                room.Name.Contains(SearchQuery, StringComparison.OrdinalIgnoreCase) ||
                room.Description.Contains(SearchQuery, StringComparison.OrdinalIgnoreCase))
            {
                Rooms.Add(room);
            }
        }
    }
}
