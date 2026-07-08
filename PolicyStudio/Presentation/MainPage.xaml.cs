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
    }
}
