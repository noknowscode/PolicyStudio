using Microsoft.UI.Input;
using Microsoft.UI.Xaml.Input;
using PolicyStudio.Interaction;
using PolicyStudio.Models;
using SkiaSharp;
using Uno.WinUI.Graphics2DSK;
using Windows.Foundation;
using Windows.System;
using Windows.UI.Core;

namespace PolicyStudio.Rendering;

/// <summary>
/// Skia surface hosting the rule graph. All drawing is delegated to <see cref="GraphRenderer"/>;
/// this element owns invalidation, camera interaction (pan/zoom/keyboard) and theme resolution.
/// Instantiate via <see cref="TryCreate"/> — the ctor throws on non-Skia targets.
/// </summary>
public sealed partial class GraphCanvas : SKCanvasElement
{
    // Larger margin than the Camera default so the graph reads as balanced, not edge-to-edge.
    private const float InitialFitMargin = 48f;
    private const float KeyPanStep = 40f;
    private const float KeyZoomInFactor = 1.15f;
    private const float KeyZoomOutFactor = 1f / 1.15f;
    private const float WheelZoomInFactor = 1.1f;
    private const float WheelZoomOutFactor = 1f / 1.1f;

    private readonly GraphRenderer _renderer = new();

    private RunAnimator? _run;
    private bool _framed;
    private bool _isPanning;
    private Point _lastPointer;
    private SKSize _viewport;

    /// <summary>Guarded factory: returns null where Skia rendering is not active.</summary>
    public static GraphCanvas? TryCreate()
        => IsSupportedOnCurrentPlatform() ? new GraphCanvas() : null;

    private GraphCanvas()
    {
        IsTabStop = true;
        UseSystemFocusVisuals = true;

        _renderer.Theme.Apply(CanvasPalette.Dark);

        Loaded += (_, _) => ResolvePalette();
        ActualThemeChanged += (_, _) => ResolvePalette();
        Unloaded += (_, _) => _renderer.Dispose();

        KeyDown += OnKeyDown;
        PointerPressed += OnPointerPressed;
        PointerMoved += OnPointerMoved;
        PointerReleased += OnPointerReleased;
        PointerCanceled += OnPointerReleased;
        PointerWheelChanged += OnPointerWheelChanged;
    }

    public Camera Camera { get; } = new();

    public RuleGraph? Graph => _renderer.Graph;

    /// <summary>
    /// The run animator, created lazily on the UI thread. It doubles as the evaluator's
    /// <see cref="StepPacer"/> — the model reads <see cref="RunAnimator.Pace"/> from here.
    /// </summary>
    public RunAnimator EnsureAnimator()
    {
        if (_run is null)
        {
            _run = new RunAnimator(DispatcherQueue, Invalidate);
            _run.Attach(_renderer);
            _run.SetReducedMotion(!AnimationsEnabled());
        }

        return _run;
    }

    private static bool AnimationsEnabled()
    {
        try
        {
            return new Windows.UI.ViewManagement.UISettings().AnimationsEnabled;
        }
        catch
        {
            return true;
        }
    }

    public void SetGraph(RuleGraph graph)
    {
        _renderer.SetGraph(graph);
        _framed = false;
        Invalidate();
    }

    /// <summary>Re-frame the whole graph in the viewport (keyboard F).</summary>
    public void FrameGraph()
    {
        if (_renderer.Layout is { } layout && _viewport.Width > 0)
        {
            Camera.Fit(layout.Bounds, _viewport, InitialFitMargin);
            Invalidate();
        }
    }

    protected override void RenderOverride(SKCanvas canvas, Size area)
    {
        _viewport = new SKSize((float)area.Width, (float)area.Height);

        if (!_framed && _renderer.Layout is { } layout && _viewport.Width > 0)
        {
            Camera.Fit(layout.Bounds, _viewport, InitialFitMargin);
            _framed = true;
        }

        _renderer.Render(canvas, _viewport, Camera, _run);
    }

    /// <summary>Clear run visuals (called on case switch / run start).</summary>
    public void ResetRun() => _run?.Reset();

