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
}
