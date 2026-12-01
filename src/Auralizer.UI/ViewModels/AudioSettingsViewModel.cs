using System.Collections.ObjectModel;
using Auralizer.Application.Ports;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace Auralizer.UI.ViewModels;

public sealed partial class AudioSettingsViewModel : ViewModelBase
{
    private readonly IAudioEnginePort _audioEngine;

    public AudioSettingsViewModel(IAudioEnginePort audioEngine)
    {
        _audioEngine = audioEngine ?? throw new ArgumentNullException(nameof(audioEngine));
    }

    public ObservableCollection<AudioDeviceDescriptor> OutputDevices { get; } = [];

    public ObservableCollection<ReverbPluginDescriptor> ReverbPlugins { get; } = [];

    public ObservableCollection<ReverbMode> AvailableReverbModes { get; } = [];

    [ObservableProperty]
    public partial AudioDeviceDescriptor? SelectedOutputDevice { get; set; }

    [ObservableProperty]
    public partial ReverbPluginDescriptor? SelectedReverbPlugin { get; set; }

    [ObservableProperty]
    public partial ReverbMode SelectedReverbMode { get; set; } = ReverbMode.Hybrid;

    [ObservableProperty]
    public partial float ReverbWetMix { get; set; } = 0.35f;

    [ObservableProperty]
    public partial bool IsAudioRunning { get; private set; }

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

    public uint SampleRate { get; } = 48000;

    public uint FrameSize { get; } = 512;

    public double BufferLatencyMs => (double)FrameSize / SampleRate * 1000.0;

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

    partial void OnReverbWetMixChanged(float value)
    {
        try
        {
            _audioEngine.SetReverbWetMix(value);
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
            OutputDevices.Clear();
            foreach (AudioDeviceDescriptor dev in _audioEngine.GetOutputDevices())
            {
                OutputDevices.Add(dev);
            }

            SelectedOutputDevice ??= OutputDevices.FirstOrDefault(d => d.IsDefault) ?? OutputDevices.FirstOrDefault();

            ReverbPlugins.Clear();
            foreach (ReverbPluginDescriptor plugin in _audioEngine.GetReverbPlugins())
            {
                ReverbPlugins.Add(plugin);
            }

            SelectedReverbPlugin ??= ReverbPlugins.FirstOrDefault(p => p.PluginId == "steamaudio")
                                    ?? ReverbPlugins.FirstOrDefault();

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
            _audioEngine.SetReverbWetMix(ReverbWetMix);
            _audioEngine.FlushReverbSimulation();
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
        }
        catch (InvalidOperationException)
        {
            // Moteur non initialisé.
        }
    }
}
