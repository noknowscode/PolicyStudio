using System.Collections.Immutable;
using System.Linq;
using Uno.Extensions.Reactive;

namespace PolicyStudio.Models;

/// <summary>Immutable rule DAG. The whole document is a record — MVUX-friendly.</summary>
[ReactiveBindable(false)]
public sealed record RuleGraph(ImmutableArray<RuleNode> Nodes, ImmutableArray<RuleEdge> Edges)
{
    public RuleNode StartNode => Nodes.First(n => n.Kind == NodeKind.Start);

    public RuleNode? FindNode(NodeId id)
    {
        foreach (var node in Nodes)
        {
            if (node.Id == id)
            {
                return node;
            }
        }

        return null;
    }

    public RuleEdge? FindEdge(NodeId from, bool? whenPass)
    {
        foreach (var edge in Edges)
        {
            if (edge.From == from && edge.WhenPass == whenPass)
            {
                return edge;
            }
        }

        return null;
    }
}
