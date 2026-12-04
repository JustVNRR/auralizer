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
/// ViewModel du catalogue des sources audio anéchoïques (pré-écoute, filtrage par œuvre et import WAV).
/// </summary>
public sealed partial class SourcesViewModel : ViewModelBase
{
    private const uint PreviewVoiceId = 9991u;
    private const string AllFilterValue = "Toutes";

    private readonly AudioSourceService _sourceService;
    private readonly IAudioEnginePort _audioEngine;
    private readonly IFilePickerService _filePicker;
    private readonly IConcertArchiveImporter? _archiveImporter;
    private readonly string _anechoicsRootPath;
    private List<AudioSource> _allSources = [];

    public SourcesViewModel(
        AudioSourceService sourceService,
        IAudioEnginePort audioEngine,
        IFilePickerService filePicker,
        IConcertArchiveImporter? archiveImporter = null,
        string? anechoicsRootPath = null)
    {
        _sourceService = sourceService ?? throw new ArgumentNullException(nameof(sourceService));
        _audioEngine = audioEngine ?? throw new ArgumentNullException(nameof(audioEngine));
        _filePicker = filePicker ?? throw new ArgumentNullException(nameof(filePicker));
        _archiveImporter = archiveImporter;
        _anechoicsRootPath = !string.IsNullOrWhiteSpace(anechoicsRootPath)
            ? anechoicsRootPath
            : Path.Combine(AppContext.BaseDirectory, "data", "anechoics");
    }

    public ObservableCollection<AudioSource> Sources { get; } = [];

    public ObservableCollection<string> AvailableWorkGroups { get; } = [AllFilterValue];

    public ObservableCollection<string> AvailableCategories { get; } = [AllFilterValue];

