namespace Auralizer.UI.Services;

public interface IFilePickerService
{
    Task<string?> PickSofaFileAsync();

    Task<string?> PickGlbFileAsync();

    Task<string?> PickWavFileAsync();

    Task<string?> PickZipFileAsync();

    Task<string?> PickOpenSceneFileAsync();

    Task<string?> PickSaveSceneFileAsync(string suggestedFileName = "scene.auralscene.json");

    Task<string?> PickSaveWavFileAsync(string suggestedFileName = "auralizer_binaural.wav");
}
