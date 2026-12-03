using System.Diagnostics;
using System.Numerics;
using Auralizer.Application.Ports;
using Auralizer.Domain.ValueObjects;
using Auralizer.UI.Rendering;
using Auralizer.UI.ViewModels;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.OpenGL;
using Avalonia.OpenGL.Controls;
using Avalonia.Rendering;
using Avalonia.Threading;
using DomainVector3D = Auralizer.Domain.ValueObjects.Vector3D;

namespace Auralizer.UI.Controls;

/// <summary>
/// Contrôle Avalonia hébergeant la boucle de rendu OpenGL (<see cref="OpenGlSceneRenderer"/>) et les interactions clavier/souris 3D.
/// </summary>
public sealed class SceneViewportControl : OpenGlControlBase, ICustomHitTest, IDisposable
{
    public static readonly StyledProperty<Scene3DViewModel?> SceneViewModelProperty =
        AvaloniaProperty.Register<SceneViewportControl, Scene3DViewModel?>(nameof(SceneViewModel));

    private enum ActiveDragMode
    {
        None = 0,
        RotateCamera = 1,
        PanOrbit = 2,
        DragFloorPlane = 3,
        DragGizmoAxis = 4,
    }

    private readonly OpenGlSceneRenderer _renderer = new();
    private readonly HashSet<Key> _pressedKeys = [];
    private readonly Stopwatch _frameClock = Stopwatch.StartNew();

    private KeyModifiers _activeModifiers = KeyModifiers.None;
    private DispatcherTimer? _moveTimer;
    private TimeSpan _lastTickTime;
    private Scene3DViewModel? _subscribedVm;

    private ActiveDragMode _dragMode;
    private Point _lastPointerPos;
    private Guid _dragSourceId;
    private Vector3 _dragStartSourcePos;
    private Vector3 _dragPlaneOffset;
    private GizmoAxis _dragAxis;
    private float _dragStartAxisCoord;
    private bool _isRightButtonDown;
    private bool _glReady;

    public SceneViewportControl()
    {
        Focusable = true;
        ClipToBounds = true;
    }

    public void Dispose()
    {
        _moveTimer?.Stop();
        _renderer.Dispose();
    }

    public bool HitTest(Point point) => new Rect(Bounds.Size).Contains(point);

    public override void Render(DrawingContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        base.Render(context);
        context.FillRectangle(Brushes.Transparent, new Rect(Bounds.Size));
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
            if (_subscribedVm is not null)
            {
                _subscribedVm.ViewportInvalidated -= OnViewportInvalidated;
            }

            _subscribedVm = SceneViewModel;
            if (_subscribedVm is not null)
            {
                _subscribedVm.ViewportInvalidated += OnViewportInvalidated;
                RequestSafeRender();
            }
        }
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        _lastTickTime = _frameClock.Elapsed;

