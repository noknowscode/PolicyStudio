using System;
using Uno.Extensions.Reactive;

namespace PolicyStudio.Models;

/// <summary>
/// Strongly-typed node identifier. A plain readonly struct (not a record) so the MVUX
/// bindable generator does not emit a BindableNodeIdViewModel — it targets records, and
/// a record struct cannot carry [ReactiveBindable(false)] to opt out.
/// </summary>
public readonly struct NodeId : IEquatable<NodeId>
{
    public NodeId(string value) => Value = value;

    public string Value { get; }

    public bool Equals(NodeId other) => string.Equals(Value, other.Value, StringComparison.Ordinal);

    public override bool Equals(object? obj) => obj is NodeId other && Equals(other);

    public override int GetHashCode() => Value?.GetHashCode(StringComparison.Ordinal) ?? 0;

    public static bool operator ==(NodeId left, NodeId right) => left.Equals(right);

    public static bool operator !=(NodeId left, NodeId right) => !left.Equals(right);

    public override string ToString() => Value;
}

public enum NodeKind
{
    Start,
    Condition,
    Outcome,
}

public enum ConditionField
{
    Amount,
    PolicyActive,
    RiskScore,
}

public enum ConditionOperator
{
    LessThanOrEqual,
    LessThan,
    GreaterThanOrEqual,
    GreaterThan,
    EqualTo,
    IsTrue,
}

/// <summary>
/// A condition is data (field + operator + operand), not code, so graphs serialize (Phase B).
/// Pure data records opt out of MVUX bindable proxying — they are displayed through
/// FeedView Data.X reflection binding, never edited as nested bindable surfaces, and the
/// generator otherwise recurses into the NodeId struct and fails to compile.
/// </summary>
[ReactiveBindable(false)]
public sealed record Condition(ConditionField Field, ConditionOperator Op, decimal Operand);

[ReactiveBindable(false)]
public sealed partial record RuleNode(NodeId Id, NodeKind Kind, string Label, Condition? Condition = null);
