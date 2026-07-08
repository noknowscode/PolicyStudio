using SkiaSharp;
using Uno.WinUI.Graphics2DSK;
using Windows.Foundation;

namespace PolicyStudio.Rendering;

/// <summary>
/// Skia surface hosting the rule graph. Subclass of <see cref="SKCanvasElement"/>;
/// all drawing is delegated to a renderer (added in step 3) so this element owns
/// only invalidation and interaction plumbing. Instantiate via <see cref="TryCreate"/> —
/// the ctor throws on non-Skia targets.
/// </summary>
public sealed partial class GraphCanvas : SKCanvasElement
{
    /// <summary>Guarded factory: returns null where Skia rendering is not active.</summary>
    public static GraphCanvas? TryCreate()
        => IsSupportedOnCurrentPlatform() ? new GraphCanvas() : null;

    private GraphCanvas()
    {
    }

    protected override void RenderOverride(SKCanvas canvas, Size area)
    {
        // Step 3 delegates to GraphRenderer. No allocations here.
    }
}
