using System.ComponentModel;
using Auralizer.UI.ViewModels;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Threading;

namespace Auralizer.UI;

public partial class MainWindow : Window
{
    private DispatcherTimer? _telemetryTimer;
    private MainWindowViewModel? _viewModel;
    private WindowState _stateBeforeFullScreen = WindowState.Normal;
    private bool _syncingFullScreen;

    public MainWindow()
    {
        InitializeComponent();
        Opened += OnWindowOpened;
        Closed += OnWindowClosed;
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);

        if (change.Property == WindowStateProperty &&
            !_syncingFullScreen &&
            DataContext is MainWindowViewModel vm)
        {
            _syncingFullScreen = true;
            try
            {
                vm.IsFullScreen = WindowState == WindowState.FullScreen;
            }
            finally
            {
                _syncingFullScreen = false;
            }
        }
    }

    private void OnWindowOpened(object? sender, EventArgs e)
    {
        if (DataContext is not MainWindowViewModel vm)
        {
            return;
        }

        _viewModel = vm;
        _viewModel.PropertyChanged += OnViewModelPropertyChanged;
        ApplyFullScreenState(vm.IsFullScreen);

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
        if (_viewModel is not null)
        {
            _viewModel.PropertyChanged -= OnViewModelPropertyChanged;
            _viewModel = null;
        }

        _telemetryTimer?.Stop();
        _telemetryTimer = null;
    }

    private void OnViewModelPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(MainWindowViewModel.IsFullScreen) &&
            sender is MainWindowViewModel vm)
        {
            ApplyFullScreenState(vm.IsFullScreen);
        }
    }

    private void ApplyFullScreenState(bool isFullScreen)
    {
        if (_syncingFullScreen)
        {
            return;
        }

        _syncingFullScreen = true;
        try
        {
            if (isFullScreen)
            {
                if (WindowState != WindowState.FullScreen)
                {
                    _stateBeforeFullScreen = WindowState == WindowState.Minimized
                        ? WindowState.Normal
                        : WindowState;
                    WindowState = WindowState.FullScreen;
                }
            }
            else if (WindowState == WindowState.FullScreen)
            {
                WindowState = _stateBeforeFullScreen;
            }
        }
        finally
        {
            _syncingFullScreen = false;
        }
    }
}
