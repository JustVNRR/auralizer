using Auralizer.Application.Ports;
using Auralizer.Application.Services;
using Auralizer.Tests.UI;
using Auralizer.UI.ViewModels;
using Xunit;

namespace Auralizer.Tests.Performance;

public sealed class DspLoadGuardTests
{
    [Fact]
    public void DspLoadGuardFollowsConsecutiveTickHysteresisAndDegradationCascade()
    {
        DspLoadGuard guard = new();

        // 2 mesures en surcharge ne déclenchent pas encore de bascule (hystérésis = 3 ticks).
        Assert.False(guard.Evaluate(82f, "steamaudio", ReverbMode.Convolution).ShouldDegrade);
        Assert.Equal(1, guard.ConsecutiveOverloadCount);
        Assert.False(guard.Evaluate(84f, "steamaudio", ReverbMode.Convolution).ShouldDegrade);
        Assert.Equal(2, guard.ConsecutiveOverloadCount);

        // Retour sous le seuil remet le compteur à zéro.
        Assert.False(guard.Evaluate(40f, "steamaudio", ReverbMode.Convolution).ShouldDegrade);
        Assert.Equal(0, guard.ConsecutiveOverloadCount);

        // Cascade complète : Convolution -> Hybrid -> Parametric -> fdn_light
        DspDegradationDecision step1 = EvaluateThreeTicks(guard, 85f, "steamaudio", ReverbMode.Convolution);
        Assert.True(step1.ShouldDegrade);
        Assert.Equal("steamaudio", step1.TargetPluginId);
        Assert.Equal(ReverbMode.Hybrid, step1.TargetMode);
        Assert.False(string.IsNullOrWhiteSpace(step1.AlertMessage));

        DspDegradationDecision step2 = EvaluateThreeTicks(guard, 88f, "steamaudio", ReverbMode.Hybrid);
        Assert.True(step2.ShouldDegrade);
        Assert.Equal("steamaudio", step2.TargetPluginId);
        Assert.Equal(ReverbMode.Parametric, step2.TargetMode);

        DspDegradationDecision step3 = EvaluateThreeTicks(guard, 91f, "steamaudio", ReverbMode.Parametric);
        Assert.True(step3.ShouldDegrade);
        Assert.Equal("fdn_light", step3.TargetPluginId);
        Assert.Equal(ReverbMode.Parametric, step3.TargetMode);

        // Déjà sur fdn_light : aucune bascule supplémentaire.
        DspDegradationDecision step4 = EvaluateThreeTicks(guard, 95f, "fdn_light", ReverbMode.Parametric);
        Assert.False(step4.ShouldDegrade);

        // Mode automatique désactivé.
        Assert.False(guard.Evaluate(98f, "steamaudio", ReverbMode.Hybrid, autoDegradeEnabled: false).ShouldDegrade);
    }

    [Fact]
    public void AudioSettingsViewModelAppliesGracefulDegradationOnSustainedLoad()
    {
        using FakeAudioEnginePort engine = new();
        AudioSettingsViewModel vm = new(engine);
        vm.RefreshHardware();
        vm.SelectedReverbPlugin = vm.ReverbPlugins.First(p => p.PluginId == "steamaudio");
        vm.SelectedReverbMode = ReverbMode.Hybrid;
        vm.StartAudio();

        engine.NextEngineStats = new AudioEngineStats(39u, 39u, 4096ul, 88f);

        vm.RefreshTelemetry();
        vm.RefreshTelemetry();
        Assert.Equal(ReverbMode.Hybrid, vm.SelectedReverbMode);
        Assert.Empty(vm.DegradationAlert);

        vm.RefreshTelemetry();
        Assert.Equal("steamaudio", vm.SelectedReverbPlugin.PluginId);
        Assert.Equal(ReverbMode.Parametric, vm.SelectedReverbMode);
        Assert.True(vm.IsDegradedMode);
        Assert.NotEmpty(vm.DegradationAlert);
        Assert.Contains(("steamaudio", ReverbMode.Parametric), engine.SelectedReverbs);

        vm.DismissDegradationAlert();
        Assert.Empty(vm.DegradationAlert);
    }

    private static DspDegradationDecision EvaluateThreeTicks(
        DspLoadGuard guard,
        float loadPercent,
        string pluginId,
        ReverbMode mode)
    {
        _ = guard.Evaluate(loadPercent, pluginId, mode);
        _ = guard.Evaluate(loadPercent, pluginId, mode);
        return guard.Evaluate(loadPercent, pluginId, mode);
    }
}
