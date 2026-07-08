using System;
using SkiaSharp;

namespace PolicyStudio.Rendering;

/// <summary>Canvas semantic colors. State color is used only for evaluation results.</summary>
public sealed record CanvasPalette(
    SKColor Background,
    SKColor Ink,
    SKColor Muted,
    SKColor Surface,
    SKColor Accent,
    SKColor Pass,
    SKColor Fail,
    SKColor Review)
{
    public static readonly CanvasPalette Dark = new(
        Background: new SKColor(0x1B, 0x1D, 0x22),
        Ink: new SKColor(0xE8, 0xEA, 0xF0),
        Muted: new SKColor(0x8A, 0x8F, 0x9C),
        Surface: new SKColor(0x26, 0x2A, 0x33),
        Accent: new SKColor(0x4C, 0x9D, 0xFF),
        Pass: new SKColor(0x3F, 0xB9, 0x50),
        Fail: new SKColor(0xF8, 0x51, 0x49),
        Review: new SKColor(0xD2, 0x99, 0x22));

    public static readonly CanvasPalette Light = new(
        Background: new SKColor(0xF7, 0xF8, 0xFA),
        Ink: new SKColor(0x23, 0x26, 0x2E),
        Muted: new SKColor(0x7A, 0x80, 0x90),
        Surface: new SKColor(0xFF, 0xFF, 0xFF),
        Accent: new SKColor(0x2F, 0x7F, 0xDB),
        Pass: new SKColor(0x1A, 0x7F, 0x37),
        Fail: new SKColor(0xCF, 0x22, 0x2E),
        Review: new SKColor(0x9A, 0x67, 0x00));
}

/// <summary>
/// All paints/fonts the renderer uses — created once, recolored on theme change,
/// disposed with the owner. Never allocate these in RenderOverride.
/// </summary>
public sealed class GraphTheme : IDisposable
{
    public const float DotGridSpacing = 26f;
    public const float DotRadius = 0.7f; // 1.4 px dots
    public const byte DotAlphaLight = 51; // 20% ink — lifts presence on the pale light bg
    public const byte DotAlphaDark = 41; // 16% ink — keep quiet on dark
    public const float EdgeStrokeWidth = 1.4f;
    public const float EdgeActiveStrokeWidth = 2.4f;
    public const float NodeStrokeWidth = 1.4f; // hairline; depth carried by the cached drop shadow
    public const byte HairlineAlpha = 36; // ~0.14 ink — edge definition, not separation
    public const byte IdleEdgeAlpha = 115; // ~0.45 muted — quiet idle edges

    // Cached soft drop shadow behind nodes; rebuilt only on theme change (never per frame).
    private SKImageFilter? _nodeShadow;

    public CanvasPalette Palette { get; private set; } = CanvasPalette.Dark;

    public SKPaint DotPaint { get; } = new() { IsAntialias = true, Style = SKPaintStyle.Fill };

    public SKPaint EdgePaint { get; } = new() { IsAntialias = true, Style = SKPaintStyle.Stroke, StrokeWidth = EdgeStrokeWidth, StrokeCap = SKStrokeCap.Round };

    public SKPaint EdgeActivePaint { get; } = new() { IsAntialias = true, Style = SKPaintStyle.Stroke, StrokeWidth = EdgeActiveStrokeWidth, StrokeCap = SKStrokeCap.Round };

    public SKPaint ArrowPaint { get; } = new() { IsAntialias = true, Style = SKPaintStyle.Fill };

    public SKPaint NodeFillPaint { get; } = new() { IsAntialias = true, Style = SKPaintStyle.Fill };

    /// <summary>Surface fill that also casts the cached soft drop shadow (depth without a hard stroke).</summary>
    public SKPaint NodeShadowPaint { get; } = new() { IsAntialias = true, Style = SKPaintStyle.Fill };

    public SKPaint NodeStrokePaint { get; } = new() { IsAntialias = true, Style = SKPaintStyle.Stroke, StrokeWidth = NodeStrokeWidth };

    /// <summary>Opaque chip drawn behind a yes/no edge label so it reads over the edge line.</summary>
    public SKPaint EdgeChipPaint { get; } = new() { IsAntialias = true, Style = SKPaintStyle.Fill };

    /// <summary>Recolored per node to the current run-status color; stroke style.</summary>
    public SKPaint StatusStrokePaint { get; } = new() { IsAntialias = true, Style = SKPaintStyle.Stroke, StrokeWidth = 2.2f };

    public SKPaint TextPaint { get; } = new() { IsAntialias = true, Style = SKPaintStyle.Fill };

    public SKPaint MutedTextPaint { get; } = new() { IsAntialias = true, Style = SKPaintStyle.Fill };

