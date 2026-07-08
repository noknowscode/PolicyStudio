using System;
using System.Collections.Immutable;
using System.Threading;
using System.Threading.Tasks;
using PolicyStudio.Services;

namespace PolicyStudio.Presentation;

/// <summary>
/// MVUX page model. The rule graph is an immutable record document; a test run is a
/// stream of evaluation steps appended to <see cref="Audit"/>. Camera/animation clocks
/// are transient render state and stay out of MVUX (plain fields on the canvas).
/// <para>
/// <paramref name="Pacer"/> is the plain callback bridge to the canvas RunAnimator:
/// the evaluator awaits it per step so audit lines land in sync with the visuals.
/// Null pacer = instant steps (also the reduced-motion path).
/// </para>
/// </summary>
public partial record RuleGraphModel(IRuleCatalogService Catalog, RuleEvaluator Evaluator, StepPacer? Pacer)
{
    public const string DefaultHint = "drag to pan · wheel to zoom";
    public const string EvaluatingHint = "evaluating…";
    public const string DoneHint = "decision reached · trail exported";
    public const string HaltedHint = "evaluation halted · see trail";
    public const string FailedHint = "run failed · see trail";

    // Do not name any feed/state 'Model' — the generator reserves it (CS0102).
    public IFeed<RuleGraph> Graph => Feed.Async(Catalog.LoadGraph);

    public IFeed<ImmutableArray<TestCase>> Cases => Feed.Async(Catalog.LoadCases);

    public IState<TestCase> Selected => State.Async(this, Catalog.DefaultCase);

    public IListState<AuditEntry> Audit => ListState<AuditEntry>.Empty(this);

    public IState<string> Status => State.Value(this, () => DefaultHint);

    /// <summary>
    /// Generated command (Run button; disabled while in flight via IsExecuting).
    /// Reads the selected case from state the model already holds — command
    /// parameters from templates are unreliable.
    /// </summary>
    public async ValueTask Run(CancellationToken ct)
    {
        var graph = await Graph;
        var testCase = await Selected;
        if (graph is null || testCase is null)
        {
            return;
        }

        await Audit.UpdateAsync(list => list.Clear(), ct);
        await Status.SetAsync(EvaluatingHint, ct);

        var halted = false;
        try
        {
            await foreach (var step in Evaluator.EvaluateAsync(graph, testCase, Pacer, ct))
            {
                await Audit.AddAsync(ToEntry(step), ct);
                halted |= step.IsError;
            }

            await Status.SetAsync(halted ? HaltedHint : DoneHint, ct);
        }
        catch (OperationCanceledException)
        {
            await Status.SetAsync(DefaultHint, CancellationToken.None);
        }
        catch (Exception ex)
        {
            // The run loop must never crash the app. Surface the failure in the trail.
            await Audit.AddAsync(
                new AuditEntry(DateTime.Now.ToString("HH:mm:ss"), $"Run failed: {ex.Message}", AuditKind.Error),
                CancellationToken.None);
            await Status.SetAsync(FailedHint, CancellationToken.None);
        }
    }

    /// <summary>
    /// Push the picker's chosen case into <see cref="Selected"/> and reset the trail.
    /// Selection is driven imperatively from the page: the generated bindable exposes
    /// <c>Selected</c> as a nested proxy with a private setter, so a TabBar
    /// <c>SelectedItem</c> two-way binding cannot write a <see cref="TestCase"/> back
    /// into the state. Writing the state directly keeps <see cref="Run"/> (which reads
    /// <c>await Selected</c>) in sync with the picker.
    /// </summary>
    public async ValueTask SelectCase(TestCase testCase, CancellationToken ct)
    {
        await Selected.UpdateAsync(_ => testCase, ct);
        await ClearTrail(ct);
    }

    /// <summary>
    /// Case switch resets the trail. Invoked from the page on picker selection change;
    /// canvas statuses reset view-side.
    /// </summary>
    public async ValueTask ClearTrail(CancellationToken ct)
    {
        await Audit.UpdateAsync(list => list.Clear(), ct);
        await Status.SetAsync(DefaultHint, ct);
    }

    private static AuditEntry ToEntry(EvaluationStep step)
    {
        var kind = step.IsError ? AuditKind.Error
            : step.IsDecision ? AuditKind.Decision
            : step.Pass == true ? AuditKind.Pass
            : AuditKind.Fail;

        return new AuditEntry(DateTime.Now.ToString("HH:mm:ss"), step.Detail, kind);
    }
}
