using Auralizer.UI.ViewModels;
using Avalonia.Controls;
using Avalonia.Threading;

namespace Auralizer.UI;

public partial class MainWindow : Window
{
    private DispatcherTimer? _telemetryTimer;

    public MainWindow()
    {
        InitializeComponent();
        Opened += OnWindowOpened;
        Closed += OnWindowClosed;
    }

    private void OnWindowOpened(object? sender, EventArgs e)
    {
        if (DataContext is not MainWindowViewModel vm)
        {
            return;
        }

        _ = vm.InitializeAsync();

        _telemetryTimer = new DispatcherTimer
        {
            Interval = TimeSpan.FromMilliseconds(250),
        };
        _telemetryTimer.Tick += (_, _) => vm.AudioSettings.RefreshTelemetry();
        _telemetryTimer.Start();
    }

    private void OnWindowClosed(object? sender, EventArgs e)
    {
        _telemetryTimer?.Stop();
        _telemetryTimer = null;
    }
}
