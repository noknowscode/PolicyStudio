using System;
using SkiaSharp;

namespace PolicyStudio.Interaction;

/// <summary>
/// Pan/zoom viewport transform. Transient render state — plain fields, deliberately
/// outside MVUX (same split as the prototype). screen = world * Zoom + Offset.
/// </summary>
public sealed class Camera
{
    public const float MinZoom = 0.5f;
    public const float MaxZoom = 2.2f;
    public const float InitialZoom = 0.9f;
    public const float FitMargin = 40f;

    public float Zoom { get; private set; } = 1f;

    public float OffsetX { get; private set; }

    public float OffsetY { get; private set; }

    public SKMatrix Matrix => SKMatrix.CreateScaleTranslation(Zoom, Zoom, OffsetX, OffsetY);

    public SKPoint ScreenFromWorld(SKPoint world)
        => new(world.X * Zoom + OffsetX, world.Y * Zoom + OffsetY);

    public SKPoint WorldFromScreen(SKPoint screen)
        => new((screen.X - OffsetX) / Zoom, (screen.Y - OffsetY) / Zoom);

    public void Pan(float dxScreen, float dyScreen)
    {
        OffsetX += dxScreen;
        OffsetY += dyScreen;
    }

    /// <summary>Zoom keeping the world point under <paramref name="screenAnchor"/> fixed.</summary>
    public void ZoomAt(SKPoint screenAnchor, float factor)
    {
        var anchorWorld = WorldFromScreen(screenAnchor);
        Zoom = Math.Clamp(Zoom * factor, MinZoom, MaxZoom);
        OffsetX = screenAnchor.X - anchorWorld.X * Zoom;
        OffsetY = screenAnchor.Y - anchorWorld.Y * Zoom;
    }

    /// <summary>
    /// Frame <paramref name="worldBounds"/> centered in the viewport at zoom ≤ 0.9,
    /// shrinking further only if needed to keep a 40 px margin.
    /// </summary>
    public void Fit(SKRect worldBounds, SKSize viewport, float margin = FitMargin, float preferredZoom = InitialZoom)
    {
        if (worldBounds.Width <= 0 || worldBounds.Height <= 0 || viewport.Width <= 0 || viewport.Height <= 0)
        {
            return;
        }

        var fitZoom = Math.Min(
            (viewport.Width - 2 * margin) / worldBounds.Width,
            (viewport.Height - 2 * margin) / worldBounds.Height);
        Zoom = Math.Clamp(Math.Min(preferredZoom, fitZoom), MinZoom, MaxZoom);
        OffsetX = viewport.Width / 2f - worldBounds.MidX * Zoom;
        OffsetY = viewport.Height / 2f - worldBounds.MidY * Zoom;
    }
}
