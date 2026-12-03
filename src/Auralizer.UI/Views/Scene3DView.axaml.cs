using System.ComponentModel;
using Auralizer.UI.ViewModels;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Threading;

namespace Auralizer.UI.Views;

public partial class Scene3DView : UserControl
{
    private DispatcherTimer? _clockTimer;
    private Scene3DViewModel? _subscribedViewModel;

    public Scene3DView()
    {
        InitializeComponent();
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        AttachViewModelSubscription();

        _clockTimer ??= new DispatcherTimer(
            TimeSpan.FromMilliseconds(150),
            DispatcherPriority.Background,
            OnClockTimerTick);
        _clockTimer.Start();

        if (_subscribedViewModel?.IsFullScreen == true)
        {
            FocusViewport();
        }
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        DetachViewModelSubscription();
        _clockTimer?.Stop();
        base.OnDetachedFromVisualTree(e);
    }

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        AttachViewModelSubscription();

        if (_subscribedViewModel?.IsFullScreen == true)
        {
            FocusViewport();
        }
    }

    private void AttachViewModelSubscription()
    {
        if (ReferenceEquals(_subscribedViewModel, DataContext))
        {
            return;
        }

        DetachViewModelSubscription();

        if (DataContext is Scene3DViewModel vm)
        {
            _subscribedViewModel = vm;
            _subscribedViewModel.PropertyChanged += OnViewModelPropertyChanged;
        }
    }

    private void DetachViewModelSubscription()
    {
        if (_subscribedViewModel is not null)
        {
            _subscribedViewModel.PropertyChanged -= OnViewModelPropertyChanged;
            _subscribedViewModel = null;
        }
    }

    private void OnViewModelPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(Scene3DViewModel.IsFullScreen) &&
            sender is Scene3DViewModel { IsFullScreen: true })
        {
            FocusViewport();
        }
    }

    private void FocusViewport() =>
        Dispatcher.UIThread.Post(() => ViewportControl.Focus(), DispatcherPriority.Input);

    private void OnClockTimerTick(object? sender, EventArgs e)
    {
        if (DataContext is Scene3DViewModel { IsConcertPlaying: true } vm)
        {
            vm.RefreshConcertClock();
        }
    }
}
