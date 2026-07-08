# Policy Studio — HANDOFF

Visual business-rules canvas: Uno Platform + SkiaSharp. Viewer + runner (v1). Built from
`C:\Users\Platform006\POLICY-STUDIO-SPEC.md`.

## Status

Implementation Plan steps **1–6 complete, all green.** Step 7 (runtime verify + demo polish)
and step 8 (Phase B editing) not started.

- Build: `dotnet build PolicyStudio.sln` → succeeded, 0 warnings, 0 errors.
- Tests: `dotnet test PolicyStudio.Tests` → **29/29 passed**.
- Target: `net10.0-desktop` only. Uno.Sdk `6.5.36` (template default).
- **SkiaSharp 4.148.0 opt-in worked** (`<SkiaSharpVersion>4.148.0</SkiaSharpVersion>`).
  Managed + `SkiaSharp.NativeAssets.Win32` both resolve to 4.148.0; no Lottie assert fired,
  so `UnoDisableLottieSkiaVersionCheck` was not needed. No fallback to 3.119.x required.

## What each commit delivered

1. `chore: scaffold policy studio` — unoapp preset trimmed to desktop; UnoFeatures
   `Material;Toolkit;Hosting;MVUX;SkiaRenderer`; SkiaSharp pinned; guarded `SKCanvasElement`.
   `.mcp.json` copied to project root.
2. `feat: rule graph domain + evaluator` — immutable records, `RuleEvaluator` (pure
   `IAsyncEnumerable` walk, injectable `StepPacer`, error-step-not-throw), seeded catalog.
3. `feat: graph canvas + camera` — `GraphLayout` (layered DAG), `GraphRenderer` (grid, bezier
   edges, nodes), `GraphTheme` (cached paints/fonts, dark/light), `Camera`, `GraphHitTester`.
4. `feat: mvux graph + audit state` — `RuleGraphModel`, segmented case picker (two-way),
   FeedView load/error, audit `ItemsRepeater` + empty state + glyph/brush converters.
5. `feat: test run animation` — `RunAnimator` (pacer + DispatcherTimer), token/spinner/badge/
   shake/stamp/relight, reduced-motion path; `RunTimings`/`RunState` pure + tested.
6. `feat: run robustness` — guarded Run loop, mid-run error handling, reset cancels in-flight.
   (+ warning cleanup: CS0618 SkiaSharp-4 SKPath-obsolete pragma in GraphRenderer.)

## Exact next action (step 7 — runtime verify)

Runtime was never launched (this session's bar was build + unit tests). Do the `uno-verify`
pass from SPEC "Runtime verification steps":
1. `uno_app_start`; snapshot MainPage + canvas + audit empty state; screenshot.
2. Peer-invoke Run (Button peer invokes are flaky — retry on "Failed"); wait ~4 s for case A;
   assert audit list has 4 entries ending in `DECISION: AUTO-APPROVE`.
3. Select case C via segmented peer; Run; assert `DECISION: DECLINE` and entry 2 mentions
   "expired".
4. Theme toggle; screenshot both themes (light palette already implemented).
5. Camera pan/zoom cannot be MCP-drag-injected — verify via keyboard peers (+/-/F) + screenshot.

## Tricky state / decisions to know

- **NodeId is a plain `readonly struct`, not a record.** The MVUX bindable generator emits a
  `BindableNodeIdViewModel` for any public record it reaches through a feed, and that generated
  code fails to compile against a record *struct* (`?`/`??` on a value type). A record struct
  also can't carry `[ReactiveBindable(false)]` (attribute invalid on structs). Making NodeId a
  non-record struct makes the generator skip it. Do not revert this to a record.
- **Data records carry `[ReactiveBindable(false)]`** (RuleGraph/RuleNode/RuleEdge/EvaluationStep,
  Condition). They are displayed through FeedView `Data.X` reflection binding, never edited as
  nested bindable surfaces. Keep it — removing it re-triggers the NodeId generator failure.
- **`Condition.Op`** was renamed from `Operator` — the generator lowercases the first letter and
  `operator` is a C# keyword (broke generated code). Keep it `Op`.
- **Test project links domain sources** (app head is Uno.Sdk, can't be ProjectReferenced by a
  plain test project). It links *explicit* files, NOT `Models\*.cs` (that glob would pull in
  `RuleGraphModel.cs`, which needs MVUX). `ReactiveShims.cs` provides a compile-only
  `[ReactiveBindable]` symbol so the linked records compile without the Reactive UI package.
- **Run reset path:** the Run button `Click="OnRunClick"` (view-side) calls `_canvas.ResetRun()`;
  the bound `Run` command clears the audit. Keyboard Run is NOT wired yet — if you add it
  (Space / Ctrl+Enter per SPEC), route it through the same reset or the canvas won't clear.
- **Pacing = animator-driven** (accepted default): the evaluator awaits `RunAnimator.Pace` per
  step, so audit lines land in sync with visuals. `RunAnimator.Pace` marshals to the UI thread
  via `DispatcherQueue.TryEnqueue` and a `TaskCompletionSource`.
- **Token travels a straight line** between node boundary points (not the bezier curve) in v1 —
  visually a moving dot; acceptable for the clip. Edge *relight* uses the real cached bezier.
  Upgrade to bezier-sampled token motion in polish if desired.
- SkiaSharp-4 `SKPath` in-place mutation is obsolete (wants `SKPathBuilder`); suppressed with a
  documented `#pragma warning disable CS0618` in GraphRenderer because SKPathBuilder would
  allocate per frame and break the no-allocation render rule.

## Accepted risks / deferred (from SPEC Unresolved Questions)

- **<900 px behavior:** v1 requires ≥900 px; audit panel does not collapse (accepted default).
- **Phase B** (node drag / rewire / condition editor / graph JSON persistence) out of scope.
- Capacity Planner is a **separate** parallel project — no shared code (copy-don't-abstract).
