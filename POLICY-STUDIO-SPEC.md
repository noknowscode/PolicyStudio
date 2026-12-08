# Policy Studio — SPEC

Enterprise sample app: a visual business-rules canvas. A claim-approval rule graph is rendered and executed on a SkiaSharp surface: pick a test case, run it, and a token walks the graph — conditions evaluate pass/fail live, a failed branch shakes, the decision stamps in, and an audit trail builds line by line. Validated as an HTML prototype 2026-07-07 (Skia Prototype Bake-off artifact, tab 2); this spec transfers it to Uno Platform + SkiaSharp.

**Signature moment (the clip):** Run test case → token travels Start → conditions → outcome; each diamond flips ✓/✕; the decision node stamps (scale 1.25→1); the audit panel fills with timestamped evaluations.

**Scope honesty:** v1 is a *viewer + runner* (the clip). Graph *editing* (dragging nodes, rewiring, editing conditions) is Phase B — explicitly staged so the demo ships in 3–5 weeks instead of stalling at a half-built editor.

---

## Architecture Brief

### App/module structure

- Scaffold: `dotnet new unoapp -preset recommended` → Single Project, name `PolicyStudio`, **outside OneDrive**. Copy `~/.claude/templates/uno/.mcp.json` to project root; `dotnet build` after scaffold.
- `UnoFeatures`: `MVUX;Material;Toolkit` (Toolkit for segmented case picker + Divider). Skia renderer default; `Uno.WinUI.Graphics2DSK` auto-referenced on `net10.0-desktop`.
- Targets: `net10.0-desktop` v1; other Skia targets post-demo.

```
PolicyStudio/
  Models/            RuleGraphModel.cs (MVUX), RuleGraph.cs, RuleNode.cs, RuleEdge.cs, TestCase.cs, EvaluationStep.cs, AuditEntry.cs
  Services/          IRuleCatalogService.cs (seeded graph + 3 test cases), RuleEvaluator.cs
  Rendering/         GraphCanvas.cs (SKCanvasElement), GraphRenderer.cs, GraphTheme.cs, GraphLayout.cs, RunAnimator.cs
  Interaction/       Camera.cs (pan/zoom), GraphHitTester.cs
  Presentation/      MainPage.xaml(.cs)
PolicyStudio.Tests/  xUnit: evaluator, layout, camera math, animator timeline
```

### State model

**Decision: MVUX.**
Reason: the rule graph is an immutable document (a `record` DAG — the poster child for MVUX records), and a test run is a *stream of evaluation steps* — `Feed.AsyncEnumerable` projects the evaluator's `IAsyncEnumerable<EvaluationStep>` straight into a bindable feed (validated pattern). Tradeoff: camera pan/zoom and animation clocks are transient render state and stay out of MVUX (plain fields), same split as Capacity Planner.

