using System.Collections.Immutable;
using PolicyStudio.Models;
using SkiaSharp;

namespace PolicyStudio.Rendering;

/// <summary>World-unit constants from the validated prototype.</summary>
public static class GraphGeometry
{
    public const float LayerGap = 220f;
    // Vertical center-to-center gap between siblings in a layer. 132 keeps ≥28px clear
    // between the outcome nodes (Auto-Approve / Manual Review / Decline) so their labels
    // don't crowd, while staying compact enough that Fit doesn't shrink the graph.
    public const float SiblingGap = 132f;

    public const float StartWidth = 130f;
    public const float StartHeight = 44f;
    public const float StartRadius = 22f;

    public const float ConditionWidth = 150f;
    public const float ConditionHeight = 76f;

    public const float OutcomeWidth = 130f;
    public const float OutcomeHeight = 46f;
    public const float OutcomeRadius = 8f;

    public static SKSize SizeFor(NodeKind kind) => kind switch
    {
        NodeKind.Start => new SKSize(StartWidth, StartHeight),
        NodeKind.Condition => new SKSize(ConditionWidth, ConditionHeight),
        _ => new SKSize(OutcomeWidth, OutcomeHeight),
    };

    public static SKRect RectFor(NodeKind kind, SKPoint center)
    {
        var size = SizeFor(kind);
        return SKRect.Create(center.X - size.Width / 2f, center.Y - size.Height / 2f, size.Width, size.Height);
    }
}

public sealed class GraphLayoutResult
{
    public GraphLayoutResult(
        IReadOnlyDictionary<NodeId, SKPoint> centers,
        IReadOnlyDictionary<NodeId, int> layers,
        SKRect bounds)
    {
        Centers = centers;
        Layers = layers;
        Bounds = bounds;
    }

    public IReadOnlyDictionary<NodeId, SKPoint> Centers { get; }

    public IReadOnlyDictionary<NodeId, int> Layers { get; }

    /// <summary>World-space union of all node rects.</summary>
    public SKRect Bounds { get; }
}

/// <summary>
/// Pure layered left→right DAG layout: layer = longest path from Start,
/// x = layer * LayerGap, siblings stacked vertically around 0 at SiblingGap.
/// </summary>
public static class GraphLayout
{
    public static GraphLayoutResult Arrange(RuleGraph graph)
    {
        var layers = new Dictionary<NodeId, int>(graph.Nodes.Length);
        foreach (var node in graph.Nodes)
        {
            layers[node.Id] = 0;
        }

        // Longest-path layering by relaxation; a DAG with N nodes settles in <= N passes.
        for (var pass = 0; pass < graph.Nodes.Length; pass++)
        {
            var changed = false;
            foreach (var edge in graph.Edges)
            {
                if (layers.TryGetValue(edge.From, out var fromLayer) &&
                    layers.TryGetValue(edge.To, out var toLayer) &&
                    fromLayer + 1 > toLayer)
                {
                    layers[edge.To] = fromLayer + 1;
                    changed = true;
                }
            }

            if (!changed)
            {
                break;
            }
        }

        // Group nodes per layer preserving Nodes order for determinism.
        var byLayer = new Dictionary<int, List<RuleNode>>();
        foreach (var node in graph.Nodes)
        {
            var layer = layers[node.Id];
            if (!byLayer.TryGetValue(layer, out var list))
            {
                byLayer[layer] = list = new List<RuleNode>();
            }

            list.Add(node);
        }

        var centers = new Dictionary<NodeId, SKPoint>(graph.Nodes.Length);
        var bounds = SKRect.Empty;
        var first = true;
        foreach (var (layer, nodes) in byLayer)
        {
            for (var i = 0; i < nodes.Count; i++)
            {
                var center = new SKPoint(
                    layer * GraphGeometry.LayerGap,
                    (i - (nodes.Count - 1) / 2f) * GraphGeometry.SiblingGap);
                centers[nodes[i].Id] = center;

                var rect = GraphGeometry.RectFor(nodes[i].Kind, center);
                if (first)
                {
                    bounds = rect;
                    first = false;
                }
                else
                {
                    bounds = SKRect.Union(bounds, rect);
                }
            }
        }

        return new GraphLayoutResult(centers, layers, bounds);
    }
}
