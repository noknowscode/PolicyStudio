using System;
using System.Collections.Generic;
using PolicyStudio.Interaction;
using PolicyStudio.Models;
using SkiaSharp;

// SkiaSharp 4 marks in-place SKPath mutation (MoveTo/LineTo/CubicTo/AddArc/Close) obsolete in
// favor of SKPathBuilder. We deliberately reuse a single mutable _scratchPath across frames and
// build edge paths once; SKPathBuilder would allocate a fresh SKPath per call and violate the
// no-allocation-in-RenderOverride rule. Suppress the obsolete warning for this file only.
#pragma warning disable CS0618

namespace PolicyStudio.Rendering;

/// <summary>
/// Draws the rule graph. Owns cached edge geometry (SKPaths rebuilt only on graph
/// change) and a reusable scratch path. Paint order: dot grid → edges (+labels)
/// → nodes (+labels). Render() runs on the render thread: no allocations.
/// </summary>
public sealed class GraphRenderer : IDisposable
{
    private sealed class EdgeGeometry
    {
        public required RuleEdge Edge { get; init; }

        public required SKPath Path { get; init; }

        // Cubic control points (same curve the SKPath draws) so the run token can be
        // sampled along the exact edge geometry rather than a straight chord.
        public SKPoint C1 { get; init; }

        public SKPoint C2 { get; init; }

        public string? Label { get; init; }

        public SKPoint LabelPos { get; init; }

        public SKPoint ArrowA { get; init; }

        public SKPoint ArrowB { get; init; }

        public SKPoint ArrowTip { get; init; }
    }

    private const float ArrowLength = 9f;
    private const float ArrowHalfWidth = 4.5f;

    private readonly List<EdgeGeometry> _edges = new();
    private readonly SKPath _scratchPath = new();

    public GraphTheme Theme { get; } = new();

    public RuleGraph? Graph { get; private set; }

    public GraphLayoutResult? Layout { get; private set; }

    public void SetGraph(RuleGraph graph)
    {
        Graph = graph;
        Layout = GraphLayout.Arrange(graph);
        RebuildEdgeGeometry(graph, Layout);
    }

    /// <summary>
    /// Cubic control points of the edge From→To, so the run token can follow the exact
    /// same curve the edge draws (endpoints are the node-boundary points the animator
    /// already resolves). Allocation-free: reads cached geometry, no path allocation.
    /// </summary>
    public bool TryGetEdgeControls(NodeId from, NodeId to, out SKPoint c1, out SKPoint c2)
    {
        foreach (var geo in _edges)
        {
            if (geo.Edge.From == from && geo.Edge.To == to)
            {
                c1 = geo.C1;
                c2 = geo.C2;
                return true;
            }
        }

        c1 = default;
        c2 = default;
        return false;
    }

    /// <summary>Evaluate a cubic Bézier at t. Shared with the run animator (token path).</summary>
    internal static SKPoint CubicAt(SKPoint p0, SKPoint c1, SKPoint c2, SKPoint p3, float t)
        => CubicPoint(p0, c1, c2, p3, t);

    public void Render(SKCanvas canvas, SKSize viewport, Camera camera, RunAnimator? run = null)
    {
        canvas.Clear(Theme.Palette.Background);

        if (Graph is null || Layout is null)
        {
            return;
        }

        canvas.Save();
        canvas.Concat(camera.Matrix);

        DrawDotGrid(canvas, viewport, camera);

        foreach (var geo in _edges)
        {
            var active = run is not null && run.State.IsEdgeActive(geo.Edge.From, geo.Edge.To);
            canvas.DrawPath(geo.Path, active ? Theme.EdgeActivePaint : Theme.EdgePaint);
            DrawArrow(canvas, geo, active ? Theme.EdgeActivePaint : Theme.ArrowPaint);
            if (geo.Label is not null)
            {
                DrawEdgeLabel(canvas, geo);
            }
        }

        foreach (var node in Graph.Nodes)
        {
            if (Layout.Centers.TryGetValue(node.Id, out var center))
            {
                DrawNode(canvas, node, center, run);
            }
        }

        if (run is not null)
        {
            DrawRunOverlay(canvas, run);
        }

        canvas.Restore();
    }

