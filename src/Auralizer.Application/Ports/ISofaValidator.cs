namespace Auralizer.Application.Ports;

public sealed record SofaValidationResult(
    bool IsValid,
    string? ErrorMessage,
    long FileSizeBytes,
    string? DetectedConvention);

/// <summary>
/// Port de validation structurelle des fichiers HRTF au format SOFA (HDF5 / convention AES69).
/// </summary>
public interface ISofaValidator
{
    SofaValidationResult Validate(string sofaFilePath);
}
