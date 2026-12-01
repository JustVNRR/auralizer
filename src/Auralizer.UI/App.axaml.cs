using Auralizer.UI.Services;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;

namespace Auralizer.UI;

public partial class App : Avalonia.Application
{
    private AppRuntimeHost? _runtimeHost;

    public override void Initialize()
    {
        AvaloniaXamlLoader.Load(this);
    }

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            _runtimeHost = AppRuntimeHost.CreateDefault(() => desktop.MainWindow);
            MainWindow mainWindow = new()
            {
                DataContext = _runtimeHost.MainViewModel,
            };

            desktop.MainWindow = mainWindow;
            desktop.ShutdownRequested += (_, _) =>
            {
                _runtimeHost?.Dispose();
                _runtimeHost = null;
            };
        }

        base.OnFrameworkInitializationCompleted();
    }
}
