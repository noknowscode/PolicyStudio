using System.Collections.Immutable;
using PolicyStudio.Models;
using PolicyStudio.Services;
using Xunit;

namespace PolicyStudio.Tests;

public class RuleEvaluatorTests
{
    private readonly RuleEvaluator _evaluator = new();
    private readonly RuleCatalogService _catalog = new();

    private async Task<(RuleGraph Graph, ImmutableArray<TestCase> Cases)> LoadAsync()
        => (await _catalog.LoadGraph(CancellationToken.None), await _catalog.LoadCases(CancellationToken.None));

    private async Task<List<EvaluationStep>> RunAsync(RuleGraph graph, TestCase testCase, StepPacer? pace = null)
    {
        var steps = new List<EvaluationStep>();
        await foreach (var step in _evaluator.EvaluateAsync(graph, testCase, pace))
        {
            steps.Add(step);
        }

        return steps;
    }

    [Fact]
    public async Task CaseA_AllConditionsPass_AutoApproves()
    {
        var (graph, cases) = await LoadAsync();

        var steps = await RunAsync(graph, cases[0]);

        Assert.Equal(4, steps.Count);
        Assert.Equal(new[] { "c-amount", "c-policy", "c-risk", "o-approve" }, steps.Select(s => s.To.Value));
        Assert.All(steps.Take(3), s => Assert.True(s.Pass));
        Assert.Equal("Amount $1,840 ≤ $5,000 — pass", steps[0].Detail);
        Assert.Equal("Policy active — pass", steps[1].Detail);
        Assert.Equal("Risk score 22 < 60 — pass", steps[2].Detail);
        Assert.True(steps[3].IsDecision);
        Assert.Equal("DECISION: AUTO-APPROVE", steps[3].Detail);
    }

    [Fact]
    public async Task CaseB_AmountTooHigh_RoutesToManualReview()
    {
        var (graph, cases) = await LoadAsync();

        var steps = await RunAsync(graph, cases[1]);

        Assert.Equal(2, steps.Count);
        Assert.False(steps[0].Pass);
        Assert.Equal("Amount $12,500 ≤ $5,000 — fail", steps[0].Detail);
        Assert.Equal("o-review", steps[1].To.Value);
        Assert.Equal("DECISION: MANUAL REVIEW", steps[1].Detail);
    }

    [Fact]
    public async Task CaseC_ExpiredPolicy_Declines()
    {
        var (graph, cases) = await LoadAsync();

        var steps = await RunAsync(graph, cases[2]);

        Assert.Equal(3, steps.Count);
        Assert.True(steps[0].Pass);
        Assert.False(steps[1].Pass);
        Assert.Contains("expired", steps[1].Detail);
        Assert.Equal("o-decline", steps[2].To.Value);
        Assert.Equal("DECISION: DECLINE", steps[2].Detail);
    }

    [Fact]
    public async Task Pacer_IsAwaitedOncePerStep_BeforeTheStepIsYielded()
    {
        var (graph, cases) = await LoadAsync();
        var paced = new List<string>();
        var yielded = 0;

        await foreach (var step in _evaluator.EvaluateAsync(
            graph,
            cases[0],
            (s, _) =>
            {
                paced.Add(s.To.Value);
                return ValueTask.CompletedTask;
            }))
        {
            yielded++;
            Assert.Equal(yielded, paced.Count); // pacer ran before the yield, exactly once
        }

        Assert.Equal(4, yielded);
        Assert.Equal(new[] { "c-amount", "c-policy", "c-risk", "o-approve" }, paced);
    }

    [Fact]
    public async Task MalformedCondition_YieldsErrorStep_AndStops()
    {
        var start = new NodeId("start");
        var broken = new NodeId("c-broken");
        var graph = new RuleGraph(
            [
                new RuleNode(start, NodeKind.Start, "Start"),
                new RuleNode(broken, NodeKind.Condition, "Broken", Condition: null),
            ],
            [new RuleEdge(start, broken)]);

        var steps = await RunAsync(graph, new TestCase("X", 1m, true, 1));

        var only = Assert.Single(steps);
        Assert.True(only.IsError);
        Assert.False(only.IsDecision);
        Assert.Null(only.Pass);
        Assert.Contains("malformed", only.Detail);
    }

    [Fact]
    public async Task DanglingBranch_YieldsErrorStep_AndStops()
    {
        var start = new NodeId("start");
        var cond = new NodeId("c-1");
        var graph = new RuleGraph(
            [
                new RuleNode(start, NodeKind.Start, "Start"),
                new RuleNode(cond, NodeKind.Condition, "Amount ≤ $5,000", new Condition(ConditionField.Amount, ConditionOperator.LessThanOrEqual, 5000m)),
            ],
            [new RuleEdge(start, cond)]); // no pass/fail branches out of the condition

        var steps = await RunAsync(graph, new TestCase("X", 1m, true, 1));

        Assert.Equal(2, steps.Count);
        Assert.True(steps[0].Pass);
        Assert.True(steps[1].IsError);
        Assert.Contains("No outgoing edge", steps[1].Detail);
    }

    [Fact]
    public async Task Cancellation_StopsTheWalk()
    {
        var (graph, cases) = await LoadAsync();
        using var cts = new CancellationTokenSource();
        var steps = new List<EvaluationStep>();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(async () =>
        {
            await foreach (var step in _evaluator.EvaluateAsync(graph, cases[0], ct: cts.Token))
            {
                steps.Add(step);
                cts.Cancel();
            }
        });

        Assert.Single(steps);
    }
}
