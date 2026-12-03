using Auralizer.Application.Ports;
using Auralizer.UI.ViewModels;
using Xunit;

namespace Auralizer.Tests.UI;

public sealed class AudioSettingsViewModelTests
{
    [Fact]
    public void AudioSettingsViewModelManagesDevicesReverbPluginsAndTelemetry()
    {
        using FakeAudioEnginePort engine = new();
        AudioSettingsViewModel vm = new(engine);

        vm.RefreshHardware();

        Assert.Equal(2, vm.OutputDevices.Count);
        Assert.Equal(2, vm.ReverbPlugins.Count);
        Assert.Equal("steamaudio", vm.SelectedReverbPlugin?.PluginId);
        Assert.Contains(ReverbMode.Hybrid, vm.AvailableReverbModes);

        vm.StartAudio();
        Assert.True(vm.IsAudioRunning);
        Assert.True(engine.IsAudioStarted);

        AudioDeviceDescriptor secondaryDevice = vm.OutputDevices[1];
        vm.SelectedOutputDevice = secondaryDevice;
        Assert.True(vm.IsAudioRunning);
        Assert.Contains(secondaryDevice.Name, vm.StatusMessage, StringComparison.Ordinal);

        vm.SelectedReverbPlugin = vm.ReverbPlugins.Single(p => p.PluginId == "fdn_light");
        Assert.Equal([ReverbMode.Parametric], vm.AvailableReverbModes);
        Assert.Equal(ReverbMode.Parametric, vm.SelectedReverbMode);

        vm.ReverbWetMix = 0.55f;
        vm.ApplyReverbSettings();
        Assert.Contains(("fdn_light", ReverbMode.Parametric), engine.SelectedReverbs);
        Assert.Equal(0.55f, engine.LastWetMix, precision: 3);
        Assert.Equal(18.2f, vm.DspLoadPercent, precision: 2);
        Assert.Equal(1.45f, vm.EstimatedRt60Mid, precision: 2);

        vm.StopAudio();
        Assert.False(vm.IsAudioRunning);
    }
}