    private void DrawRunOverlay(SKCanvas canvas, RunAnimator run)
    {
        if (run.ShowSpinner)
        {
            // Arc spinner at the target node's top-right corner, 4.2 rad span.
            const float radius = 12f;
            var center = new SKPoint(run.SpinnerCenter.X + GraphGeometry.ConditionWidth / 2f - 6f, run.SpinnerCenter.Y - GraphGeometry.ConditionHeight / 2f + 6f);
            _scratchPath.Reset();
            var rect = new SKRect(center.X - radius, center.Y - radius, center.X + radius, center.Y + radius);
            _scratchPath.AddArc(rect, run.SpinnerSweepStartDeg, 4.2f * 180f / MathF.PI);
            canvas.DrawPath(_scratchPath, Theme.SpinnerPaint);
        }

        if (run.BadgeNode is { } badgeId && Layout!.Centers.TryGetValue(badgeId, out var badgeCenter) && run.BadgeScale > 0.001f)
        {
            DrawBadge(canvas, badgeCenter, run.BadgeStatus, run.BadgeScale);
        }

        if (run.HasToken)
        {
            canvas.DrawCircle(run.TokenWorld, 7f * 1.35f, Theme.TokenHaloPaint);
            canvas.DrawCircle(run.TokenWorld, 7f, Theme.TokenPaint);
        }
    }

    private void DrawBadge(SKCanvas canvas, SKPoint nodeCenter, NodeRunStatus status, float scale)
    {
        var badgeCenter = new SKPoint(nodeCenter.X + 60f, nodeCenter.Y - 26f);
        var radius = 9f * scale;
        var paint = status switch
        {
            NodeRunStatus.Pass => Theme.PassPaint,
            NodeRunStatus.Fail => Theme.FailPaint,
            NodeRunStatus.Error => Theme.ReviewPaint,
            _ => Theme.AccentTextPaint,
        };
        canvas.DrawCircle(badgeCenter, radius, paint);

        var glyph = status switch
        {
            NodeRunStatus.Pass => "✓",
            NodeRunStatus.Fail => "✕",
            NodeRunStatus.Error => "!",
            _ => "•",
        };
        var metrics = Theme.BadgeFont.Metrics;
        canvas.DrawText(glyph, badgeCenter.X, badgeCenter.Y - (metrics.Ascent + metrics.Descent) / 2f, SKTextAlign.Center, Theme.BadgeFont, Theme.BadgeTextPaint);
    }

    public void Dispose()
    {
        ClearEdgeGeometry();
        _scratchPath.Dispose();
        Theme.Dispose();
    }

