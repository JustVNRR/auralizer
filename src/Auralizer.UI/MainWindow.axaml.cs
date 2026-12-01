using System.Globalization;
using Auralizer.Infrastructure.Audio;
using Avalonia.Controls;

namespace Auralizer.UI;

public partial class MainWindow : Window
{
    public MainWindow()
    {
        InitializeComponent();
        EngineStatusText.Text = ResolveEngineStatus();
    }

    private static string ResolveEngineStatus()
    {
        if (Design.IsDesignMode)
        {
            return "Moteur natif : mode aperçu";
        }

        try
        {
            using NativeEngineBridge bridge = new();
            return string.Format(
                CultureInfo.InvariantCulture,
                "Moteur natif : {0} (API v{1}, Reverb ABI v{2})",
                bridge.GetEngineName(),
                bridge.GetApiVersion(),
                bridge.GetReverbAbiVersion());
        }
        catch (DllNotFoundException)
        {
            return "Moteur natif indisponible (AuralizerEngine.dll introuvable)";
        }
    }
}
