using Uno.Extensions.Reactive;

namespace PolicyStudio.Models;

/// <summary>
/// Directed edge. <paramref name="WhenPass"/> selects the branch taken from a condition
/// (true = yes branch, false = no branch); null for the unconditional edge out of Start.
/// </summary>
[ReactiveBindable(false)]
public sealed record RuleEdge(NodeId From, NodeId To, bool? WhenPass = null);
