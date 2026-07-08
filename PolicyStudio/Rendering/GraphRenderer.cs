using System;
using System.Collections.Generic;
using PolicyStudio.Interaction;
using PolicyStudio.Models;
using SkiaSharp;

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

    public void Render(SKCanvas canvas, SKSize viewport, Camera camera)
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
            canvas.DrawPath(geo.Path, Theme.EdgePaint);
            DrawArrow(canvas, geo, Theme.ArrowPaint);
            if (geo.Label is not null)
            {
                canvas.DrawText(geo.Label, geo.LabelPos.X, geo.LabelPos.Y, SKTextAlign.Center, Theme.EdgeFont, Theme.MutedTextPaint);
            }
        }

        foreach (var node in Graph.Nodes)
        {
            if (Layout.Centers.TryGetValue(node.Id, out var center))
            {
                DrawNode(canvas, node, center);
            }
        }

        canvas.Restore();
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

    private void DrawArrow(SKCanvas canvas, EdgeGeometry geo, SKPaint paint)
    {
        _scratchPath.Reset();
        _scratchPath.MoveTo(geo.ArrowTip);
        _scratchPath.LineTo(geo.ArrowA);
        _scratchPath.LineTo(geo.ArrowB);
        _scratchPath.Close();
        canvas.DrawPath(_scratchPath, paint);
    }

    private void DrawNode(SKCanvas canvas, RuleNode node, SKPoint center)
    {
        var rect = GraphGeometry.RectFor(node.Kind, center);

        switch (node.Kind)
        {
            case NodeKind.Start:
                canvas.DrawRoundRect(rect, GraphGeometry.StartRadius, GraphGeometry.StartRadius, Theme.NodeFillPaint);
                canvas.DrawRoundRect(rect, GraphGeometry.StartRadius, GraphGeometry.StartRadius, Theme.NodeStrokePaint);
                break;

            case NodeKind.Condition:
                _scratchPath.Reset();
                _scratchPath.MoveTo(center.X, rect.Top);
                _scratchPath.LineTo(rect.Right, center.Y);
                _scratchPath.LineTo(center.X, rect.Bottom);
                _scratchPath.LineTo(rect.Left, center.Y);
                _scratchPath.Close();
                canvas.DrawPath(_scratchPath, Theme.NodeFillPaint);
                canvas.DrawPath(_scratchPath, Theme.NodeStrokePaint);
                break;

            default:
                canvas.DrawRoundRect(rect, GraphGeometry.OutcomeRadius, GraphGeometry.OutcomeRadius, Theme.NodeFillPaint);
                canvas.DrawRoundRect(rect, GraphGeometry.OutcomeRadius, GraphGeometry.OutcomeRadius, Theme.NodeStrokePaint);
                break;
        }

        var metrics = Theme.NodeFont.Metrics;
        var baseline = center.Y - (metrics.Ascent + metrics.Descent) / 2f;
        canvas.DrawText(node.Label, center.X, baseline, SKTextAlign.Center, Theme.NodeFont, Theme.TextPaint);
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