    public SKPaint AccentTextPaint { get; } = new() { IsAntialias = true, Style = SKPaintStyle.Fill };

    public SKPaint PassPaint { get; } = new() { IsAntialias = true, Style = SKPaintStyle.Fill };

    public SKPaint FailPaint { get; } = new() { IsAntialias = true, Style = SKPaintStyle.Fill };

    public SKPaint ReviewPaint { get; } = new() { IsAntialias = true, Style = SKPaintStyle.Fill };

    public SKPaint BadgeTextPaint { get; } = new() { IsAntialias = true, Style = SKPaintStyle.Fill };

    public SKPaint SpinnerPaint { get; } = new() { IsAntialias = true, Style = SKPaintStyle.Stroke, StrokeWidth = 2.5f, StrokeCap = SKStrokeCap.Round };

    public SKPaint TokenPaint { get; } = new() { IsAntialias = true, Style = SKPaintStyle.Fill };

    public SKPaint TokenHaloPaint { get; } = new() { IsAntialias = true, Style = SKPaintStyle.Fill };

    public SKPaint StampFillPaint { get; } = new() { IsAntialias = true, Style = SKPaintStyle.Fill };

    public SKFont NodeFont { get; } = new(SKTypeface.FromFamilyName(
        "Segoe UI Variable",
        new SKFontStyle(SKFontStyleWeight.SemiBold, SKFontStyleWidth.Normal, SKFontStyleSlant.Upright)), 12f);

    public SKFont EdgeFont { get; } = new(SKTypeface.FromFamilyName("Cascadia Mono"), 10f);

    public SKFont BadgeFont { get; } = new(SKTypeface.FromFamilyName("Segoe UI Variable", SKFontStyle.Bold), 12f);

    public void Apply(CanvasPalette palette)
    {
        Palette = palette;

        // Light bg is near-white; use it to pick the theme-appropriate quiet alphas + shadow.
        var isLight = palette.Background.Red > 0x80;

        DotPaint.Color = palette.Ink.WithAlpha(isLight ? DotAlphaLight : DotAlphaDark);
        EdgePaint.Color = palette.Muted.WithAlpha(IdleEdgeAlpha);
        EdgeActivePaint.Color = palette.Accent;
        ArrowPaint.Color = palette.Muted.WithAlpha(IdleEdgeAlpha);
        NodeFillPaint.Color = palette.Surface;
        NodeShadowPaint.Color = palette.Surface;
        EdgeChipPaint.Color = palette.Background;
        NodeStrokePaint.Color = palette.Ink.WithAlpha(HairlineAlpha);
        StatusStrokePaint.Color = palette.Ink;

        // Rebuild the cached soft drop shadow for this theme (never inside RenderOverride).
        _nodeShadow?.Dispose();
        var shadow = SKColors.Black.WithAlpha(isLight ? (byte)36 : (byte)87); // 0.14 light / 0.34 dark
        _nodeShadow = SKImageFilter.CreateDropShadow(0f, 1.5f, 5f, 5f, shadow);
        NodeShadowPaint.ImageFilter = _nodeShadow;
        TextPaint.Color = palette.Ink;
        MutedTextPaint.Color = palette.Muted;
        AccentTextPaint.Color = palette.Accent;
        PassPaint.Color = palette.Pass;
        FailPaint.Color = palette.Fail;
        ReviewPaint.Color = palette.Review;
        BadgeTextPaint.Color = palette.Surface;
        SpinnerPaint.Color = palette.Accent;
        TokenPaint.Color = palette.Accent;
        TokenHaloPaint.Color = palette.Accent.WithAlpha(89); // 35% halo
        StampFillPaint.Color = palette.Accent.WithAlpha(36); // fill alpha 0.14
    }

    public void Dispose()
    {
        DotPaint.Dispose();
        EdgePaint.Dispose();
        EdgeActivePaint.Dispose();
        ArrowPaint.Dispose();
        NodeFillPaint.Dispose();
        NodeShadowPaint.Dispose();
        EdgeChipPaint.Dispose();
        NodeStrokePaint.Dispose();
        StatusStrokePaint.Dispose();
        TextPaint.Dispose();
        MutedTextPaint.Dispose();
        AccentTextPaint.Dispose();
        PassPaint.Dispose();
        FailPaint.Dispose();
        ReviewPaint.Dispose();
        BadgeTextPaint.Dispose();
        SpinnerPaint.Dispose();
        TokenPaint.Dispose();
        TokenHaloPaint.Dispose();
        StampFillPaint.Dispose();
        NodeFont.Dispose();
        EdgeFont.Dispose();
        BadgeFont.Dispose();
        _nodeShadow?.Dispose();
    }
}
