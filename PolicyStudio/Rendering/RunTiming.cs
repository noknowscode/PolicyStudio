using System;
using System.Collections.Generic;
using PolicyStudio.Models;

namespace PolicyStudio.Rendering;

public enum NodeRunStatus
{
    None,
    Active,
    Pass,
    Fail,
    Error,
    Decided,
}

/// <summary>Animation durations (ms) from the spec timeline table. Pure — unit tested.</summary>
public static class RunTimings
{
    public const double TravelMs = 620;
    public const double EvalMs = 640;
    public const double BadgeMs = 150;
    public const double ShakeMs = 270;
    public const double StampMs = 450;
    public const double ReducedStepMs = 200;

    /// <summary>Total time the token/effects spend on one step before its audit line lands.</summary>
    public static double SegmentDuration(EvaluationStep step, bool reducedMotion)
    {
        if (reducedMotion)
        {
            return ReducedStepMs;
        }

        var duration = TravelMs;
        if (step.IsError)
        {
            return duration + BadgeMs;
        }

        if (step.IsDecision)
        {
            return duration + StampMs;
        }

        duration += EvalMs + BadgeMs;
        if (step.Pass == false)
        {
            duration += ShakeMs;
        }

        return duration;
    }

    /// <summary>ease-in-out cubic, used for token travel.</summary>
    public static double EaseInOutCubic(double t)
    {
        t = Math.Clamp(t, 0, 1);
        return t < 0.5 ? 4 * t * t * t : 1 - Math.Pow(-2 * t + 2, 3) / 2;
    }

    /// <summary>ease-out cubic, used for badge pop and decision stamp.</summary>
    public static double EaseOutCubic(double t)
    {
        t = Math.Clamp(t, 0, 1);
        return 1 - Math.Pow(1 - t, 3);
    }
}

/// <summary>
/// Accumulated result of completed steps: node statuses, relit edges, the decision node.
/// Pure and unit tested — the live animator layers transient per-frame visuals on top.
/// </summary>
public sealed class RunState
{
    private readonly Dictionary<NodeId, NodeRunStatus> _status = new();
    private readonly HashSet<(NodeId From, NodeId To)> _activeEdges = new();

    public NodeId? DecidedNode { get; private set; }

    public bool HasError { get; private set; }

    public bool IsTerminal => DecidedNode is not null || HasError;

    public IReadOnlyDictionary<NodeId, NodeRunStatus> Status => _status;

    public void Clear()
    {
        _status.Clear();
        _activeEdges.Clear();
        DecidedNode = null;
        HasError = false;
    }

    public NodeRunStatus StatusOf(NodeId id) => _status.TryGetValue(id, out var s) ? s : NodeRunStatus.None;

    public bool IsEdgeActive(NodeId from, NodeId to) => _activeEdges.Contains((from, to));

    /// <summary>Apply a step whose animation just finished.</summary>
    public void ApplyCompleted(EvaluationStep step)
    {
        _activeEdges.Add((step.From, step.To));

        if (step.IsError)
        {
            _status[step.To] = NodeRunStatus.Error;
            HasError = true;
        }
        else if (step.IsDecision)
        {
            _status[step.To] = NodeRunStatus.Decided;
            DecidedNode = step.To;
        }
        else
        {
            _status[step.To] = step.Pass == true ? NodeRunStatus.Pass : NodeRunStatus.Fail;
        }
    }
}
