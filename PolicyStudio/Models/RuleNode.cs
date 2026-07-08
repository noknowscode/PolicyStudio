namespace PolicyStudio.Models;

/// <summary>Strongly-typed node identifier.</summary>
public readonly record struct NodeId(string Value)
{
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
/// </summary>
public sealed record Condition(ConditionField Field, ConditionOperator Operator, decimal Operand);

public sealed partial record RuleNode(NodeId Id, NodeKind Kind, string Label, Condition? Condition = null);
