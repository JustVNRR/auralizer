using System.Collections.ObjectModel;
using Auralizer.Application.Ports;
using Auralizer.Application.Services;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace Auralizer.UI.ViewModels;

public sealed record QuickReverbOption(string PluginId, ReverbMode Mode, string Label);

/// <summary>
/// ViewModel pilotant les périphériques WASAPI, le plugin/mode de réverbération actif, la télémétrie CPU et la garde <see cref="DspLoadGuard"/>.
/// </summary>
public sealed partial class AudioSettingsViewModel : ViewModelBase
{
    private readonly IAudioEnginePort _audioEngine;
    private readonly DspLoadGuard _dspLoadGuard = new();
    private bool _suppressQuickReverbSync;
    private bool _suppressDeviceSync;

    public AudioSettingsViewModel(IAudioEnginePort audioEngine)
    {
        _audioEngine = audioEngine ?? throw new ArgumentNullException(nameof(audioEngine));
    }

    public ObservableCollection<AudioDeviceDescriptor> OutputDevices { get; } = [];

    public ObservableCollection<ReverbPluginDescriptor> ReverbPlugins { get; } = [];

    public ObservableCollection<ReverbMode> AvailableReverbModes { get; } = [];

    public ObservableCollection<QuickReverbOption> QuickReverbOptions { get; } = [];

    [ObservableProperty]
    public partial AudioDeviceDescriptor? SelectedOutputDevice { get; set; }

    public string OutputDeviceToolTip => SelectedOutputDevice is { } dev
        ? $"Sortie audio WASAPI : {dev.Name}"
        : "Périphérique de sortie audio WASAPI";

    [ObservableProperty]
    public partial ReverbPluginDescriptor? SelectedReverbPlugin { get; set; }

    [ObservableProperty]
    public partial ReverbMode SelectedReverbMode { get; set; } = ReverbMode.Hybrid;

    [ObservableProperty]
    public partial QuickReverbOption? SelectedQuickReverbOption { get; set; }

    [ObservableProperty]
    public partial bool IsReverbEnabled { get; set; } = true;

    public string ReverbToggleLabel => IsReverbEnabled ? "Réverb ON" : "Réverb OFF";

    [ObservableProperty]
    public partial float ReverbWetMix { get; set; } = 0.50f;

    [ObservableProperty]
    public partial bool IsAudioRunning { get; private set; }

    public bool IsAudioStopped => !IsAudioRunning;

    public string AudioEngineToggleToolTip => IsAudioRunning
        ? "Moteur WASAPI actif — cliquer pour arrêter la sortie audio (libère le périphérique et le CPU)"
        : "Sortie audio arrêtée — cliquer pour démarrer le moteur WASAPI";

    partial void OnIsAudioRunningChanged(bool value)
    {
        OnPropertyChanged(nameof(IsAudioStopped));
        OnPropertyChanged(nameof(AudioEngineToggleToolTip));
    }

    [ObservableProperty]
    public partial float DspLoadPercent { get; private set; }

    [ObservableProperty]
    public partial float ReverbCpuPercent { get; private set; }

    [ObservableProperty]
    public partial uint ActiveRays { get; private set; }

    [ObservableProperty]
    public partial float EstimatedRt60Mid { get; private set; }

    [ObservableProperty]
    public partial bool IsDegradedMode { get; private set; }

    [ObservableProperty]
    public partial uint ActiveVoices { get; private set; }

    [ObservableProperty]
    public partial uint PlayingVoices { get; private set; }

    [ObservableProperty]
    public partial bool AutoDegradeEnabled { get; set; } = true;

    public string ReverbToggleToolTip => IsReverbEnabled
        ? "Réverbération active — cliquer pour désactiver"
        : "Réverbération désactivée — cliquer pour activer";

    public string AutoDegradeToolTip => AutoDegradeEnabled
        ? "Dégradation gracieuse automatique active (> 75 % DSP) — cliquer pour désactiver"
        : "Dégradation gracieuse automatique désactivée — cliquer pour activer";

    partial void OnAutoDegradeEnabledChanged(bool value) =>
        OnPropertyChanged(nameof(AutoDegradeToolTip));

    [ObservableProperty]
    public partial string DegradationAlert { get; private set; } = string.Empty;

    [RelayCommand]
    public void DismissDegradationAlert() => DegradationAlert = string.Empty;

    public uint SampleRate { get; } = 48000;

    public uint FrameSize { get; } = 512;

    public double BufferLatencyMs => (double)FrameSize / SampleRate * 1000.0;

    partial void OnSelectedOutputDeviceChanged(AudioDeviceDescriptor? value)
    {
        OnPropertyChanged(nameof(OutputDeviceToolTip));
        if (_suppressDeviceSync || !IsAudioRunning || value is null)
        {
            return;
        }

        try
        {
            _audioEngine.StopAudio();
            StartAudio();
        }
        catch (InvalidOperationException ex)
        {
            ErrorMessage = ex.Message;
        }
    }

