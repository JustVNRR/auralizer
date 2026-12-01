namespace Auralizer.UI.Services;

public interface IFilePickerService
{
    Task<string?> PickSofaFileAsync();

    Task<string?> PickGlbFileAsync();

    Task<string?> PickWavFileAsync();
}
