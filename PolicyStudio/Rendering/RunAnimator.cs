using System;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using PolicyStudio.Models;
using SkiaSharp;

namespace PolicyStudio.Rendering;

/// <summary>
/// Drives the test-run visuals and paces the evaluator. Acts as the <see cref="StepPacer"/>:
/// the evaluator awaits <see cref="Pace"/> per step, so the audit line lands only after that
/// step's animation finishes. A <see cref="DispatcherTimer"/> ticks at ~16 ms only while a
/// segment is in flight; the idle canvas costs nothing.
/// <para>Transient per-frame values are plain fields (render state, outside MVUX).</para>
/// </summary>
public sealed class RunAnimator
{
    private readonly DispatcherQueue _dispatcher;
    private readonly Action _invalidate;
    private readonly DispatcherTimer _timer;

    private GraphRenderer? _renderer;
    private bool _reducedMotion;

    // In-flight segment (UI thread only).
    private EvaluationStep? _segment;
    private double _segmentDuration;
    private long _segmentStartTicks;
    private TaskCompletionSource? _segmentDone;

    // Per-frame visuals read by the renderer.
    private SKPoint _segmentFrom;
    private SKPoint _segmentTo;

    // Cubic control points of the edge being traversed (from the renderer's cached
    // geometry) so the token follows the exact same curve the edge draws.
    private SKPoint _segmentC1;
    private SKPoint _segmentC2;
    private bool _segmentHasCurve;