    [ObservableProperty]
    public partial string SearchQuery { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string SelectedWorkGroup { get; set; } = AllFilterValue;

    [ObservableProperty]
    public partial string SelectedCategory { get; set; } = AllFilterValue;

    [ObservableProperty]
    public partial AudioSource? SelectedSource { get; set; }

    [ObservableProperty]
    public partial string EditorName { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string EditorWavPath { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string EditorVisualModelPath { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string EditorCategory { get; set; } = "General";

    [ObservableProperty]
    public partial string EditorWorkGroup { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string EditorInstrumentType { get; set; } = string.Empty;

    [ObservableProperty]
    public partial bool IsEditingExisting { get; private set; }

    [ObservableProperty]
    public partial bool IsPreviewing { get; private set; }

    [ObservableProperty]
    public partial bool IsImportingArchive { get; private set; }

    public bool CanImportArchive => !IsImportingArchive;

    partial void OnIsImportingArchiveChanged(bool value) =>
        OnPropertyChanged(nameof(CanImportArchive));

    public Func<Transform3D>? ListenerTransformProvider { get; set; }

    partial void OnSearchQueryChanged(string value) => ApplyFilters();

    partial void OnSelectedWorkGroupChanged(string value) => ApplyFilters();

    partial void OnSelectedCategoryChanged(string value) => ApplyFilters();

    partial void OnSelectedSourceChanged(AudioSource? value)
    {
        if (value is null)
        {
            return;
        }

        IsEditingExisting = true;
        EditorName = value.Name;
        EditorWavPath = value.AudioFilePath;
        EditorVisualModelPath = value.VisualModelPath ?? string.Empty;
        EditorCategory = value.Category;
        EditorWorkGroup = value.WorkGroup ?? string.Empty;
        EditorInstrumentType = value.InstrumentType ?? string.Empty;
        ClearMessages();
    }

    [RelayCommand]
    public async Task LoadAsync()
    {
        ClearMessages();
        _allSources = [.. await _sourceService.GetAllAsync().ConfigureAwait(true)];

        string previousWork = SelectedWorkGroup;
        string previousCategory = SelectedCategory;

        AvailableWorkGroups.Clear();
        AvailableWorkGroups.Add(AllFilterValue);
        foreach (string wg in _allSources
                     .Select(s => s.WorkGroup)
                     .Where(w => !string.IsNullOrWhiteSpace(w))
                     .Select(w => w!)
                     .Distinct(StringComparer.OrdinalIgnoreCase)
                     .Order(StringComparer.OrdinalIgnoreCase))
        {
            AvailableWorkGroups.Add(wg);
        }

        AvailableCategories.Clear();
        AvailableCategories.Add(AllFilterValue);
        foreach (string cat in _allSources
                     .Select(s => s.Category)
                     .Where(c => !string.IsNullOrWhiteSpace(c))
                     .Distinct(StringComparer.OrdinalIgnoreCase)
                     .Order(StringComparer.OrdinalIgnoreCase))
        {
            AvailableCategories.Add(cat);
        }

        SelectedWorkGroup = AvailableWorkGroups.Contains(previousWork) ? previousWork : AllFilterValue;
        SelectedCategory = AvailableCategories.Contains(previousCategory) ? previousCategory : AllFilterValue;

        ApplyFilters();

        if (SelectedSource is not null)
        {
            SelectedSource = Sources.FirstOrDefault(s => s.Id == SelectedSource.Id);
        }

        SelectedSource ??= Sources.FirstOrDefault();
    }

    [RelayCommand]
    public void StartNewSource()
    {
        SelectedSource = null;
        IsEditingExisting = false;
        EditorName = string.Empty;
        EditorWavPath = string.Empty;
        EditorVisualModelPath = string.Empty;
        EditorCategory = "General";
        EditorWorkGroup = string.Empty;
        EditorInstrumentType = string.Empty;
        ClearMessages();
    }

    [RelayCommand]
    public async Task BrowseWavAsync()
    {
        string? path = await _filePicker.PickWavFileAsync().ConfigureAwait(true);
        if (!string.IsNullOrWhiteSpace(path))
        {
            EditorWavPath = path;
            if (string.IsNullOrWhiteSpace(EditorName))
            {
                EditorName = Path.GetFileNameWithoutExtension(path);
            }
        }
    }

    [RelayCommand]
    public async Task ImportConcertZipAsync()
    {
        ClearMessages();
        if (_archiveImporter is null)
        {
            ErrorMessage = "Importateur d'archives de concert indisponible.";
            return;
        }

        string? zipPath = await _filePicker.PickZipFileAsync().ConfigureAwait(true);
        if (string.IsNullOrWhiteSpace(zipPath))
        {
            return;
        }

        IsImportingArchive = true;
        StatusMessage = $"Extraction et indexation de '{Path.GetFileName(zipPath)}'...";
        try
        {
            int added = await Task.Run(() => _archiveImporter.ImportZipAsync(zipPath, _anechoicsRootPath))
                .ConfigureAwait(true);
            await LoadAsync().ConfigureAwait(true);
            StatusMessage = added > 0
                ? $"{added} piste(s) anéchoïque(s) importée(s) depuis '{Path.GetFileName(zipPath)}'."
                : $"Aucune nouvelle piste ajoutée depuis '{Path.GetFileName(zipPath)}' (déjà indexées ou archive sans .wav).";
        }
        catch (Exception ex) when (ex is ArgumentException or FileNotFoundException or InvalidDataException or InvalidOperationException or IOException)
        {
            ErrorMessage = $"Échec import archive : {ex.Message}";
        }
        finally
        {
            IsImportingArchive = false;
        }
    }

    [RelayCommand]
    public async Task BrowseVisualGlbAsync()
    {
        string? path = await _filePicker.PickGlbFileAsync().ConfigureAwait(true);
        if (!string.IsNullOrWhiteSpace(path))
        {
            EditorVisualModelPath = path;
        }
    }

    [RelayCommand]
    public async Task SaveSourceAsync()
    {
        ClearMessages();
        try
        {
            AudioSource saved;
            if (IsEditingExisting && SelectedSource is not null)
            {
                saved = await _sourceService.UpdateDetailsAsync(
                    SelectedSource.Id,
                    EditorName,
                    EditorVisualModelPath,
                    EditorCategory,
                    EditorWorkGroup,
                    EditorInstrumentType).ConfigureAwait(true);
                StatusMessage = $"Source '{saved.Name}' mise à jour.";
            }
            else
            {
                saved = await _sourceService.ImportWavAsync(
                    EditorName,
                    EditorWavPath,
                    EditorVisualModelPath,
                    EditorCategory,
                    EditorWorkGroup,
                    EditorInstrumentType).ConfigureAwait(true);
                StatusMessage = $"Source '{saved.Name}' importée ({saved.Format.SampleRate} Hz).";
            }

            await LoadAsync().ConfigureAwait(true);
            SelectedSource = Sources.FirstOrDefault(s => s.Id == saved.Id);
        }
        catch (Exception ex) when (ex is ArgumentException or FileNotFoundException or InvalidDataException or InvalidOperationException or KeyNotFoundException or IOException)
        {
            ErrorMessage = ex.Message;
        }
    }

    [RelayCommand]
    public async Task DeleteSelectedSourceAsync()
    {
        ClearMessages();
        if (SelectedSource is null)
        {
            return;
        }

        string name = SelectedSource.Name;
        await _sourceService.DeleteAsync(SelectedSource.Id).ConfigureAwait(true);
        SelectedSource = null;
        await LoadAsync().ConfigureAwait(true);
        StatusMessage = $"Source '{name}' supprimée.";
    }

    [RelayCommand]
    public void PreviewSelectedSource()
    {
        ClearMessages();
        if (SelectedSource is null)
        {
            ErrorMessage = "Sélectionnez une source à pré-écouter.";
            return;
        }

        try
        {
            Transform3D listener = (ListenerTransformProvider?.Invoke() ?? Transform3D.DefaultListener).Normalized();
            Vector3D previewPos = listener.Position + (listener.Forward * 2.0f);
            _audioEngine.AddSourceFromWav(
                PreviewVoiceId,
                SelectedSource.AudioFilePath,
                previewPos);
            _audioEngine.SetSourcePlayback(
                PreviewVoiceId,
                isPlaying: true,
                isMuted: false,
                isSolo: false,
                loopPlayback: false);
            IsPreviewing = true;
            StatusMessage = $"Pré-écoute : {SelectedSource.Name}";
        }
        catch (Exception ex) when (ex is InvalidOperationException or FileNotFoundException or IOException)
        {
            ErrorMessage = ex.Message;
        }
    }

    [RelayCommand]
    public void StopPreview()
    {
        ClearMessages();
        try
        {
            _audioEngine.RemoveSource(PreviewVoiceId);
            IsPreviewing = false;
            StatusMessage = "Pré-écoute arrêtée.";
        }
        catch (InvalidOperationException ex)
        {
            ErrorMessage = ex.Message;
        }
    }

    private void ApplyFilters()
    {
        Sources.Clear();
        foreach (AudioSource source in _allSources)
        {
            if (!string.IsNullOrWhiteSpace(SelectedWorkGroup) &&
                !string.Equals(SelectedWorkGroup, AllFilterValue, StringComparison.OrdinalIgnoreCase) &&
                !string.Equals(source.WorkGroup, SelectedWorkGroup, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            if (!string.IsNullOrWhiteSpace(SelectedCategory) &&
                !string.Equals(SelectedCategory, AllFilterValue, StringComparison.OrdinalIgnoreCase) &&
                !string.Equals(source.Category, SelectedCategory, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            if (!string.IsNullOrWhiteSpace(SearchQuery) &&
                !source.Name.Contains(SearchQuery, StringComparison.OrdinalIgnoreCase) &&
                !(source.InstrumentType?.Contains(SearchQuery, StringComparison.OrdinalIgnoreCase) ?? false))
            {
                continue;
            }

            Sources.Add(source);
        }
    }
}