        _moveTimer ??= new DispatcherTimer(
            TimeSpan.FromMilliseconds(16),
            DispatcherPriority.Render,
            OnFrameTimerTick);
        _moveTimer.Start();
        Dispatcher.UIThread.Post(() => Focus(), DispatcherPriority.Input);
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        _moveTimer?.Stop();
        _pressedKeys.Clear();
        _isRightButtonDown = false;
        _dragMode = ActiveDragMode.None;
        base.OnDetachedFromVisualTree(e);
    }

    protected override void OnOpenGlInit(GlInterface gl)
    {
        base.OnOpenGlInit(gl);
        _renderer.Initialize(gl, GlVersion);
        _glReady = true;
        RequestNextFrameRendering();
    }

    protected override void OnOpenGlDeinit(GlInterface gl)
    {
        _glReady = false;
        _renderer.Dispose();
        base.OnOpenGlDeinit(gl);
    }

    protected override void OnOpenGlLost()
    {
        _glReady = false;
        base.OnOpenGlLost();
    }

    protected override void OnOpenGlRender(GlInterface gl, int fb)
    {
        if (!_glReady || SceneViewModel is not { } vm)
        {
            return;
        }

        double scaling = TopLevel.GetTopLevel(this)?.RenderScaling ?? 1.0;
        int pixelW = Math.Max(1, (int)Math.Round(Bounds.Width * scaling));
        int pixelH = Math.Max(1, (int)Math.Round(Bounds.Height * scaling));
        float aspect = (float)pixelW / pixelH;

        List<SceneSourceRenderItem> renderSources = new(vm.PlacedSources.Count);
        foreach (SceneSourceItemViewModel item in vm.PlacedSources)
        {
            VisualMeshData mesh = vm.ResolveSourceVisualMesh(item);
            string cacheKey = vm.GetSourceCacheKey(item);
            (Vector3 tint, Vector3 emissive) = ResolveSourceColors(item);
            renderSources.Add(new SceneSourceRenderItem(
                item.PlacementId,
                cacheKey,
                mesh,
                new Vector3(item.PosX, item.PosY, item.PosZ),
                tint,
                emissive,
                1.0f,
                item.IsSelected,
                vm.StageSourceYawRadians));
        }

        Vector3? selectedOrigin = vm.SelectedPlacedSource is { } sel
            ? new Vector3(sel.PosX, sel.PosY + 0.45f, sel.PosZ)
            : null;

        SceneRenderState state = new(
            vm.Camera.GetViewMatrix(),
            vm.Camera.GetProjectionMatrix(aspect),
            vm.Camera.GetCameraPosition(),
            vm.ActiveRoomMesh,
            vm.RoomMeshVersion,
            vm.RoomTranslucent,
            vm.ShowGrid,
            vm.MetricGridLines,
            renderSources,
            vm.CameraMode == CameraMode.Orbit,
            vm.Camera.ListenerPosition,
            vm.Camera.YawRadians,
            vm.Camera.PitchRadians,
            selectedOrigin,
            vm.HighlightedGizmoAxis,
            vm.ActiveRoomEdgeLines);

        _renderer.Render(fb, pixelW, pixelH, state);
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        ArgumentNullException.ThrowIfNull(e);
        base.OnKeyDown(e);

        _activeModifiers = e.KeyModifiers;

        if (e.Key == Key.Delete && SceneViewModel is { SelectedPlacedSource: not null } vm)
        {
            vm.RemoveSelectedSource();
            e.Handled = true;
            return;
        }

        bool ctrlOrAlt = e.KeyModifiers.HasFlag(KeyModifiers.Control) || e.KeyModifiers.HasFlag(KeyModifiers.Alt);
        bool isArrowOrModifier = e.Key is Key.Up or Key.Down or Key.Left or Key.Right or
            Key.LeftCtrl or Key.RightCtrl or Key.LeftShift or Key.RightShift;

        if ((!ctrlOrAlt || isArrowOrModifier) && IsMovementKey(e.Key))
        {
            _pressedKeys.Add(e.Key);
            e.Handled = true;
        }
    }

    protected override void OnKeyUp(KeyEventArgs e)
    {
        ArgumentNullException.ThrowIfNull(e);
        base.OnKeyUp(e);

        _activeModifiers = e.KeyModifiers;

        if (_pressedKeys.Remove(e.Key))
        {
            e.Handled = true;
        }
    }

    protected override void OnLostFocus(FocusChangedEventArgs e)
    {
        base.OnLostFocus(e);
        _pressedKeys.Clear();
        _activeModifiers = KeyModifiers.None;
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        ArgumentNullException.ThrowIfNull(e);
        base.OnPointerPressed(e);

        Focus();
        if (SceneViewModel is not { } vm)
        {
            return;
        }

        PointerPoint point = e.GetCurrentPoint(this);
        _lastPointerPos = point.Position;
        e.Pointer.Capture(this);

        if (point.Properties.IsRightButtonPressed)
        {
            _isRightButtonDown = true;
            _dragMode = ActiveDragMode.RotateCamera;
            e.Handled = true;
            return;
        }

        if (point.Properties.IsMiddleButtonPressed)
        {
            _dragMode = ActiveDragMode.PanOrbit;
            e.Handled = true;
            return;
        }

        if (!point.Properties.IsLeftButtonPressed)
        {
            return;
        }

        Ray3D ray = vm.Camera.ScreenPointToRay(
            (float)point.Position.X,
            (float)point.Position.Y,
            (float)Math.Max(1.0, Bounds.Width),
            (float)Math.Max(1.0, Bounds.Height));

        if (vm.SelectedPlacedSource is { } selected)
        {
            Vector3 gizmoOrigin = new(selected.PosX, selected.PosY + 0.45f, selected.PosZ);
            GizmoAxis hitAxis = RayPicking.PickGizmoAxis(ray, gizmoOrigin);
            if (hitAxis != GizmoAxis.None)
            {
                Vector3 axisDir = AxisToVector(hitAxis);
                if (RayPicking.ProjectRayOntoAxis(ray, gizmoOrigin, axisDir, out float coord))
                {
                    _dragMode = ActiveDragMode.DragGizmoAxis;
                    _dragAxis = hitAxis;
                    _dragSourceId = selected.PlacementId;
                    _dragStartSourcePos = new Vector3(selected.PosX, selected.PosY, selected.PosZ);
                    _dragStartAxisCoord = coord;
                    vm.HighlightedGizmoAxis = hitAxis;
                    RequestSafeRender();
                    e.Handled = true;
                    return;
                }
            }
        }

        IEnumerable<PickableSource> pickables = vm.PlacedSources.Select(s =>
        {
            BoundingBox3D bounds = vm.ResolveSourceVisualMesh(s).Bounds;
            float midY = Math.Clamp(bounds.Center.Y, 0.35f, 1.15f);
            float radius = Math.Clamp(bounds.Size.Length() * 0.42f, 0.48f, 0.88f);
            return new PickableSource(s.PlacementId, new Vector3(s.PosX, s.PosY + midY, s.PosZ), radius);
        });

        Guid? pickedId = RayPicking.PickSource(ray, pickables);
        vm.SelectSourceById(pickedId);

        if (pickedId is Guid targetId && vm.SelectedPlacedSource is { } newSelected)
        {
            _dragMode = ActiveDragMode.DragFloorPlane;
            _dragSourceId = targetId;
            _dragStartSourcePos = new Vector3(newSelected.PosX, newSelected.PosY, newSelected.PosZ);

            if (RayPicking.IntersectPlaneY(ray, _dragStartSourcePos.Y + 0.45f, out Vector3 hitPoint))
            {
                _dragPlaneOffset = _dragStartSourcePos - hitPoint;
            }
            else
            {
                _dragPlaneOffset = Vector3.Zero;
            }
        }
        else
        {
            _dragMode = ActiveDragMode.RotateCamera;
        }

        RequestSafeRender();
        e.Handled = true;
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        ArgumentNullException.ThrowIfNull(e);
        base.OnPointerMoved(e);

        if (SceneViewModel is not { } vm)
        {
            return;
        }

        PointerPoint point = e.GetCurrentPoint(this);
        Point pos = point.Position;
        float dx = (float)(pos.X - _lastPointerPos.X);
        float dy = (float)(pos.Y - _lastPointerPos.Y);
        _lastPointerPos = pos;

        if (_dragMode == ActiveDragMode.None)
        {
            UpdateHoverHighlight(vm, pos);
            return;
        }

        switch (_dragMode)
        {
            case ActiveDragMode.RotateCamera:
                vm.Camera.RotateLook(dx, dy);
                vm.ApplyListenerTransform(vm.Camera.GetListenerTransform());
                RequestSafeRender();
                break;

            case ActiveDragMode.PanOrbit:
                vm.Camera.PanOrbitTarget(dx, dy);
                RequestSafeRender();
                break;

            case ActiveDragMode.DragGizmoAxis:
            {
                Ray3D ray = vm.Camera.ScreenPointToRay(
                    (float)pos.X,
                    (float)pos.Y,
                    (float)Math.Max(1.0, Bounds.Width),
                    (float)Math.Max(1.0, Bounds.Height));
                Vector3 gizmoOrigin = _dragStartSourcePos + new Vector3(0f, 0.45f, 0f);
                Vector3 axisDir = AxisToVector(_dragAxis);
                if (RayPicking.ProjectRayOntoAxis(ray, gizmoOrigin, axisDir, out float coord))
                {
                    float delta = coord - _dragStartAxisCoord;
                    Vector3 next = _dragStartSourcePos + (axisDir * delta);
                    vm.MoveSource(_dragSourceId, new DomainVector3D(next.X, next.Y, next.Z));
                }

                break;
            }

            case ActiveDragMode.DragFloorPlane:
            {
                Ray3D ray = vm.Camera.ScreenPointToRay(
                    (float)pos.X,
                    (float)pos.Y,
                    (float)Math.Max(1.0, Bounds.Width),
                    (float)Math.Max(1.0, Bounds.Height));
                if (RayPicking.IntersectPlaneY(ray, _dragStartSourcePos.Y + 0.45f, out Vector3 hitPoint))
                {
                    Vector3 next = hitPoint + _dragPlaneOffset;
                    vm.MoveSource(
                        _dragSourceId,
                        new DomainVector3D(next.X, _dragStartSourcePos.Y, next.Z));
                }

                break;
            }
        }

        e.Handled = true;
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        ArgumentNullException.ThrowIfNull(e);
        base.OnPointerReleased(e);

        if (e.InitialPressMouseButton == MouseButton.Right ||
            !e.GetCurrentPoint(this).Properties.IsRightButtonPressed)
        {
            _isRightButtonDown = false;
        }

        if (_dragMode != ActiveDragMode.None)
        {
            _dragMode = ActiveDragMode.None;
            _dragAxis = GizmoAxis.None;
            if (Equals(e.Pointer.Captured, this))
            {
                e.Pointer.Capture(null);
            }

            RequestSafeRender();
            e.Handled = true;
        }
    }

    protected override void OnPointerCaptureLost(PointerCaptureLostEventArgs e)
    {
        base.OnPointerCaptureLost(e);
        _isRightButtonDown = false;
        _dragMode = ActiveDragMode.None;
        _dragAxis = GizmoAxis.None;
    }

    protected override void OnPointerWheelChanged(PointerWheelEventArgs e)
    {
        ArgumentNullException.ThrowIfNull(e);
        base.OnPointerWheelChanged(e);

        if (SceneViewModel is { } vm)
        {
            bool adjustHeight = e.GetCurrentPoint(this).Properties.IsRightButtonPressed || _isRightButtonDown;
            if (vm.Camera.ZoomOrAdjustHeight((float)e.Delta.Y, adjustHeight))
            {
                vm.ApplyListenerTransform(vm.Camera.GetListenerTransform());
                RequestSafeRender();
                e.Handled = true;
            }
        }
    }

    private void OnFrameTimerTick(object? sender, EventArgs e)
    {
        TimeSpan now = _frameClock.Elapsed;
        float dt = (float)Math.Clamp((now - _lastTickTime).TotalSeconds, 0.0, 0.1);
        _lastTickTime = now;

        if (!IsVisible || SceneViewModel is not { } vm || _pressedKeys.Count == 0)
        {
            return;
        }

        float forward = 0f;
        float right = 0f;
        float vertical = 0f;
        float turnRight = 0f;
        float pitchUp = 0f;

        bool ctrlHeld = _pressedKeys.Contains(Key.LeftCtrl) ||
                        _pressedKeys.Contains(Key.RightCtrl) ||
                        _activeModifiers.HasFlag(KeyModifiers.Control);
        bool shiftHeld = _pressedKeys.Contains(Key.LeftShift) ||
                         _pressedKeys.Contains(Key.RightShift) ||
                         _activeModifiers.HasFlag(KeyModifiers.Shift);

        if (ctrlHeld)
        {
            if (_pressedKeys.Contains(Key.Right))
            {
                turnRight += 1f;
            }

            if (_pressedKeys.Contains(Key.Left))
            {
                turnRight -= 1f;
            }

            if (_pressedKeys.Contains(Key.Up))
            {
                pitchUp += 1f;
            }

            if (_pressedKeys.Contains(Key.Down))
            {
                pitchUp -= 1f;
            }
        }
        else if (shiftHeld)
        {
            if (_pressedKeys.Contains(Key.Up))
            {
                vertical += 1f;
            }

            if (_pressedKeys.Contains(Key.Down))
            {
                vertical -= 1f;
            }

            if (_pressedKeys.Contains(Key.Right))
            {
                right += 1f;
            }

            if (_pressedKeys.Contains(Key.Left))
            {
                right -= 1f;
            }
        }
        else
        {
            if (_pressedKeys.Contains(Key.Up))
            {
                forward += 1f;
            }

            if (_pressedKeys.Contains(Key.Down))
            {
                forward -= 1f;
            }

            if (_pressedKeys.Contains(Key.Right))
            {
                right += 1f;
            }

            if (_pressedKeys.Contains(Key.Left))
            {
                right -= 1f;
            }
        }

        if (_pressedKeys.Contains(Key.W) || _pressedKeys.Contains(Key.Z))
        {
            forward += 1f;
        }

        if (_pressedKeys.Contains(Key.S))
        {
            forward -= 1f;
        }

        if (_pressedKeys.Contains(Key.D))
        {
            right += 1f;
        }

        if (_pressedKeys.Contains(Key.A) || _pressedKeys.Contains(Key.Q))
        {
            right -= 1f;
        }

        if (_pressedKeys.Contains(Key.E))
        {
            vertical += 1f;
        }

        if (_pressedKeys.Contains(Key.C))
        {
            vertical -= 1f;
        }

        bool sprint = shiftHeld && !ctrlHeld && !(_pressedKeys.Contains(Key.Up) || _pressedKeys.Contains(Key.Down));
        bool moved = vm.Camera.ApplyKeyboardMovement(forward, right, vertical, dt, sprint);
        bool turned = vm.Camera.ApplyKeyboardRotation(turnRight, pitchUp, dt);
        if (moved || turned)
        {
            vm.ApplyListenerTransform(vm.Camera.GetListenerTransform());
            RequestSafeRender();
        }
    }

    private void UpdateHoverHighlight(Scene3DViewModel vm, Point pos)
    {
        GizmoAxis hovered = GizmoAxis.None;
        if (vm.SelectedPlacedSource is { } sel)
        {
            Ray3D ray = vm.Camera.ScreenPointToRay(
                (float)pos.X,
                (float)pos.Y,
                (float)Math.Max(1.0, Bounds.Width),
                (float)Math.Max(1.0, Bounds.Height));
            Vector3 gizmoOrigin = new(sel.PosX, sel.PosY + 0.45f, sel.PosZ);
            hovered = RayPicking.PickGizmoAxis(ray, gizmoOrigin);
        }

        if (vm.HighlightedGizmoAxis != hovered)
        {
            vm.HighlightedGizmoAxis = hovered;
            RequestSafeRender();
        }
    }

    private void OnViewportInvalidated()
    {
        if (Dispatcher.UIThread.CheckAccess())
        {
            RequestSafeRender();
        }
        else
        {
            Dispatcher.UIThread.Post(RequestSafeRender, DispatcherPriority.Render);
        }
    }

    private void RequestSafeRender()
    {
        if (_glReady && IsVisible)
        {
            RequestNextFrameRendering();
            _subscribedVm?.NotifyCameraPoseChanged();
        }
    }

    private static bool IsMovementKey(Key key) => key is
        Key.W or Key.Z or Key.S or Key.A or Key.Q or Key.D or
        Key.Up or Key.Down or Key.Left or Key.Right or
        Key.E or Key.LeftCtrl or Key.RightCtrl or Key.C or
        Key.LeftShift or Key.RightShift;

    private static Vector3 AxisToVector(GizmoAxis axis) => axis switch
    {
        GizmoAxis.X => Vector3.UnitX,
        GizmoAxis.Y => Vector3.UnitY,
        GizmoAxis.Z => Vector3.UnitZ,
        _ => Vector3.Zero,
    };

    private static (Vector3 Tint, Vector3 Emissive) ResolveSourceColors(SceneSourceItemViewModel item)
    {
        Vector3 tint = Vector3.One;
        Vector3 emissive = Vector3.Zero;

        if (item.IsMuted)
        {
            tint = new Vector3(0.45f, 0.47f, 0.52f);
        }
        else if (item.IsSolo)
        {
            tint = new Vector3(1.0f, 0.85f, 0.35f);
            emissive = new Vector3(0.18f, 0.12f, 0.0f);
        }
        else if (item.IsPlaying)
        {
            emissive = new Vector3(0.04f, 0.22f, 0.12f);
        }

        if (item.IsSelected)
        {
            emissive += new Vector3(0.06f, 0.18f, 0.28f);
        }

        return (tint, emissive);
    }
}