    public RunAnimator(DispatcherQueue dispatcher, Action invalidate)
    {
        _dispatcher = dispatcher;
        _invalidate = invalidate;
        _timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(16) };
        _timer.Tick += OnTick;
    }

    public RunState State { get; } = new();

    public bool IsRunning { get; private set; }

    // --- transient visuals (valid only while a segment is in flight) ---
    public bool HasToken { get; private set; }

    public SKPoint TokenWorld { get; private set; }

    public bool ShowSpinner { get; private set; }

    public SKPoint SpinnerCenter { get; private set; }

    public float SpinnerSweepStartDeg { get; private set; }

    public NodeId? BadgeNode { get; private set; }

    public NodeRunStatus BadgeStatus { get; private set; }

    public float BadgeScale { get; private set; }

    public NodeId? ShakeNode { get; private set; }

    public float ShakeOffsetX { get; private set; }

    public NodeId? StampNode { get; private set; }

    public float StampScale { get; private set; } = 1f;

    public float StampFillAlpha { get; private set; }

    public void Attach(GraphRenderer renderer) => _renderer = renderer;

    public void SetReducedMotion(bool reduced) => _reducedMotion = reduced;

    /// <summary>Reset all run state before a new run (call on the UI thread).</summary>
    public void Reset()
    {
        _timer.Stop();
        IsRunning = false;

        // If a run is mid-flight, unblock its awaiting evaluator so the loop aborts cleanly
        // instead of hanging on a segment task that will never complete.
        _segmentDone?.TrySetCanceled();
        _segment = null;
        _segmentDone = null;

        ClearTransients();
        State.Clear();
        _invalidate();
    }

    /// <summary>The <see cref="StepPacer"/> the model passes to the evaluator.</summary>
    public ValueTask Pace(EvaluationStep step, CancellationToken ct)
    {
        var tcs = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

        // The command runs off the UI thread; start the segment on the dispatcher.
        var enqueued = _dispatcher.TryEnqueue(() =>
        {
            if (ct.IsCancellationRequested)
            {
                tcs.TrySetCanceled(ct);
                return;
            }

            BeginSegment(step, tcs);
        });

        if (!enqueued)
        {
            tcs.TrySetResult();
        }

        using var reg = ct.Register(() => tcs.TrySetCanceled(ct));
        return new ValueTask(tcs.Task);
    }

    private void BeginSegment(EvaluationStep step, TaskCompletionSource done)
    {
        _segment = step;
        _segmentDone = done;
        _segmentDuration = RunTimings.SegmentDuration(step, _reducedMotion);
        _segmentStartTicks = Environment.TickCount64;

        ResolveSegmentGeometry(step);
        ClearTransients();
        IsRunning = true;

        if (!_timer.IsEnabled)
        {
            _timer.Start();
        }

        // Render frame 0 immediately.
        UpdateFrame(0);
        _invalidate();
    }

    private void OnTick(object? sender, object e)
    {
        if (_segment is null)
        {
            _timer.Stop();
            IsRunning = false;
            return;
        }

        var elapsed = Environment.TickCount64 - _segmentStartTicks;
        if (elapsed >= _segmentDuration)
        {
            CompleteSegment();
            return;
        }

        UpdateFrame(elapsed);
        _invalidate();
    }

    private void CompleteSegment()
    {
        var step = _segment!;
        var done = _segmentDone;

        State.ApplyCompleted(step);
        _segment = null;
        _segmentDone = null;
        ClearTransients();

        // No pending segment yet; stop the timer until the next Pace arrives.
        _timer.Stop();
        IsRunning = false;
        _invalidate();

        done?.TrySetResult();
    }

    private void UpdateFrame(double elapsed)
    {
        ClearTransients();
        var step = _segment!;

        if (_reducedMotion)
        {
            // No token/travel; statuses apply on completion. Nothing to animate mid-step.
            return;
        }

        var target = step.To;

        // Phase 1: token travel.
        var travelT = Math.Clamp(elapsed / RunTimings.TravelMs, 0, 1);
        var eased = (float)RunTimings.EaseInOutCubic(travelT);
        HasToken = travelT < 1.0 || step.IsError is false && (step.IsDecision || step.Pass is not null);
        // Follow the edge's cubic Bézier at the eased t (same curve the edge draws);
        // fall back to a straight chord if this step has no matching edge geometry.
        TokenWorld = _segmentHasCurve
            ? GraphRenderer.CubicAt(_segmentFrom, _segmentC1, _segmentC2, _segmentTo, eased)
            : new SKPoint(
                _segmentFrom.X + (_segmentTo.X - _segmentFrom.X) * eased,
                _segmentFrom.Y + (_segmentTo.Y - _segmentFrom.Y) * eased);
        if (travelT >= 1.0)
        {
            HasToken = false; // token has arrived; hand off to eval/stamp visuals
        }

        var afterTravel = elapsed - RunTimings.TravelMs;
        if (afterTravel < 0)
        {
            return;
        }

        if (step.IsDecision)
        {
            // Decision stamp: scale 1.25→1, fill alpha 0→0.14.
            var t = (float)RunTimings.EaseOutCubic(afterTravel / RunTimings.StampMs);
            StampNode = target;
            StampScale = 1.25f - 0.25f * t;
            StampFillAlpha = 0.14f * t;
            return;
        }

        if (step.IsError)
        {
            var t = (float)RunTimings.EaseOutCubic(afterTravel / RunTimings.BadgeMs);
            BadgeNode = target;
            BadgeStatus = NodeRunStatus.Error;
            BadgeScale = t;
            return;
        }

        // Condition: evaluating spinner → badge pop → (fail) shake.
        if (afterTravel < RunTimings.EvalMs)
        {
            ShowSpinner = true;
            SpinnerCenter = _segmentTo;
            SpinnerSweepStartDeg = (float)(afterTravel / RunTimings.EvalMs * 360.0);
            return;
        }

        var afterEval = afterTravel - RunTimings.EvalMs;
        var pass = step.Pass == true;
        BadgeNode = target;
        BadgeStatus = pass ? NodeRunStatus.Pass : NodeRunStatus.Fail;
        BadgeScale = (float)RunTimings.EaseOutCubic(Math.Min(afterEval / RunTimings.BadgeMs, 1));

        if (!pass)
        {
            var afterBadge = afterEval - RunTimings.BadgeMs;
            if (afterBadge > 0)
            {
                // 3 sine cycles, amplitude 1.6 px, horizontal only.
                var phase = afterBadge / RunTimings.ShakeMs;
                ShakeNode = target;
                ShakeOffsetX = (float)(Math.Sin(phase * 3 * 2 * Math.PI) * 1.6 * (1 - phase));
            }
        }
    }

    private void ResolveSegmentGeometry(EvaluationStep step)
    {
        _segmentFrom = default;
        _segmentTo = default;
        _segmentC1 = default;
        _segmentC2 = default;
        _segmentHasCurve = false;

        if (_renderer?.Layout is not { } layout || _renderer.Graph is not { } graph)
        {
            return;
        }

        if (layout.Centers.TryGetValue(step.From, out var from) &&
            layout.Centers.TryGetValue(step.To, out var to))
        {
            var fromNode = graph.FindNode(step.From);
            var toNode = graph.FindNode(step.To);
            var fromHalf = fromNode is null ? 0 : GraphGeometry.SizeFor(fromNode.Kind).Width / 2f;
            var toHalf = toNode is null ? 0 : GraphGeometry.SizeFor(toNode.Kind).Width / 2f;

            _segmentFrom = new SKPoint(from.X + fromHalf, from.Y);
            _segmentTo = new SKPoint(to.X - toHalf, to.Y);

            // Follow the same cubic the edge draws (endpoints already match the edge's
            // p0/p3); the control points come from the renderer's cached geometry.
            _segmentHasCurve = _renderer.TryGetEdgeControls(step.From, step.To, out _segmentC1, out _segmentC2);
        }
    }

    private void ClearTransients()
    {
        HasToken = false;
        ShowSpinner = false;
        BadgeNode = null;
        BadgeScale = 0;
        ShakeNode = null;
        ShakeOffsetX = 0;
        StampNode = null;
        StampScale = 1f;
        StampFillAlpha = 0;
    }
}
