using Auralizer.UI.ViewModels;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Threading;

namespace Auralizer.UI.Views;

public partial class Scene3DView : UserControl
{
    private DispatcherTimer? _clockTimer;

    public Scene3DView()
    {
        InitializeComponent();
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        _clockTimer ??= new DispatcherTimer(
            TimeSpan.FromMilliseconds(150),
            DispatcherPriority.Background,
            OnClockTimerTick);
        _clockTimer.Start();
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        _clockTimer?.Stop();
        base.OnDetachedFromVisualTree(e);
    }

    private void OnClockTimerTick(object? sender, EventArgs e)
    {
        if (DataContext is Scene3DViewModel { IsConcertPlaying: true } vm)
        {
            vm.RefreshConcertClock();
        }
    }
}
