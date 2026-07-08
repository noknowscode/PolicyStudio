using System;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Animation;
using PolicyStudio.Rendering;
using PolicyStudio.Services;
using Windows.Foundation;

namespace PolicyStudio.Presentation;

public sealed partial class MainPage : Page
{
    private readonly GraphCanvas? _canvas;
    private readonly IRuleCatalogService _catalog;

    public MainPage()
    {
        this.InitializeComponent();

        _canvas = GraphCanvas.TryCreate();
        StepPacer? pacer = null;

        if (_canvas is not null)
        {
            CanvasHost.Child = _canvas;
            pacer = _canvas.EnsureAnimator().Pace;
        }
        else
        {
            CanvasHost.Child = new TextBlock
            {
                Text = "The graph canvas requires a Skia rendering target.",
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
            };
        }

        var services = App.Services;
        _catalog = services?.GetService<IRuleCatalogService>() ?? new RuleCatalogService();
        var evaluator = services?.GetService<RuleEvaluator>() ?? new RuleEvaluator();

        // DataContext is the generated bindable ViewModel, never the model record.
        DataContext = new RuleGraphViewModel(_catalog, evaluator, pacer);

        Loaded += OnLoaded;
    }

    private async void OnLoaded(object sender, RoutedEventArgs e)
    {
        if (_canvas is not null && _canvas.Graph is null)
        {
            _canvas.SetGraph(await _catalog.LoadGraph(CancellationToken.None));
        }
    }

    private void OnRunClick(object sender, RoutedEventArgs e)
    {
        // Clear the previous run's canvas visuals; the bound Run command clears the audit trail.
        _canvas?.ResetRun();
    }

    // Tactile press: firm 0.96 scale on pointer-down, back to 1 on release, 120 ms on the house
    // ease-out cubic (0.23,1 0.32,1). Snaps straight to the target when animations are disabled.
    private void OnPrimaryPointerPressed(object sender, PointerRoutedEventArgs e) => AnimatePressScale((Button)sender, 0.96);

    private void OnPrimaryPointerReleased(object sender, PointerRoutedEventArgs e) => AnimatePressScale((Button)sender, 1.0);

    private static void AnimatePressScale(Button button, double target)
    {
        if (button.RenderTransform is not ScaleTransform scale)
        {
            scale = new ScaleTransform();
            button.RenderTransform = scale;
        }

        if (!AnimationsEnabled())
        {
            scale.ScaleX = scale.ScaleY = target;
            return;
        }

        var storyboard = new Storyboard();
        foreach (var property in new[] { "ScaleX", "ScaleY" })
        {
            var animation = new DoubleAnimationUsingKeyFrames { EnableDependentAnimation = true };
            animation.KeyFrames.Add(new SplineDoubleKeyFrame
            {
                KeyTime = KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(120)),
                Value = target,
                KeySpline = new KeySpline { ControlPoint1 = new Point(0.23, 1), ControlPoint2 = new Point(0.32, 1) },
            });
            Storyboard.SetTarget(animation, scale);
            Storyboard.SetTargetProperty(animation, property);
            storyboard.Children.Add(animation);
        }

        storyboard.Begin();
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

    private async void OnCaseSelectionChanged(object sender, Uno.Toolkit.UI.TabBarSelectionChangedEventArgs e)
    {
        _canvas?.ResetRun();

        // The generated bindable's Selected is a nested proxy with a private setter, so a
        // TabBar SelectedItem two-way binding can't write the chosen TestCase back into the
        // state. Push it into the model's state directly (this also clears the trail) so the
        // Run command — which reads `await Selected` — evaluates the case the user picked.
        if (sender is Uno.Toolkit.UI.TabBar { SelectedItem: TestCase testCase } &&
            DataContext is RuleGraphViewModel vm)
        {
            await vm.Model.SelectCase(testCase, CancellationToken.None);
        }
    }
}
