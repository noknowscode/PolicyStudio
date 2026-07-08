using PolicyStudio.Rendering;

namespace PolicyStudio.Presentation;

public sealed partial class MainPage : Page
{
    private readonly GraphCanvas? _canvas;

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

        Loaded += OnLoaded;
    }

    private async void OnLoaded(object sender, RoutedEventArgs e)
    {
        // Interim wiring for the static render; step 4 replaces this with the MVUX Graph feed.
        if (_canvas is not null && _canvas.Graph is null)
        {
            var catalog = App.Services?.GetService<IRuleCatalogService>() ?? new RuleCatalogService();
            _canvas.SetGraph(await catalog.LoadGraph(CancellationToken.None));
        }
    }
}
