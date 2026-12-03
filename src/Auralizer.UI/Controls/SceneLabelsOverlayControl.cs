using System.Globalization;
using System.Numerics;
using Auralizer.Domain.ValueObjects;
using Auralizer.UI.Rendering;
using Auralizer.UI.ViewModels;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Threading;

namespace Auralizer.UI.Controls;

/// <summary>
/// Couche vectorielle Avalonia projetant à l'écran les étiquettes 3D individuelles des sources sonores.
/// </summary>
public sealed class SceneLabelsOverlayControl : Control
{
    public static readonly StyledProperty<Scene3DViewModel?> SceneViewModelProperty =
        AvaloniaProperty.Register<SceneLabelsOverlayControl, Scene3DViewModel?>(nameof(SceneViewModel));

    private static readonly IBrush PillBackgroundBrush = new SolidColorBrush(Color.FromArgb(208, 15, 23, 42));
    private static readonly IBrush SelectedPillBackgroundBrush = new SolidColorBrush(Color.FromArgb(232, 17, 29, 52));
    private static readonly IPen PillBorderPen = new Pen(new SolidColorBrush(Color.FromArgb(145, 148, 163, 184)), 1.0);
    private static readonly IPen SelectedPillBorderPen = new Pen(new SolidColorBrush(Color.FromArgb(245, 56, 189, 248)), 1.5);
    private static readonly IPen DotOutlinePen = new Pen(new SolidColorBrush(Color.FromArgb(220, 15, 23, 42)), 1.2);
    private static readonly IBrush LabelTextBrush = Brushes.White;
    private static readonly IBrush FallbackDotBrush = new SolidColorBrush(Color.Parse("#38BDF8"));
    private static readonly Typeface LabelTypeface = new(FontFamily.Default, FontStyle.Normal, FontWeight.Medium);
    private static readonly Typeface SelectedLabelTypeface = new(FontFamily.Default, FontStyle.Normal, FontWeight.SemiBold);

    private readonly Dictionary<string, IBrush> _colorBrushes = new(StringComparer.OrdinalIgnoreCase);
    private Scene3DViewModel? _subscribedVm;

    public SceneLabelsOverlayControl()
    {
        IsHitTestVisible = false;
        ClipToBounds = true;
    }

    public Scene3DViewModel? SceneViewModel
    {
        get => GetValue(SceneViewModelProperty);
        set => SetValue(SceneViewModelProperty, value);
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        ArgumentNullException.ThrowIfNull(change);
        base.OnPropertyChanged(change);

        if (change.Property == SceneViewModelProperty)
        {
            UpdateSubscription(SceneViewModel);
            InvalidateVisual();
        }
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        UpdateSubscription(SceneViewModel);
        InvalidateVisual();
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        UpdateSubscription(null);
        base.OnDetachedFromVisualTree(e);
    }

