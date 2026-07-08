using PolicyStudio.Rendering;
using PolicyStudio.Services;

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

    private void OnCaseSelectionChanged(object sender, Uno.Toolkit.UI.TabBarSelectionChangedEventArgs e)
    {
        _canvas?.ResetRun();

        // Two-way SelectedItem already wrote the state; this resets the previous run's trail.
        if (DataContext is RuleGraphViewModel vm && vm.ClearTrail.CanExecute(null))
        {
            vm.ClearTrail.Execute(null);
        }
    }
}
