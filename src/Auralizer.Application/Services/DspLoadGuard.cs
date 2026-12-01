using Auralizer.Application.Ports;

namespace Auralizer.Application.Services;

public sealed record DspDegradationDecision(
    bool ShouldDegrade,
    string? TargetPluginId,
    ReverbMode? TargetMode,
    string? AlertMessage);

/// <summary>
/// Surveille la charge DSP temps réel et déclenche une dégradation gracieuse par paliers en cas de surcharge soutenue.
/// </summary>
public sealed class DspLoadGuard
{
    public const float DefaultOverloadThresholdPercent = 75f;
    public const int DefaultConsecutiveOverloadTicks = 3;

    private readonly float _overloadThresholdPercent;
    private readonly int _requiredConsecutiveTicks;
    private int _consecutiveOverloadCount;

    public DspLoadGuard(
        float overloadThresholdPercent = DefaultOverloadThresholdPercent,
        int requiredConsecutiveTicks = DefaultConsecutiveOverloadTicks)
    {
        if (overloadThresholdPercent is <= 10f or > 100f)
        {
            throw new ArgumentOutOfRangeException(nameof(overloadThresholdPercent));
        }

        ArgumentOutOfRangeException.ThrowIfLessThan(requiredConsecutiveTicks, 1);

        _overloadThresholdPercent = overloadThresholdPercent;
        _requiredConsecutiveTicks = requiredConsecutiveTicks;
    }

    public int ConsecutiveOverloadCount => _consecutiveOverloadCount;

    public void Reset() => _consecutiveOverloadCount = 0;

    public DspDegradationDecision Evaluate(
        float dspLoadPercent,
        string currentPluginId,
        ReverbMode currentMode,
        bool autoDegradeEnabled = true)
    {
        if (!autoDegradeEnabled || !float.IsFinite(dspLoadPercent))
        {
            _consecutiveOverloadCount = 0;
            return new DspDegradationDecision(false, null, null, null);
        }

        if (dspLoadPercent < _overloadThresholdPercent)
        {
            _consecutiveOverloadCount = 0;
            return new DspDegradationDecision(false, null, null, null);
        }

        _consecutiveOverloadCount++;
        if (_consecutiveOverloadCount < _requiredConsecutiveTicks)
        {
            return new DspDegradationDecision(false, null, null, null);
        }

        _consecutiveOverloadCount = 0;
        string normalizedPlugin = currentPluginId?.Trim() ?? string.Empty;

        if (string.Equals(normalizedPlugin, "steamaudio", StringComparison.OrdinalIgnoreCase))
        {
            return currentMode switch
            {
                ReverbMode.Convolution => new DspDegradationDecision(
                    true,
                    "steamaudio",
                    ReverbMode.Hybrid,
                    $"Surcharge DSP ({dspLoadPercent:F0} %) : bascule automatique Convolution → Hybrid."),
                ReverbMode.Hybrid => new DspDegradationDecision(
                    true,
                    "steamaudio",
                    ReverbMode.Parametric,
                    $"Surcharge DSP ({dspLoadPercent:F0} %) : bascule automatique Hybrid → Parametric."),
                _ => new DspDegradationDecision(
                    true,
                    "fdn_light",
                    ReverbMode.Parametric,
                    $"Surcharge DSP ({dspLoadPercent:F0} %) : bascule automatique vers le fallback CPU léger FDN Light."),
            };
        }

        return new DspDegradationDecision(false, null, null, null);
    }
}
