using System.Globalization;

namespace Auralizer.Domain.ValueObjects;

/// <summary>
/// Spectre acoustique sur 10 bandes d'octaves (31.5 Hz à 16 kHz), borné dans [0, 1].
/// </summary>
public sealed class AcousticSpectrum : IEquatable<AcousticSpectrum>
{
    public const int BandCount = 10;

    public static readonly IReadOnlyList<int> NominalFrequenciesHz =
        [31, 63, 125, 250, 500, 1000, 2000, 4000, 8000, 16000];

    private readonly float[] _bands;

    private AcousticSpectrum(float[] bands)
    {
        _bands = bands;
    }

    public IReadOnlyList<float> Bands => _bands;

    public float this[int index] => _bands[index];

    public static AcousticSpectrum Uniform(float value)
    {
        float clamped = Math.Clamp(value, 0f, 1f);
        float[] bands = new float[BandCount];
        Array.Fill(bands, clamped);
        return new AcousticSpectrum(bands);
    }

    public static AcousticSpectrum FromValues(ReadOnlySpan<float> values)
    {
        if (values.Length < BandCount)
        {
            throw new ArgumentException(
                string.Format(
                    CultureInfo.InvariantCulture,
                    "Un spectre acoustique requiert {0} bandes.",
                    BandCount),
                nameof(values));
        }

        float[] bands = new float[BandCount];
        for (int i = 0; i < BandCount; i++)
        {
            float v = values[i];
            bands[i] = float.IsFinite(v) ? Math.Clamp(v, 0f, 1f) : 0f;
        }

        return new AcousticSpectrum(bands);
    }

    public (float Low, float Mid, float High) ToThreeBandAbsorption()
    {
        // Bandes actives standard : indices 1..8 (63 Hz à 8 kHz), indices 0 et 9 parfois à 0.
        float low = (_bands[1] + _bands[2] + _bands[3] + _bands[4]) / 4f;
        float mid = (_bands[5] + _bands[6] + _bands[7]) / 3f;
        float high = _bands[9] > 0f ? (_bands[8] + _bands[9]) / 2f : _bands[8];
        return (low, mid, high);
    }

    public float AverageActiveBands()
    {
        float sum = 0f;
        for (int i = 1; i <= 8; i++)
        {
            sum += _bands[i];
        }

        return sum / 8f;
    }

    public string ToSerializedString()
        => string.Join(';', _bands.Select(b => b.ToString("R", CultureInfo.InvariantCulture)));

    public static AcousticSpectrum FromSerializedString(string serialized)
    {
        if (string.IsNullOrWhiteSpace(serialized))
        {
            return Uniform(0f);
        }

        string[] parts = serialized.Split(';', StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length < BandCount)
        {
            return Uniform(0f);
        }

        float[] values = new float[BandCount];
        for (int i = 0; i < BandCount; i++)
        {
            if (float.TryParse(parts[i], NumberStyles.Float, CultureInfo.InvariantCulture, out float parsed))
            {
                values[i] = parsed;
            }
        }

        return FromValues(values);
    }

    public bool Equals(AcousticSpectrum? other)
    {
        if (other is null)
        {
            return false;
        }

        for (int i = 0; i < BandCount; i++)
        {
            if (MathF.Abs(_bands[i] - other._bands[i]) > 1e-6f)
            {
                return false;
            }
        }

        return true;
    }

    public override bool Equals(object? obj) => Equals(obj as AcousticSpectrum);

    public override int GetHashCode()
    {
        HashCode hash = new();
        for (int i = 0; i < BandCount; i++)
        {
            hash.Add(_bands[i]);
        }

        return hash.ToHashCode();
    }
}
