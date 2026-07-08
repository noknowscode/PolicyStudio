using Uno.Extensions.Reactive;

namespace PolicyStudio.Models;

/// <summary>
/// One hop of a test run: the token travels <paramref name="From"/> → <paramref name="To"/>.
/// <paramref name="Pass"/> is the evaluation result of the target condition
/// (null when the target is an outcome, or when <see cref="IsError"/>).
/// </summary>
[ReactiveBindable(false)]
public sealed record EvaluationStep(NodeId From, NodeId To, bool? Pass, string Detail)
{
    /// <summary>True when the target condition could not be evaluated (malformed rule).</summary>
    public bool IsError { get; init; }

    /// <summary>True when this step arrives at an outcome node (the decision).</summary>
    public bool IsDecision => Pass is null && !IsError;
}
