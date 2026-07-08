using PolicyStudio.Interaction;
using PolicyStudio.Models;
using PolicyStudio.Rendering;
using PolicyStudio.Services;
using SkiaSharp;
using Xunit;

namespace PolicyStudio.Tests;

public class GraphLayoutTests
{
    private static async Task<RuleGraph> LoadSeededGraphAsync()
        => await new RuleCatalogService().LoadGraph(CancellationToken.None);

    [Fact]
    public async Task SeededGraph_LayerAssignment_IsLongestPathFromStart()
    {
        var graph = await LoadSeededGraphAsync();

        var layout = GraphLayout.Arrange(graph);

        Assert.Equal(0, layout.Layers[RuleCatalogService.StartId]);
        Assert.Equal(1, layout.Layers[RuleCatalogService.AmountId]);
        Assert.Equal(2, layout.Layers[RuleCatalogService.PolicyId]);
        Assert.Equal(3, layout.Layers[RuleCatalogService.RiskId]);
        Assert.Equal(3, layout.Layers[RuleCatalogService.DeclineId]);
        Assert.Equal(4, layout.Layers[RuleCatalogService.ApproveId]);
        Assert.Equal(4, layout.Layers[RuleCatalogService.ReviewId]); // longest path wins over the direct amount→review edge
    }

    [Fact]
    public async Task SeededGraph_LayersMapToXPositions()
    {
        var graph = await LoadSeededGraphAsync();

        var layout = GraphLayout.Arrange(graph);

        foreach (var node in graph.Nodes)
        {
            Assert.Equal(layout.Layers[node.Id] * GraphGeometry.LayerGap, layout.Centers[node.Id].X);
        }
    }

    [Fact]
    public async Task SeededGraph_NoNodeRectsOverlap()
    {
        var graph = await LoadSeededGraphAsync();

        var layout = GraphLayout.Arrange(graph);

        for (var i = 0; i < graph.Nodes.Length; i++)
        {
            for (var j = i + 1; j < graph.Nodes.Length; j++)
            {
                var a = GraphGeometry.RectFor(graph.Nodes[i].Kind, layout.Centers[graph.Nodes[i].Id]);
                var b = GraphGeometry.RectFor(graph.Nodes[j].Kind, layout.Centers[graph.Nodes[j].Id]);
                Assert.False(a.IntersectsWith(b), $"{graph.Nodes[i].Id} overlaps {graph.Nodes[j].Id}");
            }
        }
    }

    [Fact]
    public async Task SeededGraph_BoundsCoverEveryNodeRect()
    {
        var graph = await LoadSeededGraphAsync();

        var layout = GraphLayout.Arrange(graph);

        foreach (var node in graph.Nodes)
        {
            var rect = GraphGeometry.RectFor(node.Kind, layout.Centers[node.Id]);
            Assert.True(layout.Bounds.Contains(rect), $"bounds do not contain {node.Id}");
        }
    }
}

public class CameraTests
{
    [Fact]
    public void ScreenWorldRoundTrip_IsIdentity()
    {
        var camera = new Camera();
        camera.Pan(123.4f, -56.7f);
        camera.ZoomAt(new SKPoint(200, 150), 1.6f);

        var world = new SKPoint(310.5f, -42.25f);
        var roundTripped = camera.WorldFromScreen(camera.ScreenFromWorld(world));

        Assert.Equal(world.X, roundTripped.X, 3);
        Assert.Equal(world.Y, roundTripped.Y, 3);
    }

    [Fact]
    public void ZoomAt_KeepsTheAnchorWorldPointFixed()
    {
        var camera = new Camera();
        var anchor = new SKPoint(400, 300);
        var worldBefore = camera.WorldFromScreen(anchor);

        camera.ZoomAt(anchor, 1.5f);

        var worldAfter = camera.WorldFromScreen(anchor);
        Assert.Equal(worldBefore.X, worldAfter.X, 3);
        Assert.Equal(worldBefore.Y, worldAfter.Y, 3);
    }

    [Fact]
    public void Zoom_IsClampedToRange()
    {
        var camera = new Camera();
        var anchor = new SKPoint(0, 0);

        camera.ZoomAt(anchor, 100f);
        Assert.Equal(Camera.MaxZoom, camera.Zoom);

        camera.ZoomAt(anchor, 0.0001f);
        Assert.Equal(Camera.MinZoom, camera.Zoom);
    }

    [Fact]
    public void Fit_CentersBounds_AtPreferredZoom_WhenItFits()
    {
        var camera = new Camera();
        var bounds = SKRect.Create(0, -200, 900, 400);
        var viewport = new SKSize(1280, 800);

        camera.Fit(bounds, viewport);

        Assert.Equal(Camera.InitialZoom, camera.Zoom);
        var screenCenter = camera.ScreenFromWorld(new SKPoint(bounds.MidX, bounds.MidY));
        Assert.Equal(viewport.Width / 2f, screenCenter.X, 2);
        Assert.Equal(viewport.Height / 2f, screenCenter.Y, 2);
    }

    [Fact]
    public void Fit_ShrinksBelowPreferredZoom_ToKeepTheMargin()
    {
        var camera = new Camera();
        var bounds = SKRect.Create(0, 0, 1500, 500);
        var viewport = new SKSize(1000, 700);

        camera.Fit(bounds, viewport);

        // (1000 - 80) / 1500 = 0.6133… (still >= MinZoom)
        Assert.Equal(920f / 1500f, camera.Zoom, 3);
        var left = camera.ScreenFromWorld(new SKPoint(bounds.Left, bounds.MidY));
        Assert.True(left.X >= Camera.FitMargin - 0.01f);
    }
}

public class GraphHitTesterTests
{
    [Fact]
    public async Task HitNode_FindsRectAndDiamondShapes_AndMissesGaps()
    {
        var graph = await new RuleCatalogService().LoadGraph(CancellationToken.None);
        var layout = GraphLayout.Arrange(graph);

        var startCenter = layout.Centers[RuleCatalogService.StartId];
        Assert.Equal(RuleCatalogService.StartId, GraphHitTester.HitNode(graph, layout, startCenter)!.Id);

        var amountCenter = layout.Centers[RuleCatalogService.AmountId];
        Assert.Equal(RuleCatalogService.AmountId, GraphHitTester.HitNode(graph, layout, amountCenter)!.Id);

        // Diamond corner region: inside the bounding box but outside the diamond.
        var corner = new SKPoint(
            amountCenter.X - GraphGeometry.ConditionWidth / 2f + 4f,
            amountCenter.Y - GraphGeometry.ConditionHeight / 2f + 4f);
        Assert.Null(GraphHitTester.HitNode(graph, layout, corner));

        // Empty space between layers.
        var gap = new SKPoint(startCenter.X + GraphGeometry.LayerGap / 2f, startCenter.Y + 90f);
        Assert.Null(GraphHitTester.HitNode(graph, layout, gap));
    }
}
