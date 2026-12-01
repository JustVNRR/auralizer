namespace Auralizer.Application.Ports;

public sealed record SofaValidationResult(
    bool IsValid,
    string? ErrorMessage,
    long FileSizeBytes,
    string? DetectedConvention);

public interface ISofaValidator
{
    SofaValidationResult Validate(string sofaFilePath);
}
