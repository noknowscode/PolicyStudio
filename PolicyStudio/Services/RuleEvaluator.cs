using System;
using System.Collections.Generic;
using System.Globalization;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;
using PolicyStudio.Models;

namespace PolicyStudio.Services;

/// <summary>
/// Pacing hook: awaited before each step is yielded, so the animator can make the
/// audit trail land in sync with the visuals. Tests pass null (zero delay).
/// </summary>
public delegate ValueTask StepPacer(EvaluationStep step, CancellationToken ct);

/// <summary>
/// Pure rule-graph walker. Yields one <see cref="EvaluationStep"/> per hop;
/// never throws for malformed rules — it yields an error step and stops (the
/// canvas run loop must never crash).
/// </summary>
public sealed class RuleEvaluator
{
    public async IAsyncEnumerable<EvaluationStep> EvaluateAsync(
        RuleGraph graph,
        TestCase testCase,
        StepPacer? pace = null,
        [EnumeratorCancellation] CancellationToken ct = default)
    {
        var current = graph.StartNode;
        bool? lastResult = null;

        // Guard against cycles/malformed graphs: a valid walk visits each node at most once.
        for (var hop = 0; hop < graph.Nodes.Length; hop++)
        {
            ct.ThrowIfCancellationRequested();

            var edge = graph.FindEdge(current.Id, lastResult);
            if (edge is null)
            {
                var dangling = MakeError(current.Id, current.Id, $"No outgoing edge from '{current.Label}' for this result — rule graph is incomplete.");
                await PaceAsync(pace, dangling, ct);
                yield return dangling;
                yield break;
            }

            var target = graph.FindNode(edge.To);
            if (target is null)
            {
                var missing = MakeError(current.Id, edge.To, $"Edge from '{current.Label}' points to a missing node.");
                await PaceAsync(pace, missing, ct);
                yield return missing;
                yield break;
            }

            EvaluationStep step;
            switch (target.Kind)
            {
                case NodeKind.Condition when TryEvaluate(target.Condition, testCase, out var pass, out var detail):
                    step = new EvaluationStep(current.Id, target.Id, pass, detail);
                    await PaceAsync(pace, step, ct);
                    yield return step;
                    current = target;
                    lastResult = pass;
                    continue;

                case NodeKind.Condition:
                    step = MakeError(current.Id, target.Id, $"Condition '{target.Label}' is malformed and cannot be evaluated.");
                    await PaceAsync(pace, step, ct);
                    yield return step;
                    yield break;

                case NodeKind.Outcome:
                    step = new EvaluationStep(current.Id, target.Id, null, $"DECISION: {target.Label.ToUpperInvariant()}");
                    await PaceAsync(pace, step, ct);
                    yield return step;
                    yield break;

                default:
                    step = MakeError(current.Id, target.Id, $"Unexpected node kind '{target.Kind}' mid-run.");
                    await PaceAsync(pace, step, ct);
                    yield return step;
                    yield break;
            }
        }

        var cycle = MakeError(current.Id, current.Id, "Rule graph walk exceeded node count — cycle detected.");
        await PaceAsync(pace, cycle, ct);
        yield return cycle;
    }

    private static ValueTask PaceAsync(StepPacer? pace, EvaluationStep step, CancellationToken ct)
        => pace?.Invoke(step, ct) ?? ValueTask.CompletedTask;

    private static EvaluationStep MakeError(NodeId from, NodeId to, string detail)
        => new(from, to, null, detail) { IsError = true };

    private static bool TryEvaluate(Condition? condition, TestCase testCase, out bool pass, out string detail)
    {
        pass = false;
        detail = string.Empty;

        if (condition is null)
        {
            return false;
        }

        switch (condition.Field)
        {
            case ConditionField.Amount:
                if (!TryCompare(testCase.Amount, condition.Operator, condition.Operand, out pass))
                {
                    return false;
                }

                detail = Format($"Amount ${testCase.Amount:N0} {Symbol(condition.Operator)} ${condition.Operand:N0} — {PassFail(pass)}");
                return true;

            case ConditionField.RiskScore:
                if (!TryCompare(testCase.RiskScore, condition.Operator, condition.Operand, out pass))
                {
                    return false;
                }

                detail = Format($"Risk score {testCase.RiskScore} {Symbol(condition.Operator)} {condition.Operand:N0} — {PassFail(pass)}");
                return true;

            case ConditionField.PolicyActive when condition.Operator == ConditionOperator.IsTrue:
                pass = testCase.PolicyActive;
                detail = pass ? "Policy active — pass" : "Policy expired — fail";
                return true;

            default:
                return false;
        }
    }

    private static bool TryCompare(decimal value, ConditionOperator op, decimal operand, out bool pass)
    {
        switch (op)
        {
            case ConditionOperator.LessThanOrEqual: pass = value <= operand; return true;
            case ConditionOperator.LessThan: pass = value < operand; return true;
            case ConditionOperator.GreaterThanOrEqual: pass = value >= operand; return true;
            case ConditionOperator.GreaterThan: pass = value > operand; return true;
            case ConditionOperator.EqualTo: pass = value == operand; return true;
            default: pass = false; return false;
        }
    }

    private static string Symbol(ConditionOperator op) => op switch
    {
        ConditionOperator.LessThanOrEqual => "≤",
        ConditionOperator.LessThan => "<",
        ConditionOperator.GreaterThanOrEqual => "≥",
        ConditionOperator.GreaterThan => ">",
        ConditionOperator.EqualTo => "=",
        _ => "?",
    };

    private static string PassFail(bool pass) => pass ? "pass" : "fail";

    private static string Format(FormattableString text) => text.ToString(CultureInfo.InvariantCulture);
}
