using System;
using PolicyStudio.Models;
using PolicyStudio.Rendering;
using SkiaSharp;

namespace PolicyStudio.Interaction;

/// <summary>World-space hit testing. v1 uses it to suppress panning when dragging on a node.</summary>
public static class GraphHitTester
{
    public static RuleNode? HitNode(RuleGraph graph, GraphLayoutResult layout, SKPoint world)
    {
        // Later nodes draw on top; test in reverse.
        for (var i = graph.Nodes.Length - 1; i >= 0; i--)
        {
            var node = graph.Nodes[i];
            if (!layout.Centers.TryGetValue(node.Id, out var center))
            {
                continue;
            }

            if (node.Kind == NodeKind.Condition)
            {
                // Diamond: normalized manhattan distance from center.
                var half = GraphGeometry.SizeFor(node.Kind);
                var dx = Math.Abs(world.X - center.X) / (half.Width / 2f);
                var dy = Math.Abs(world.Y - center.Y) / (half.Height / 2f);
                if (dx + dy <= 1f)
                {
                    return node;
                }
            }
            else if (GraphGeometry.RectFor(node.Kind, center).Contains(world))
            {
                return node;
            }
        }

        return null;
    }
}
