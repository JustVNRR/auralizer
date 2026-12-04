using Avalonia.Controls;
using Avalonia.Platform.Storage;

namespace Auralizer.UI.Services;

public sealed class AvaloniaFilePickerService(Func<TopLevel?> topLevelProvider) : IFilePickerService
{
    private readonly Func<TopLevel?> _topLevelProvider =
        topLevelProvider ?? throw new ArgumentNullException(nameof(topLevelProvider));

    public Task<string?> PickSofaFileAsync()
        => PickSingleFileAsync("Sélectionner un fichier HRTF (.sofa)", "SOFA HRTF", ["*.sofa"]);

    public Task<string?> PickGlbFileAsync()
        => PickSingleFileAsync("Sélectionner un modèle 3D / salle (.glb)", "Modèle glTF binaire", ["*.glb"]);

    public Task<string?> PickWavFileAsync()
        => PickSingleFileAsync("Sélectionner une source anéchoïque (.wav)", "Audio WAV", ["*.wav"]);

    public Task<string?> PickZipFileAsync()
        => PickSingleFileAsync("Sélectionner une archive de concert (.zip)", "Archive ZIP", ["*.zip"]);

    public Task<string?> PickOpenSceneFileAsync()
        => PickSingleFileAsync("Ouvrir une scène Auralizer (.auralscene.json)", "Scène Auralizer", ["*.auralscene.json", "*.json"]);

    public Task<string?> PickSaveSceneFileAsync(string suggestedFileName = "scene.auralscene.json")
        => SaveSingleFileAsync("Enregistrer la scène Auralizer", "Scène Auralizer", ["*.auralscene.json"], ".auralscene.json", suggestedFileName);

    public Task<string?> PickSaveWavFileAsync(string suggestedFileName = "auralizer_binaural.wav")
        => SaveSingleFileAsync("Exporter l'écoute binaurale (.wav)", "Audio WAV Stéréo", ["*.wav"], ".wav", suggestedFileName);

    private async Task<string?> PickSingleFileAsync(string title, string filterName, IReadOnlyList<string> patterns)
    {
        TopLevel? topLevel = _topLevelProvider();
        if (topLevel?.StorageProvider is not { CanOpen: true } storage)
        {
            return null;
        }

        IReadOnlyList<IStorageFile> files = await storage.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = title,
            AllowMultiple = false,
            FileTypeFilter =
            [
                new FilePickerFileType(filterName) { Patterns = patterns },
            ],
        }).ConfigureAwait(true);

        return files.Count > 0 ? files[0].TryGetLocalPath() : null;
    }

    private async Task<string?> SaveSingleFileAsync(
        string title,
        string filterName,
        IReadOnlyList<string> patterns,
        string defaultExtension,
        string suggestedFileName)
    {
        TopLevel? topLevel = _topLevelProvider();
        if (topLevel?.StorageProvider is not { CanSave: true } storage)
        {
            return null;
        }

        IStorageFile? file = await storage.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = title,
            DefaultExtension = defaultExtension,
            SuggestedFileName = suggestedFileName,
            FileTypeChoices =
            [
                new FilePickerFileType(filterName) { Patterns = patterns },
            ],
        }).ConfigureAwait(true);

        return file?.TryGetLocalPath();
    }
}