- `RuleGraphModel` (`partial record`, ctor-injected `IRuleCatalogService`, `RuleEvaluator`):
  - `IFeed<RuleGraph>` `Graph => Feed.Async(service.LoadGraph)` — **do not name it `Model`** (generator reserves it; CS0102 — this exact collision is a known gotcha).
  - `IState<TestCase>` `Selected => State.Async(this, service.DefaultCase)` — the segmented picker binds here (two-way to the state itself, `{Binding Selected, Mode=TwoWay}` — never `.Value`).
  - `IListState<AuditEntry>` `Audit` — cleared on run start, appended as steps arrive.
  - `public async ValueTask Run(CancellationToken ct)` → generated command. Reads `await Selected` inside the method (command parameters from templates are unreliable — drive from state the model already holds), clears `Audit`, then `await foreach` over `RuleEvaluator.EvaluateAsync(graph, case, ct)`: each `EvaluationStep` is (a) appended to `Audit` (with pass/fail + detail + timestamp) and (b) pushed to the canvas `RunAnimator` via a plain event/callback for token motion. The evaluator yields steps *paced by the animator* (each step awaits the animator's travel+eval duration) so audit lines land in sync with the visuals.
- Data records: `RuleGraph { ImmutableArray<RuleNode> Nodes, ImmutableArray<RuleEdge> Edges }`; `RuleNode { NodeId Id, NodeKind Kind (Start/Condition/Outcome), string Label, Condition? Condition }`; `Condition` = field + operator + operand (e.g. `Amount <= 5000`) — data, not code, so graphs serialize; `TestCase { string Name, decimal Amount, bool PolicyActive, int RiskScore }`; `EvaluationStep { NodeId From, NodeId To, bool? Pass, string Detail }`.
- Seeded graph = the validated prototype: Start → amount≤5000 → policy-active → risk<60 → Approve/Review/Decline; 3 test cases (A approve, B review via amount, C decline via expired policy).

### Navigation model

Single `MainPage`. Same decision/reason/tradeoff as Capacity Planner: no Navigation Extensions until a second screen exists (Phase C rule-property editor may introduce a flyout — plain XAML flyout, still no router).

### Services/dependencies

- `IRuleCatalogService`: seeded graph + cases (later: JSON load/save of graphs — Phase B).
- `RuleEvaluator`: pure, `IAsyncEnumerable<EvaluationStep>`, pacing injected as a delay strategy (test uses zero-delay → evaluator fully unit-testable without the animator).
- DI: minimal hosting from the preset. Nothing else (Do Not Overbuild).

### Data flow

```
Run command → RuleEvaluator (async stream)
   ├─ each step → IListState<AuditEntry>.AddAsync → XAML audit panel (ItemsRepeater)
   └─ each step → RunAnimator (token path, node status map) → Canvas.Invalidate() per animation tick
Selected case (IState) ← segmented picker (two-way)
Graph feed → GraphLayout (pure, layered DAG positions) → GraphRenderer snapshot
pointer drag/wheel → Camera (plain fields) → Invalidate()
```

### Platform constraints

- Same `SKCanvasElement` rules as Capacity Planner: `IsSupportedOnCurrentPlatform()` guard; invalidation-driven; `RenderOverride` allocates nothing; paints/fonts/`SKPath` objects cached in `GraphTheme`/`GraphRenderer`; text via `SKFont` (v4-clean).
- Animation ticks: `DispatcherTimer` at ~16 ms **only while a run is active**; idle canvas costs zero.
- Edge rendering: cubic Béziers with midpoint control points (prototype-validated); arrowheads computed from t=0.92 tangent. Cache `SKPath` per edge, rebuild only on layout change.

### Versions (pinned)

Identical policy to Capacity Planner (shared spike result applies — run the spike once, reuse the answer):
- Uno.Sdk: latest stable at scaffold (floor 6.5.36 / Toolkit 8.4.2, validated on Atlas 2026-06).
- SkiaSharp: opt into **4.148.0 GA** via `<SkiaSharpVersion>4.148.0</SkiaSharpVersion>` (or pin all SkiaSharp/HarfBuzz packages together, per official Skia-desktop upgrade doc); `UnoDisableLottieSkiaVersionCheck` only if the assert fires; fallback bundled 3.119.x is acceptable (no v4-exclusive APIs in v1).

### Testing/validation approach

- xUnit: `RuleEvaluator` (all 3 cases produce the exact step sequences + decisions), `GraphLayout` (layer assignment, no overlaps for seeded graph), camera math (screen↔world round-trip), `RunAnimator` timeline (step timings, terminal state).
- Runtime via `uno-verify`: Run is a button (peer-invokable — no drag injection needed for the signature moment, unlike Capacity Planner). Assert audit entries in the visual tree (they're real XAML list items) — the audit panel doubles as the machine-readable verification surface for what the canvas animated.

---

## Design Brief

### Visual direction

Whiteboard-meets-compiler: quiet dot-grid canvas, ink-outlined nodes, and state color used *only* for evaluation results (green pass / red fail / amber review). Dark-first, both themes. The graph is the hero; XAML chrome stays monochrome Material.

### Layout structure

```
Grid columns: [*] canvas  |  [320] audit panel
Grid rows (left column):
  [auto] command bar: case segmented picker · Run button · (spacer) · hint text
  [*]    GraphCanvas (dot grid, pan/zoom)
```

Canvas geometry (from prototype, world units):
- Start node: rounded rect 130×44, radius 22. Condition: diamond 150×76. Outcome: rounded rect ~130×46, radius 8.
- Layered left→right layout: layer gap 220, sibling gap 110; graph initially framed with camera zoom 0.9, fitting all nodes with 40 px margin.
- Dot grid: 26 px spacing, 1.4 px dots at 16% ink.

### Typography

- XAML: Material type scale (`LabelLarge` on segmented items, `BodyMedium` audit entries, `LabelSmall` timestamps).
- Canvas: `SKFont` Segoe UI Variable 11.5–12 for node labels; Cascadia Mono 10 for yes/no edge labels and condition operands. Cached per role in `GraphTheme`.

### Spacing

XAML 4-px grid (command bar 12/8, audit panel padding 16, entry gap 10). Canvas spacing owned by `GraphLayout` constants.

### Component hierarchy

`MainPage` → command bar (Toolkit segmented control for cases, Material filled button for Run) → `GraphCanvas` | audit panel (`ItemsRepeater` over `Audit` list state, header + case summary line). Renderer paint order: dot grid → edges (+labels) → nodes (+status badges) → token → decision stamp.

### Theme usage

Material default; accent family override in `ColorPaletteOverride.xaml` only. Canvas semantic colors (ink, muted, surface, accent, pass, fail, review-amber) in a plain root-level merged dictionary (custom theme-dictionary keys are unreliable — known gotcha), re-resolved on `ActualThemeChanged`.

### Responsive/adaptive behavior

- Audit panel collapses under 900 px width (Toolkit `ResponsiveExtension` or a simple `VisualStateManager` adaptive trigger) — audit becomes a bottom sheet later; v1 may simply require ≥900 px (Unresolved).
- Canvas is camera-based: window size changes never re-layout the graph, only the viewport.

---

## Interaction Brief

### User flows

1. **Orient**: app opens → graph framed and centered; drag empty space to pan, wheel to zoom (zoom to cursor, clamp 0.5–2.2×).
2. **Pick a case**: segmented picker (Claim A $1,840 / Claim B $12,500 / Claim C $560 expired). Switching cases resets node statuses and clears the audit panel.
3. **Run (the clip)**: token leaves Start; per edge: travel 620 ms; at each condition: evaluating spinner ring 640 ms → ✓/✕ badge; fail branch: diamond shakes; token continues along the taken edge (edge relights accent); outcome node stamps; audit entries appear in lockstep; final line "DECISION: AUTO-APPROVE" in the outcome color.
4. **Re-run / compare**: running another case re-executes on the same graph; previous statuses clear at run start.
5. **Phase B (not v1)**: drag nodes, rewire edges, edit conditions in a side panel, save/load graph JSON.

### Input behavior

- Pointer: drag on empty canvas = pan (cursor `grabbing`); wheel = zoom to cursor; drag on node = no-op in v1 (Phase B: move).
- Keyboard: Space or Ctrl+Enter = Run; 1/2/3 select case; +/- zoom; arrows pan; F = re-frame graph.
- Run button disabled while a run is in flight (generated command's `IsExecuting` handles this for free).

### Empty / loading / error states

- Graph loading: FeedView `ProgressTemplate`.
- Catalog error: `ErrorTemplate` with retry.
- Audit panel empty state: "Run a test case to see the evaluation trail." with muted glyph.
- Evaluator error mid-run (malformed condition): token stops, node gets amber "!" badge, audit entry explains; canvas never crashes the run loop.

### Animations/transitions (exact numbers)

| Effect | Duration | Curve | Notes |
|---|---|---|---|
| Token travel per edge | 620 ms | ease-in-out cubic | 7 px dot + 35% halo ring |
| Condition evaluating | 640 ms | linear sweep | arc spinner at node corner, 4.2 rad span |
| Pass/fail badge pop | 150 ms | ease-out | ✓/✕ circle scale 0→1 |
| Fail shake | 3 cycles ≈ 270 ms | sine, amplitude 1.6 px | horizontal only |
| Decision stamp | 450 ms | ease-out cubic | scale 1.25→1 + fill alpha 0→0.14 |
| Edge relight | with travel | — | stroke 1.4→2.4, muted→accent |
| Audit entry insert | 180 ms | ease-out | XAML opacity+translateY 6→0 |
| Reduced motion | — | — | token/travel skipped; statuses and audit apply instantly per step at 200 ms intervals |

### Feedback states

Hint text in command bar ("drag to pan · wheel to zoom"); status swaps to "evaluating…" then "decision reached · trail exported". Audit trail is the persistent record of the run.

### Accessibility considerations

- The audit panel is the accessible mirror of the canvas: every visual event lands there as real, focusable XAML text — screen readers get the full run without the canvas.
- Keyboard-complete operation (above). Run announces completion via `RaiseNotificationEvent` ("Decision: auto-approve, 3 conditions evaluated").
- Segmented picker and Run use standard peers; respect `AnimationsEnabled` for reduced motion.

### Runtime verification steps (uno-verify)

1. `uno_app_start`; snapshot: MainPage + canvas + audit empty state; screenshot.
2. Peer-invoke Run (Button peer invokes can be flaky — retry on "Failed"); wait run duration (~4 s case A); assert audit list contains 3 entries + decision line via visual-tree snapshot.
3. Select case C via segmented peer; Run; assert decision line = "DECISION: DECLINE" and entry 2 mentions "expired".
4. Theme toggle; screenshots both themes.
5. Zoom/pan cannot be MCP-injected (no drag) — verify camera via keyboard peers (+/-/F) and screenshot comparison.

---

## Implementation Plan

1. **Scaffold + pin** — same as Capacity Planner step 1; reuse the SkiaSharp-4 spike verdict. Blank guarded `SKCanvasElement`. `chore: scaffold policy studio`
2. **Domain + evaluator + tests** — records, seeded graph, `RuleEvaluator` with pluggable pacing; xUnit green on all 3 cases. `feat: rule graph domain + evaluator`
3. **Layout + static render** — `GraphLayout` layered positions; renderer draws grid, edges, labels, nodes both themes; camera pan/zoom + keyboard. `feat: graph canvas + camera`
4. **MVUX wiring** — `RuleGraphModel`, case picker two-way state, FeedView states, audit `IListState` + ItemsRepeater panel with empty state. `feat: mvux graph + audit state`
5. **Run animation** — `RunAnimator` consuming paced evaluator stream: token, spinner, badges, shake, stamp, edge relight; reduced-motion path; timer lifecycle. `feat: test run animation`
6. **Error/edge states** — mid-run failure handling, run-in-flight disable, case-switch reset. `feat: run robustness`
7. **Verify + polish** — uno-verify pass (steps above), light theme, `demo-ready` for the recording.
8. **Phase B (separate spec addendum before starting)** — node dragging, edge rewiring, condition editor, graph persistence.

Estimated 3–5 weeks part-time to the v1 clip (matches bake-off scoring).

## Unresolved Questions

- Build order: this app second, after Capacity Planner ships its clip? (Bake-off recommendation; the SkiaSharp spike + renderer/camera patterns transfer directly.)
- Shared code: Camera/theme-resolution/hit-test helpers will be near-identical across both apps — v1 rule is copy, don't abstract (Do Not Overbuild); extract a shared library only if a third canvas app appears. Confirm.
- Audit-panel pacing: evaluator paced by animator (audit lands in sync, chosen above) vs instant evaluation with animation replay (simpler evaluator, riskier sync). Confirm the paced approach.
- <900 px behavior: require minimum window size in v1, or ship the collapsing audit panel?
- Phase B trigger: is editing required before publishing the sample publicly, or does the viewer+runner clip stand alone?
