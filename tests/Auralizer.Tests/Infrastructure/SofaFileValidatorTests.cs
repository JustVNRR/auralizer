using System.Text;
using Auralizer.Application.Ports;
using Auralizer.Infrastructure.Assets;
using Xunit;

namespace Auralizer.Tests.Infrastructure;

public sealed class SofaFileValidatorTests : IDisposable
{
    private readonly string _tempDir = Path.Combine(Path.GetTempPath(), $"auralizer_sofa_{Guid.NewGuid():N}");

    public SofaFileValidatorTests()
    {
        Directory.CreateDirectory(_tempDir);
    }

    [Fact]
    public void ValidateAcceptsValidHdf5SofaContainer()
    {
        string file = Path.Combine(_tempDir, "valid.sofa");
        byte[] content = new byte[256];
        byte[] magic = [0x89, 0x48, 0x44, 0x46, 0x0D, 0x0A, 0x1A, 0x0A];
        magic.CopyTo(content, 0);
        Encoding.ASCII.GetBytes("SOFAConventions=SimpleFreeFieldHRIR;Data.IR").CopyTo(content, 32);
        File.WriteAllBytes(file, content);

        SofaFileValidator validator = new();
        SofaValidationResult result = validator.Validate(file);

        Assert.True(result.IsValid);
        Assert.Equal("SimpleFreeFieldHRIR", result.DetectedConvention);
    }

    [Fact]
    public void ValidateRejectsInvalidSignatureOrExtension()
    {
        string badSig = Path.Combine(_tempDir, "bad.sofa");
        File.WriteAllBytes(badSig, new byte[128]);

        string badExt = Path.Combine(_tempDir, "bad.wav");
        File.WriteAllBytes(badExt, new byte[128]);

        SofaFileValidator validator = new();

        Assert.False(validator.Validate(badSig).IsValid);
        Assert.False(validator.Validate(badExt).IsValid);
        Assert.False(validator.Validate(Path.Combine(_tempDir, "missing.sofa")).IsValid);
    }

    public void Dispose()
    {
        if (Directory.Exists(_tempDir))
        {
            Directory.Delete(_tempDir, recursive: true);
        }
    }
}