    partial void OnSelectedReverbPluginChanged(ReverbPluginDescriptor? value)
    {
        AvailableReverbModes.Clear();
        if (value is null)
        {
            return;
        }

        if ((value.SupportedModesMask & 1u) != 0u)
        {
            AvailableReverbModes.Add(ReverbMode.Parametric);
        }
        if ((value.SupportedModesMask & 2u) != 0u)
        {
            AvailableReverbModes.Add(ReverbMode.Hybrid);
        }
        if ((value.SupportedModesMask & 4u) != 0u)
        {
            AvailableReverbModes.Add(ReverbMode.Convolution);
        }

        if (!AvailableReverbModes.Contains(SelectedReverbMode))
        {
            SelectedReverbMode = AvailableReverbModes.Contains(ReverbMode.Hybrid)
                ? ReverbMode.Hybrid
                : (AvailableReverbModes.FirstOrDefault());
        }
    }

    partial void OnIsReverbEnabledChanged(bool value)
    {
        OnPropertyChanged(nameof(ReverbToggleLabel));
        OnPropertyChanged(nameof(ReverbToggleToolTip));
        try
        {
            _audioEngine.SetReverbWetMix(value ? ReverbWetMix : 0f);
        }
        catch (InvalidOperationException)
        {
            // Ignorer si moteur non initialisé en design-time.
        }
    }

    partial void OnSelectedQuickReverbOptionChanged(QuickReverbOption? value)
    {
        if (_suppressQuickReverbSync || value is null)
        {
            return;
        }

        ReverbPluginDescriptor? targetPlugin = ReverbPlugins.FirstOrDefault(
            p => string.Equals(p.PluginId, value.PluginId, StringComparison.OrdinalIgnoreCase));
        if (targetPlugin is null)
        {
            return;
        }

        SelectedReverbPlugin = targetPlugin;
        SelectedReverbMode = value.Mode;
        ApplyReverbSettings();
    }

    partial void OnReverbWetMixChanged(float value)
    {
        try
        {
            _audioEngine.SetReverbWetMix(IsReverbEnabled ? value : 0f);
        }
        catch (InvalidOperationException)
        {
            // Ignorer si moteur non initialisé en design-time.
        }
    }

    [RelayCommand]
    public void RefreshHardware()
    {
        ClearMessages();
        try
        {
            AudioDeviceDescriptor? previousDevice = SelectedOutputDevice;
            _suppressDeviceSync = true;
            try
            {
                OutputDevices.Clear();
                foreach (AudioDeviceDescriptor dev in _audioEngine.GetOutputDevices())
                {
                    OutputDevices.Add(dev);
                }

                SelectedOutputDevice = (previousDevice is not null
                        ? OutputDevices.FirstOrDefault(d => d.Index == previousDevice.Index
                            || string.Equals(d.Name, previousDevice.Name, StringComparison.OrdinalIgnoreCase))
                        : null)
                    ?? OutputDevices.FirstOrDefault(d => d.IsDefault)
                    ?? OutputDevices.FirstOrDefault();
            }
            finally
            {
                _suppressDeviceSync = false;
            }

            ReverbPlugins.Clear();
            foreach (ReverbPluginDescriptor plugin in _audioEngine.GetReverbPlugins())
            {
                ReverbPlugins.Add(plugin);
            }

            SelectedReverbPlugin ??= ReverbPlugins.FirstOrDefault(p => p.PluginId == "steamaudio")
                                    ?? ReverbPlugins.FirstOrDefault();

            RebuildQuickReverbOptions();
            SyncQuickReverbSelection();

            RefreshTelemetry();
            StatusMessage = $"{OutputDevices.Count} périphérique(s) WASAPI et {ReverbPlugins.Count} plugin(s) détectés.";
        }
        catch (InvalidOperationException ex)
        {
            ErrorMessage = ex.Message;
        }
    }

    [RelayCommand]
    public void StartAudio()
    {
        ClearMessages();
        try
        {
            int deviceIndex = SelectedOutputDevice is null ? -1 : (int)SelectedOutputDevice.Index;
            _audioEngine.StartAudio(deviceIndex);
            IsAudioRunning = true;
            StatusMessage = $"Sortie WASAPI active : {SelectedOutputDevice?.Name ?? "Défaut"}";
        }
        catch (InvalidOperationException ex)
        {
            ErrorMessage = ex.Message;
        }
    }

    [RelayCommand]
    public void StopAudio()
    {
        ClearMessages();
        _audioEngine.StopAudio();
        IsAudioRunning = false;
        StatusMessage = "Sortie audio arrêtée.";
    }

    [RelayCommand]
    public void ToggleAudio()
    {
        if (IsAudioRunning)
        {
            StopAudio();
        }
        else
        {
            StartAudio();
        }
    }

    [RelayCommand]
    public void ApplyReverbSettings()
    {
        ClearMessages();
        if (SelectedReverbPlugin is null)
        {
            ErrorMessage = "Aucun plugin de réverbération sélectionné.";
            return;
        }

        try
        {
            _audioEngine.SelectReverbPlugin(SelectedReverbPlugin.PluginId, SelectedReverbMode);
            _audioEngine.SetReverbWetMix(IsReverbEnabled ? ReverbWetMix : 0f);
            _audioEngine.FlushReverbSimulation();
            SyncQuickReverbSelection();
            RefreshTelemetry();
            StatusMessage = $"Réverbération active : {SelectedReverbPlugin.PluginName} [{SelectedReverbMode}].";
        }
        catch (InvalidOperationException ex)
        {
            ErrorMessage = ex.Message;
        }
    }