    private void RebuildEdgeGeometry(RuleGraph graph, GraphLayoutResult layout)
    {
        ClearEdgeGeometry();

        foreach (var edge in graph.Edges)
        {
            if (!layout.Centers.TryGetValue(edge.From, out var fromCenter) ||
                !layout.Centers.TryGetValue(edge.To, out var toCenter))
            {
                continue;
            }

            var fromNode = graph.FindNode(edge.From);
            var toNode = graph.FindNode(edge.To);
            if (fromNode is null || toNode is null)
            {
                continue;
            }

            // Left→right layout: leave the right side of From, enter the left side of To.
            var p0 = new SKPoint(fromCenter.X + GraphGeometry.SizeFor(fromNode.Kind).Width / 2f, fromCenter.Y);
            var p3 = new SKPoint(toCenter.X - GraphGeometry.SizeFor(toNode.Kind).Width / 2f, toCenter.Y);

            // Cubic Bézier with midpoint control points (prototype-validated).
            var midX = (p0.X + p3.X) / 2f;
            var c1 = new SKPoint(midX, p0.Y);
            var c2 = new SKPoint(midX, p3.Y);

            var path = new SKPath();
            path.MoveTo(p0);
            path.CubicTo(c1, c2, p3);

            // Arrowhead from the t=0.92 tangent.
            var nearTip = CubicPoint(p0, c1, c2, p3, 0.92f);
            var dir = Normalize(new SKPoint(p3.X - nearTip.X, p3.Y - nearTip.Y));
            var basePoint = new SKPoint(p3.X - dir.X * ArrowLength, p3.Y - dir.Y * ArrowLength);
            var normal = new SKPoint(-dir.Y, dir.X);

            var mid = CubicPoint(p0, c1, c2, p3, 0.5f);

            _edges.Add(new EdgeGeometry
            {
                Edge = edge,
                Path = path,
                C1 = c1,
                C2 = c2,
                Label = edge.WhenPass switch { true => "yes", false => "no", null => null },
                LabelPos = new SKPoint(mid.X, mid.Y - 8f),
                ArrowTip = p3,
                ArrowA = new SKPoint(basePoint.X + normal.X * ArrowHalfWidth, basePoint.Y + normal.Y * ArrowHalfWidth),
                ArrowB = new SKPoint(basePoint.X - normal.X * ArrowHalfWidth, basePoint.Y - normal.Y * ArrowHalfWidth),
            });
        }
    }

    private void ClearEdgeGeometry()
    {
        foreach (var geo in _edges)
        {
            geo.Path.Dispose();
        }

        _edges.Clear();
    }

    private void DrawDotGrid(SKCanvas canvas, SKSize viewport, Camera camera)
    {
        var topLeft = camera.WorldFromScreen(new SKPoint(0, 0));
        var bottomRight = camera.WorldFromScreen(new SKPoint(viewport.Width, viewport.Height));

        var startX = MathF.Floor(topLeft.X / GraphTheme.DotGridSpacing) * GraphTheme.DotGridSpacing;
        var startY = MathF.Floor(topLeft.Y / GraphTheme.DotGridSpacing) * GraphTheme.DotGridSpacing;

        for (var x = startX; x <= bottomRight.X; x += GraphTheme.DotGridSpacing)
        {
            for (var y = startY; y <= bottomRight.Y; y += GraphTheme.DotGridSpacing)
            {
                canvas.DrawCircle(x, y, GraphTheme.DotRadius, Theme.DotPaint);
            }
        }
    }

    // Yes/no edge label on an opaque chip so it reads over the edge line; yes = pass green,
    // no = fail red. Chip color and both text paints are cached on the theme.
    private void DrawEdgeLabel(SKCanvas canvas, EdgeGeometry geo)
    {
        var label = geo.Label!;
        var font = Theme.EdgeFont;
        var textPaint = geo.Edge.WhenPass == true ? Theme.PassPaint : Theme.FailPaint;
        var width = font.MeasureText(label);
        var metrics = font.Metrics;
        const float padX = 5f;
        const float padY = 2f;
        var cx = geo.LabelPos.X;
        var baseline = geo.LabelPos.Y;
        var chip = new SKRect(
            cx - width / 2f - padX,
            baseline + metrics.Ascent - padY,
            cx + width / 2f + padX,
            baseline + metrics.Descent + padY);
        canvas.DrawRoundRect(chip, 4f, 4f, Theme.EdgeChipPaint);
        canvas.DrawText(label, cx, baseline, SKTextAlign.Center, font, textPaint);
    }

    private void DrawArrow(SKCanvas canvas, EdgeGeometry geo, SKPaint paint)
    {
        _scratchPath.Reset();
        _scratchPath.MoveTo(geo.ArrowTip);
        _scratchPath.LineTo(geo.ArrowA);
        _scratchPath.LineTo(geo.ArrowB);
        _scratchPath.Close();
        canvas.DrawPath(_scratchPath, paint);
    }

