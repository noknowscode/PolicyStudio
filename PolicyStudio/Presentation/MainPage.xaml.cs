using PolicyStudio.Rendering;

namespace PolicyStudio.Presentation;

public sealed partial class MainPage : Page
{
    private readonly GraphCanvas? _canvas;
    private readonly IRuleCatalogService _catalog;

    public MainPage()
    {
        this.InitializeComponent();

        _canvas = GraphCanvas.TryCreate();
        if (_canvas is not null)
        {
            CanvasHost.Child = _canvas;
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
        // Pacer is null until step 5 wires the RunAnimator (instant audit for now).
        DataContext = new RuleGraphViewModel(_catalog, evaluator, Pacer: null);

        Loaded += OnLoaded;
    }

    private async void OnLoaded(object sender, RoutedEventArgs e)
    {
        // The canvas takes the graph straight from the (seeded, singleton) catalog;
        // the MVUX Graph feed drives the FeedView load/error overlay with the same data.
        if (_canvas is not null && _canvas.Graph is null)
        {
            _canvas.SetGraph(await _catalog.LoadGraph(CancellationToken.None));
        }
    }

    private void OnCaseSelectionChanged(object sender, Uno.Toolkit.UI.TabBarSelectionChangedEventArgs e)
    {
        // Two-way SelectedItem already wrote the state; this resets the previous run.
        if (DataContext is RuleGraphViewModel vm && vm.ClearTrail.CanExecute(null))
        {
            vm.ClearTrail.Execute(null);
        }
    }
}
