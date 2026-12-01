using Auralizer.Domain.ValueObjects;
using Xunit;

namespace Auralizer.Tests.Domain;

public sealed class AcousticSpectrumTests
{
    [Fact]
    public void FromValuesClampsValuesOutsideUnitInterval()
    {
        float[] input = [-0.5f, 0.1f, 0.2f, 0.3f, 0.4f, 0.5f, 0.6f, 0.7f, 1.8f, float.NaN];
        AcousticSpectrum spectrum = AcousticSpectrum.FromValues(input);

        Assert.Equal(0f, spectrum[0]);
        Assert.Equal(1f, spectrum[8]);
        Assert.Equal(0f, spectrum[9]);
    }

    [Fact]
    public void ToThreeBandAbsorptionComputesLowMidHighAverages()
    {
        // Indices 1..4 = 0.2 (Low), 5..7 = 0.5 (Mid), 8 = 0.8 (High), 9 = 0
        float[] input = [0f, 0.2f, 0.2f, 0.2f, 0.2f, 0.5f, 0.5f, 0.5f, 0.8f, 0f];
        AcousticSpectrum spectrum = AcousticSpectrum.FromValues(input);

        (float low, float mid, float high) = spectrum.ToThreeBandAbsorption();

        Assert.Equal(0.2f, low, precision: 5);
        Assert.Equal(0.5f, mid, precision: 5);
        Assert.Equal(0.8f, high, precision: 5);
    }

    [Fact]
    public void SerializationRoundTripPreservesValues()
    {
        AcousticSpectrum original = AcousticSpectrum.FromValues([0f, 0.09f, 0.12f, 0.15f, 0.21f, 0.26f, 0.23f, 0.37f, 0.45f, 0f]);
        AcousticSpectrum roundTrip = AcousticSpectrum.FromSerializedString(original.ToSerializedString());

        Assert.Equal(original, roundTrip);
    }
}
