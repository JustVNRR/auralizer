using Auralizer.Domain.ValueObjects;

namespace Auralizer.Domain.Entities;

/// <summary>
/// Matériau acoustique du catalogue caractérisé par ses spectres d'absorption, de diffusion (10 bandes) et de transmission.
/// </summary>
public sealed class AcousticMaterial
{
    private AcousticMaterial()
    {
        Name = string.Empty;
        Absorption = AcousticSpectrum.Uniform(0.1f);
        Scattering = AcousticSpectrum.Uniform(0.1f);
    }

    public AcousticMaterial(
        Guid id,
        int catalogMaterialId,
        string name,
        AcousticSpectrum absorption,
        AcousticSpectrum scattering,
        float transmission = 0.05f,
        string? colorHex = null)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(catalogMaterialId);
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentNullException.ThrowIfNull(absorption);
        ArgumentNullException.ThrowIfNull(scattering);

        Id = id == Guid.Empty ? Guid.NewGuid() : id;
        CatalogMaterialId = catalogMaterialId;
        Name = name.Trim();
        Absorption = absorption;
        Scattering = scattering;
        Transmission = Math.Clamp(transmission, 0f, 1f);
        ColorHex = string.IsNullOrWhiteSpace(colorHex) ? null : colorHex.Trim();
    }

    public Guid Id { get; private set; }

    public int CatalogMaterialId { get; private set; }

    public string Name { get; private set; }

    public AcousticSpectrum Absorption { get; private set; }

    public AcousticSpectrum Scattering { get; private set; }

    public float Transmission { get; private set; }

    public string? ColorHex { get; private set; }

    public void UpdateProperties(
        string name,
        AcousticSpectrum absorption,
        AcousticSpectrum scattering,
        float transmission,
        string? colorHex)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentNullException.ThrowIfNull(absorption);
        ArgumentNullException.ThrowIfNull(scattering);

        Name = name.Trim();
        Absorption = absorption;
        Scattering = scattering;
        Transmission = Math.Clamp(transmission, 0f, 1f);
        ColorHex = string.IsNullOrWhiteSpace(colorHex) ? null : colorHex.Trim();
    }
}