    public override void Render(DrawingContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        base.Render(context);

        if (SceneViewModel is not { } vm ||
            vm.PlacedSources.Count == 0 ||
            Bounds.Width < 16 ||
            Bounds.Height < 16)
        {
            return;
        }

        float viewW = (float)Bounds.Width;
        float viewH = (float)Bounds.Height;
        List<ProjectedLabel> projected = new(vm.PlacedSources.Count);

        foreach (SceneSourceItemViewModel item in vm.PlacedSources)
        {
            if (!item.ShowLabel)
            {
                continue;
            }

            BoundingBox3D bounds = vm.ResolveSourceVisualMesh(item).Bounds;
            float topY = Math.Clamp(bounds.Max.Y, 0.75f, 2.25f);
            Vector3 anchor = new(item.PosX, item.PosY + topY + 0.14f, item.PosZ);

            if (vm.Camera.TryProjectWorldToScreen(anchor, viewW, viewH, out Vector2 screenPos, out float depth))
            {
                projected.Add(new ProjectedLabel(item, screenPos, depth));
            }
        }

        if (projected.Count == 0)
        {
            return;
        }

        projected.Sort(static (a, b) =>
        {
            int sel = b.Item.IsSelected.CompareTo(a.Item.IsSelected);
            return sel != 0 ? sel : a.Depth.CompareTo(b.Depth);
        });

        List<Rect> occupied = new(projected.Count);

        foreach (ProjectedLabel candidate in projected)
        {
            SceneSourceItemViewModel item = candidate.Item;
            IBrush accentBrush = GetSectionBrush(item.ColorHex);
            bool selected = item.IsSelected;

            string text = selected
                ? item.Label
                : ProceduralMeshFactory.FormatCompactInstrumentTag(item.InstrumentType, item.Category, item.Label);

            FormattedText formatted = new(
                text,
                CultureInfo.InvariantCulture,
                FlowDirection.LeftToRight,
                selected ? SelectedLabelTypeface : LabelTypeface,
                selected ? 11.5 : 10.5,
                LabelTextBrush);

            const double padLeft = 15.0;
            const double padRight = 6.0;
            double pillW = padLeft + formatted.Width + padRight;
            double pillH = Math.Max(18.0, formatted.Height + 4.0);

            double x = Math.Clamp(candidate.ScreenPos.X - (pillW * 0.5), 4.0, Math.Max(4.0, Bounds.Width - pillW - 4.0));
            double y = Math.Clamp(candidate.ScreenPos.Y - pillH, 4.0, Math.Max(4.0, Bounds.Height - pillH - 4.0));
            Rect rect = new(x, y, pillW, pillH);

            if (!selected && OverlapsAny(rect, occupied))
            {
                Rect nudged = rect.WithY(Math.Max(4.0, rect.Y - (pillH + 3.0)));
                if (OverlapsAny(nudged, occupied))
                {
                    if (candidate.ScreenPos.X >= 4f &&
                        candidate.ScreenPos.X <= Bounds.Width - 4 &&
                        candidate.ScreenPos.Y >= 4f &&
                        candidate.ScreenPos.Y <= Bounds.Height - 4)
                    {
                        context.DrawEllipse(
                            accentBrush,
                            DotOutlinePen,
                            new Point(candidate.ScreenPos.X, candidate.ScreenPos.Y),
                            3.5,
                            3.5);
                    }

                    continue;
                }

                rect = nudged;
            }

            occupied.Add(rect);

            context.DrawRectangle(
                selected ? SelectedPillBackgroundBrush : PillBackgroundBrush,
                selected ? SelectedPillBorderPen : PillBorderPen,
                new RoundedRect(rect, 4.0));

            context.DrawEllipse(
                accentBrush,
                null,
                new Point(rect.X + 7.5, rect.Y + (rect.Height * 0.5)),
                3.5,
                3.5);

            context.DrawText(
                formatted,
                new Point(rect.X + padLeft, rect.Y + ((rect.Height - formatted.Height) * 0.5)));
        }
    }

    private IBrush GetSectionBrush(string? colorHex)
    {
        if (string.IsNullOrWhiteSpace(colorHex))
        {
            return FallbackDotBrush;
        }

        if (_colorBrushes.TryGetValue(colorHex, out IBrush? cached))
        {
            return cached;
        }

        IBrush brush = Color.TryParse(colorHex, out Color parsed)
            ? new SolidColorBrush(parsed)
            : FallbackDotBrush;
        _colorBrushes[colorHex] = brush;
        return brush;
    }

    private static bool OverlapsAny(Rect candidate, List<Rect> occupied)
    {
        for (int i = 0; i < occupied.Count; i++)
        {
            if (occupied[i].Intersects(candidate))
            {
                return true;
            }
        }

        return false;
    }

    private void UpdateSubscription(Scene3DViewModel? nextVm)
    {
        if (ReferenceEquals(_subscribedVm, nextVm))
        {
            return;
        }

        if (_subscribedVm is not null)
        {
            _subscribedVm.ViewportInvalidated -= OnSceneInvalidated;
            _subscribedVm.CameraPoseChanged -= OnSceneInvalidated;
        }

        _subscribedVm = nextVm;
        if (_subscribedVm is not null)
        {
            _subscribedVm.ViewportInvalidated += OnSceneInvalidated;
            _subscribedVm.CameraPoseChanged += OnSceneInvalidated;
        }
    }

    private void OnSceneInvalidated()
    {
        if (Dispatcher.UIThread.CheckAccess())
        {
            InvalidateVisual();
        }
        else
        {
            Dispatcher.UIThread.Post(InvalidateVisual, DispatcherPriority.Render);
        }
    }

    private readonly record struct ProjectedLabel(
        SceneSourceItemViewModel Item,
        Vector2 ScreenPos,
        float Depth);
}