    private void OnKeyDown(object sender, KeyRoutedEventArgs e)
    {
        var center = new SKPoint(_viewport.Width / 2f, _viewport.Height / 2f);
        var handled = true;

        switch (e.Key)
        {
            case VirtualKey.Add or (VirtualKey)0xBB: // '+' / '='
                Camera.ZoomAt(center, KeyZoomInFactor);
                break;
            case VirtualKey.Subtract or (VirtualKey)0xBD: // '-'
                Camera.ZoomAt(center, KeyZoomOutFactor);
                break;
            case VirtualKey.Left:
                Camera.Pan(KeyPanStep, 0);
                break;
            case VirtualKey.Right:
                Camera.Pan(-KeyPanStep, 0);
                break;
            case VirtualKey.Up:
                Camera.Pan(0, KeyPanStep);
                break;
            case VirtualKey.Down:
                Camera.Pan(0, -KeyPanStep);
                break;
            case VirtualKey.F:
                FrameGraph();
                break;
            default:
                handled = false;
                break;
        }

        if (handled)
        {
            Invalidate();
            e.Handled = true;
        }
    }

    private void OnPointerPressed(object sender, PointerRoutedEventArgs e)
    {
        Focus(FocusState.Pointer);

        var position = e.GetCurrentPoint(this).Position;

        // Drag on a node is a no-op in v1 (Phase B: move); pan only from empty canvas.
        if (_renderer.Graph is { } graph && _renderer.Layout is { } layout)
        {
            var world = Camera.WorldFromScreen(new SKPoint((float)position.X, (float)position.Y));
            if (GraphHitTester.HitNode(graph, layout, world) is not null)
            {
                return;
            }
        }

        _isPanning = true;
        _lastPointer = position;
        ProtectedCursor = InputSystemCursor.Create(InputSystemCursorShape.SizeAll);
        CapturePointer(e.Pointer);
        e.Handled = true;
    }

    private void OnPointerMoved(object sender, PointerRoutedEventArgs e)
    {
        if (!_isPanning)
        {
            return;
        }

        var position = e.GetCurrentPoint(this).Position;
        Camera.Pan((float)(position.X - _lastPointer.X), (float)(position.Y - _lastPointer.Y));
        _lastPointer = position;
        Invalidate();
        e.Handled = true;
    }

    private void OnPointerReleased(object sender, PointerRoutedEventArgs e)
    {
        if (_isPanning)
        {
            _isPanning = false;
            ProtectedCursor = null;
            ReleasePointerCapture(e.Pointer);
            e.Handled = true;
        }
    }

    private void OnPointerWheelChanged(object sender, PointerRoutedEventArgs e)
    {
        var point = e.GetCurrentPoint(this);
        var factor = point.Properties.MouseWheelDelta > 0 ? WheelZoomInFactor : WheelZoomOutFactor;
        Camera.ZoomAt(new SKPoint((float)point.Position.X, (float)point.Position.Y), factor);
        Invalidate();
        e.Handled = true;
    }

    private void ResolvePalette()
    {
        var dark = ActualTheme != ElementTheme.Light;
        _renderer.Theme.Apply(ResolvePalette(dark));
        Invalidate();
    }

    /// <summary>
    /// Canvas semantic colors live in a plain root-level merged dictionary
    /// (custom theme-dictionary keys are unreliable) with Dark/Light suffixes,
    /// re-resolved here on ActualThemeChanged. Falls back to built-in palettes.
    /// </summary>
    private static CanvasPalette ResolvePalette(bool dark)
    {
        var fallback = dark ? CanvasPalette.Dark : CanvasPalette.Light;
        var suffix = dark ? "Dark" : "Light";
        var resources = Application.Current?.Resources;
        if (resources is null)
        {
            return fallback;
        }

        return new CanvasPalette(
            Lookup("CanvasBackground", fallback.Background),
            Lookup("CanvasInk", fallback.Ink),
            Lookup("CanvasMuted", fallback.Muted),
            Lookup("CanvasSurface", fallback.Surface),
            Lookup("CanvasAccent", fallback.Accent),
            Lookup("CanvasPass", fallback.Pass),
            Lookup("CanvasFail", fallback.Fail),
            Lookup("CanvasReview", fallback.Review));

        SKColor Lookup(string key, SKColor fallbackColor)
            => resources.TryGetValue(key + suffix, out var value) && value is Windows.UI.Color color
                ? new SKColor(color.R, color.G, color.B, color.A)
                : fallbackColor;
    }
}