    [RelayCommand]
    public void RefreshTelemetry()
    {
        try
        {
            AudioEngineStats stats = _audioEngine.GetStats();
            DspLoadPercent = Math.Clamp(stats.DspLoadPercent, 0f, 100f);
            ActiveVoices = stats.ActiveVoices;
            PlayingVoices = stats.PlayingVoices;

            ReverbStats rStats = _audioEngine.GetReverbStats();
            ReverbCpuPercent = Math.Clamp(rStats.CpuUsagePercent, 0f, 100f);
            ActiveRays = rStats.ActiveRays;
            EstimatedRt60Mid = rStats.EstimatedRt60Mid;
            IsDegradedMode = rStats.DegradedMode;

            if (IsAudioRunning)
            {
                EvaluateGracefulDegradation(DspLoadPercent);
            }
        }
        catch (InvalidOperationException)
        {
            // Moteur non initialisé.
        }
    }

    public bool EvaluateGracefulDegradation(float dspLoadPercent)
    {
        string currentPluginId = SelectedReverbPlugin?.PluginId ?? "steamaudio";
        DspDegradationDecision decision = _dspLoadGuard.Evaluate(
            dspLoadPercent,
            currentPluginId,
            SelectedReverbMode,
            AutoDegradeEnabled);

        if (!decision.ShouldDegrade || string.IsNullOrWhiteSpace(decision.TargetPluginId) || decision.TargetMode is not { } nextMode)
        {
            return false;
        }

        ReverbPluginDescriptor? targetPlugin = ReverbPlugins.FirstOrDefault(
            p => string.Equals(p.PluginId, decision.TargetPluginId, StringComparison.OrdinalIgnoreCase));

        if (targetPlugin is null)
        {
            return false;
        }

        SelectedReverbPlugin = targetPlugin;
        SelectedReverbMode = nextMode;
        _audioEngine.SelectReverbPlugin(targetPlugin.PluginId, nextMode);
        SyncQuickReverbSelection();
        DegradationAlert = decision.AlertMessage ?? "Dégradation gracieuse activée.";
        IsDegradedMode = true;
        return true;
    }

    private void RebuildQuickReverbOptions()
    {
        QuickReverbOptions.Clear();
        foreach (ReverbPluginDescriptor plugin in ReverbPlugins)
        {
            if (string.Equals(plugin.PluginId, "steamaudio", StringComparison.OrdinalIgnoreCase))
            {
                if ((plugin.SupportedModesMask & 2u) != 0u)
                {
                    QuickReverbOptions.Add(new QuickReverbOption(plugin.PluginId, ReverbMode.Hybrid, "Steam Audio · Hybrid"));
                }
                if ((plugin.SupportedModesMask & 1u) != 0u)
                {
                    QuickReverbOptions.Add(new QuickReverbOption(plugin.PluginId, ReverbMode.Parametric, "Steam Audio · Parametric"));
                }
                if ((plugin.SupportedModesMask & 4u) != 0u)
                {
                    QuickReverbOptions.Add(new QuickReverbOption(plugin.PluginId, ReverbMode.Convolution, "Steam Audio · Convolution"));
                }
            }
            else if (string.Equals(plugin.PluginId, "fdn_light", StringComparison.OrdinalIgnoreCase))
            {
                QuickReverbOptions.Add(new QuickReverbOption(plugin.PluginId, ReverbMode.Parametric, "FDN Light · Rapide"));
            }
            else
            {
                if ((plugin.SupportedModesMask & 2u) != 0u)
                {
                    QuickReverbOptions.Add(new QuickReverbOption(plugin.PluginId, ReverbMode.Hybrid, $"{plugin.PluginName} · Hybrid"));
                }
                if ((plugin.SupportedModesMask & 1u) != 0u)
                {
                    QuickReverbOptions.Add(new QuickReverbOption(plugin.PluginId, ReverbMode.Parametric, $"{plugin.PluginName} · Parametric"));
                }
                if ((plugin.SupportedModesMask & 4u) != 0u)
                {
                    QuickReverbOptions.Add(new QuickReverbOption(plugin.PluginId, ReverbMode.Convolution, $"{plugin.PluginName} · Convolution"));
                }
            }
        }
    }

    private void SyncQuickReverbSelection()
    {
        if (SelectedReverbPlugin is null)
        {
            return;
        }

        _suppressQuickReverbSync = true;
        try
        {
            SelectedQuickReverbOption = QuickReverbOptions.FirstOrDefault(o =>
                string.Equals(o.PluginId, SelectedReverbPlugin.PluginId, StringComparison.OrdinalIgnoreCase) &&
                o.Mode == SelectedReverbMode);
        }
        finally
        {
            _suppressQuickReverbSync = false;
        }
    }
}