    private void DrawNode(SKCanvas canvas, RuleNode node, SKPoint rawCenter, RunAnimator? run)
    {
        var status = run?.State.StatusOf(node.Id) ?? NodeRunStatus.None;

        // Fail shake: horizontal offset applied while the shake is in flight.
        var center = rawCenter;
        if (run is not null && run.ShakeNode is { } shakeId && shakeId == node.Id)
        {
            center = new SKPoint(rawCenter.X + run.ShakeOffsetX, rawCenter.Y);
        }

        var rect = GraphGeometry.RectFor(node.Kind, center);
        var strokePaint = StrokePaintForStatus(status);

        switch (node.Kind)
        {
            case NodeKind.Start:
                canvas.DrawRoundRect(rect, GraphGeometry.StartRadius, GraphGeometry.StartRadius, Theme.NodeShadowPaint);
                canvas.DrawRoundRect(rect, GraphGeometry.StartRadius, GraphGeometry.StartRadius, strokePaint);
                break;

            case NodeKind.Condition:
                _scratchPath.Reset();
                _scratchPath.MoveTo(center.X, rect.Top);
                _scratchPath.LineTo(rect.Right, center.Y);
                _scratchPath.LineTo(center.X, rect.Bottom);
                _scratchPath.LineTo(rect.Left, center.Y);
                _scratchPath.Close();
                canvas.DrawPath(_scratchPath, Theme.NodeShadowPaint);
                canvas.DrawPath(_scratchPath, strokePaint);
                break;

            default:
                canvas.DrawRoundRect(rect, GraphGeometry.OutcomeRadius, GraphGeometry.OutcomeRadius, Theme.NodeShadowPaint);
                canvas.DrawRoundRect(rect, GraphGeometry.OutcomeRadius, GraphGeometry.OutcomeRadius, strokePaint);
                break;
        }

        // Decision stamp overlay on the decided outcome node.
        if (run is not null && run.StampNode is { } stampId && stampId == node.Id)
        {
            var accent = Theme.StampFillPaint;
            accent.Color = Theme.Palette.Accent.WithAlpha((byte)(run.StampFillAlpha * 255));
            canvas.Save();
            canvas.Scale(run.StampScale, run.StampScale, center.X, center.Y);
            canvas.DrawRoundRect(rect, GraphGeometry.OutcomeRadius, GraphGeometry.OutcomeRadius, accent);
            canvas.DrawRoundRect(rect, GraphGeometry.OutcomeRadius, GraphGeometry.OutcomeRadius, Theme.EdgeActivePaint);
            canvas.Restore();
        }

        var metrics = Theme.NodeFont.Metrics;
        var baseline = center.Y - (metrics.Ascent + metrics.Descent) / 2f;
        canvas.DrawText(node.Label, center.X, baseline, SKTextAlign.Center, Theme.NodeFont, Theme.TextPaint);
    }

    private SKPaint StrokePaintForStatus(NodeRunStatus status)
    {
        if (status == NodeRunStatus.None)
        {
            return Theme.NodeStrokePaint;
        }

        Theme.StatusStrokePaint.Color = status switch
        {
            NodeRunStatus.Pass => Theme.Palette.Pass,
            NodeRunStatus.Fail => Theme.Palette.Fail,
            NodeRunStatus.Error => Theme.Palette.Review,
            NodeRunStatus.Decided => Theme.Palette.Accent,
            _ => Theme.Palette.Ink,
        };
        return Theme.StatusStrokePaint;
    }

    private static SKPoint CubicPoint(SKPoint p0, SKPoint c1, SKPoint c2, SKPoint p3, float t)
    {
        var u = 1f - t;
        var x = u * u * u * p0.X + 3f * u * u * t * c1.X + 3f * u * t * t * c2.X + t * t * t * p3.X;
        var y = u * u * u * p0.Y + 3f * u * u * t * c1.Y + 3f * u * t * t * c2.Y + t * t * t * p3.Y;
        return new SKPoint(x, y);
    }

    private static SKPoint Normalize(SKPoint v)
    {
        var len = MathF.Sqrt(v.X * v.X + v.Y * v.Y);
        return len < 1e-5f ? new SKPoint(1, 0) : new SKPoint(v.X / len, v.Y / len);
    }
}
