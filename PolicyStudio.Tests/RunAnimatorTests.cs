using PolicyStudio.Models;
using PolicyStudio.Rendering;
using PolicyStudio.Services;
using Xunit;

namespace PolicyStudio.Tests;

public class RunTimingTests
{
    private static EvaluationStep Step(bool? pass, bool error = false, bool decision = false)
    {
        var from = new NodeId("a");
        var to = new NodeId("b");
        if (error)
        {
            return new EvaluationStep(from, to, null, "err") { IsError = true };
        }

        return decision
            ? new EvaluationStep(from, to, null, "DECISION: X")
            : new EvaluationStep(from, to, pass, "cond");
    }

    [Fact]
    public void PassCondition_Duration_IsTravelPlusEvalPlusBadge()
    {
        Assert.Equal(620 + 640 + 150, RunTimings.SegmentDuration(Step(true), reducedMotion: false));
    }

    [Fact]
    public void FailCondition_Duration_AddsShake()
    {
        Assert.Equal(620 + 640 + 150 + 270, RunTimings.SegmentDuration(Step(false), reducedMotion: false));
    }

    [Fact]
    public void Decision_Duration_IsTravelPlusStamp()
    {
        Assert.Equal(620 + 450, RunTimings.SegmentDuration(Step(null, decision: true), reducedMotion: false));
    }

    [Fact]
    public void Error_Duration_IsTravelPlusBadge()
    {
        Assert.Equal(620 + 150, RunTimings.SegmentDuration(Step(null, error: true), reducedMotion: false));
    }

    [Fact]
    public void ReducedMotion_CollapsesEveryStep_To200ms()
    {
        Assert.Equal(200, RunTimings.SegmentDuration(Step(true), reducedMotion: true));
        Assert.Equal(200, RunTimings.SegmentDuration(Step(false), reducedMotion: true));
        Assert.Equal(200, RunTimings.SegmentDuration(Step(null, decision: true), reducedMotion: true));
    }

    [Theory]
    [InlineData(0.0, 0.0)]
    [InlineData(1.0, 1.0)]
    [InlineData(0.5, 0.5)]
    public void EaseInOutCubic_HitsEndpointsAndMidpoint(double t, double expected)
    {
        Assert.Equal(expected, RunTimings.EaseInOutCubic(t), 3);
    }

    [Fact]
    public void EaseOutCubic_IsClampedOutsideUnitRange()
    {
        Assert.Equal(0.0, RunTimings.EaseOutCubic(-1));
        Assert.Equal(1.0, RunTimings.EaseOutCubic(2));
    }
}

public class RunStateTests
{
    [Fact]
    public async Task ApplyingCaseA_Steps_ReachesDecidedTerminalState()
    {
        var catalog = new RuleCatalogService();
        var graph = await catalog.LoadGraph(CancellationToken.None);
        var cases = await catalog.LoadCases(CancellationToken.None);
        var evaluator = new RuleEvaluator();

        var state = new RunState();
        await foreach (var step in evaluator.EvaluateAsync(graph, cases[0]))
        {
            Assert.False(state.IsTerminal);
            state.ApplyCompleted(step);
        }

        Assert.True(state.IsTerminal);
        Assert.False(state.HasError);
        Assert.Equal(RuleCatalogService.ApproveId, state.DecidedNode);
        Assert.Equal(NodeRunStatus.Pass, state.StatusOf(RuleCatalogService.AmountId));
        Assert.Equal(NodeRunStatus.Pass, state.StatusOf(RuleCatalogService.RiskId));
        Assert.Equal(NodeRunStatus.Decided, state.StatusOf(RuleCatalogService.ApproveId));
        Assert.True(state.IsEdgeActive(RuleCatalogService.StartId, RuleCatalogService.AmountId));
    }

    [Fact]
    public async Task ApplyingCaseC_MarksPolicyFail_AndDeclineDecision()
    {
        var catalog = new RuleCatalogService();
        var graph = await catalog.LoadGraph(CancellationToken.None);
        var cases = await catalog.LoadCases(CancellationToken.None);
        var evaluator = new RuleEvaluator();

        var state = new RunState();
        await foreach (var step in evaluator.EvaluateAsync(graph, cases[2]))
        {
            state.ApplyCompleted(step);
        }

        Assert.Equal(NodeRunStatus.Fail, state.StatusOf(RuleCatalogService.PolicyId));
        Assert.Equal(RuleCatalogService.DeclineId, state.DecidedNode);
    }

    [Fact]
    public void Clear_ResetsEverything()
    {
        var state = new RunState();
        state.ApplyCompleted(new EvaluationStep(new NodeId("a"), new NodeId("b"), null, "x") { IsError = true });
        Assert.True(state.IsTerminal);

        state.Clear();

        Assert.False(state.IsTerminal);
        Assert.False(state.HasError);
        Assert.Null(state.DecidedNode);
        Assert.Equal(NodeRunStatus.None, state.StatusOf(new NodeId("b")));
    }
}
