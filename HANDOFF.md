# Policy Studio — HANDOFF

Visual business-rules canvas: Uno Platform + SkiaSharp. Viewer + runner (v1). Built from
`C:\Users\Platform006\POLICY-STUDIO-SPEC.md`.

## Frontend-design pass — "Precision Instrument" (2026-07-08)

Applied `SKIA-SAMPLES-FRONTEND-DESIGN-BRIEF.md` (shared system + Policy Studio section) on
top of the earlier polish pass. Visual-only: theme dictionary, XAML chrome, and the Skia
renderer palette/typography/strokes. No functional/MVUX/navigation/behavior change. Build
stayed 0/0, tests 29/29 green after every section. Four `design:` commits:

1. `design: indigo accent + slate-tinted neutrals + precision type scale` — Material
   Primary/Tint → **indigo** (`#4B5BD6` light / `#6E7CF0` dark); neutrals retinted to the
   brief graphite (bg `#F6F7F9`/`#0F1216`, surface `#FFFFFF`/`#161A20`, surface-2
   `#EDEFF3`/`#1E242C`, ink `#14181D`/`#E7ECF2`, muted `#5B6673`/`#8A94A2`); `OutlineVariant`
   is a real hairline (ink @9% light / white @9% dark → `#1714181D` / `#17FFFFFF`). App.xaml
   gains the type scale: `AppTitleText` (20/700/-0.01em), `SectionMicroLabel`
   (11/SemiBold/+0.09em uppercase, muted), `StatusCaption` (12 muted).
2. `design: command bar title + hairline structure, AUDIT TRAIL micro-label` — command bar
   gains the left **"Policy Studio"** title, a single hairline under the bar (no chrome box),
   asymmetric rhythm (28 before the action group, 12 within it); Run stays the lone accent
   primary; status is the muted 12 caption, right-aligned. Audit panel: **AUDIT TRAIL**
   uppercase tracked micro-label header + a 1px hairline separator (not a card), 24/20
   padding, case summary as muted caption.
3. `design: canvas indigo palette, quieter grid, hairline-weight state strokes` —
   `CanvasColors.xaml` + the static `CanvasPalette` mirror move to indigo accent + the brief
   neutrals + evaluation semantics **off the accent** (pass `#1E9E68` / fail `#C7443A` /
   review `#B8801E`, one set across themes). Dot grid → ~18% light; node depth softened to
   0.10 light / 0.28 dark; evaluated node/diamond stroke → the 1.4 hairline width so **state
   color carries the emphasis, not weight**.
4. `design: indigo picker selection + quiet left-aligned audit empty state` — the segmented
   picker's selection indicator tracked the **WinUI system accent** (OS blue), not Material
   Primary; bound `SystemAccentColor` + `AccentFillColor*` brushes to indigo in App.xaml
   theme dictionaries so the selected segment reads as accent in both themes. Replaced the
   centered ring-glyph audit empty state with a left-aligned `NO RUN YET` micro-label + muted
   teaching line.

**Verified visually** via Win32 `PrintWindow` (PW_RENDERFULLCONTENT) light **and** dark
(dark forced via `AppsUseLightTheme=0`, original value restored after): one indigo accent
(Run + picker selection), slate-tinted neutrals, hairline structure (no boxes), UPPERCASE
tracked micro-labels present (AUDIT TRAIL / NO RUN YET), canvas reads as the hero with a quiet
dot grid, AA contrast both themes. AI-slop test: passes — no gradients/glow/centered-hero/
card-in-card/colored-stripe tells; empty state is instrument-quiet, left-aligned.
**Not re-driven this session** (idle state only; uno-app MCP unavailable to subagent): the
run-state token/relit-accent-edges/pass-fail-review node colors are code-level palette swaps
on the already-verified render paths (the render logic is unchanged; only the hexes moved).

Perf rules held: every `SKPaint`/`SKFont`/`SKImageFilter` (incl. the softened node
drop-shadow) is created once and cached on `GraphTheme`, re-resolved only in `Apply` on theme
change, disposed with the owner; no per-frame allocation added. Preserved: NodeId readonly
struct, `[ReactiveBindable(false)]`, `Condition.Op`, imperative `SelectCase` (no SelectedItem
two-way), Page-level keyboard handler, live-during-drag, token-follows-bezier, 48px framing.

### Redesign gotchas worth keeping

- **Segmented picker selection = WinUI system accent, not Material Primary.** The
  `SegmentedStyle` selection indicator picks up `AccentFillColorDefaultBrush` /
  `SystemAccentColor`, so changing Material `PrimaryColor` alone leaves the pill on the OS
  accent. Fix lives in App.xaml `ResourceDictionary.ThemeDictionaries` (Default/Dark)
  overriding `SystemAccentColor` + `SystemAccentColor{Light,Dark}1-3` + `AccentFillColor*`.
  The exact internal indicator key is not published in the Toolkit docs/source dumps; the
  system-accent override is the reliable route for a single-accent app.
- **CanvasColors.xaml and the static `CanvasPalette` (GraphTheme.cs) must be edited together.**
  XAML is the runtime source (re-resolved on `ActualThemeChanged`); the static palette is the
  fallback AND the source for `AuditKindToBrushConverter`. Divergence = audit glyph colors
  drift from the canvas.

## Design polish pass (2026-07-08)

Applied `SKIA-SAMPLES-POLISH-BRIEF.md` (shared + Policy Studio sections). Build stayed
0/0, tests 29/29 green after every section. Four `polish:` commits:

1. `polish: unify accent` — Material Primary = app accent blue (`#2F7FDB` light /
   `#4C9DFF` dark) in `ColorPaletteOverride.xaml`; purple removed from Primary/Secondary;
   neutrals de-tinted for WCAG AA. Canvas accent nudged to the identical hex in
   `CanvasColors.xaml` + `GraphTheme` so the Run button, picker selection, run token and
   relit edges share one accent. (The "do not edit" tool header on ColorPaletteOverride was
   intentionally dropped — the file is hand-maintained now per the brief.)
2. `polish: node depth` — cached soft drop shadow on `GraphTheme.NodeShadowPaint`
   (`CreateDropShadow(0, 1.5, 5, 5, black a0.14 light / a0.34 dark)`), built once per theme
   in `Apply`, disposed with the owner, **never in RenderOverride**. Node stroke → a0.14 ink
   hairline; labels full-ink 12 Segoe **SemiBold**. Idle edges + arrows muted a0.45; dot grid
   a0.20 light / a0.16 dark. Yes/no edge labels are pass-green / fail-red on an opaque chip.
3. `polish: framing` — initial `Camera.Fit` + F-reframe use a 48px margin (const
   `GraphCanvas.InitialFitMargin`; Camera default/const untouched so its unit test stays
   green). `GraphLayout.SiblingGap` 110 → 132 so the three outcomes don't crowd.
4. `polish: audit + Run` — audit timestamps in Cascadia Mono 10 (tabular); glyph column
   top-aligned/centered; Run button tactile 0.96 press (120ms, ease-out 0.23,1 0.32,1, snaps
   under reduced-motion) + `UseSystemFocusVisuals` focus ring.

**Verified visually** via PrintWindow (PW_RENDERFULLCONTENT) light + dark: accent unified,
node depth present, contrast AA both themes, framing balanced, outcomes uncrowded, edge chips
colored. **Not verified statically** (needs UI driving; uno-app MCP unavailable to subagent):
run-state token/bezier/badges/relit-accent, the press animation, and the focus ring — these
are code-level changes on already-verified paths (build + 29/29 green).

Perf rules held: the drop-shadow `SKImageFilter` and all `SKPaint`/`SKFont` are created once
and cached on the theme, re-resolved only on theme change, disposed with the owner; text via
`SKFont`; no per-frame allocation added (`DrawEdgeLabel` uses `MeasureText` → float + stack
structs only). No architecture/MVUX/state change; NodeId struct, `[ReactiveBindable(false)]`,
`Condition.Op`, and the imperative `SelectCase` case-selection fix all preserved.

## Status

Implementation Plan steps **1–7 complete, all green and runtime-verified.** Step 8 (Phase B
editing) not started.

- Build: `dotnet build PolicyStudio.sln` → succeeded, 0 warnings, 0 errors.
- Tests: `dotnet test PolicyStudio.Tests` → **29/29 passed**.
- Target: `net10.0-desktop` only. Uno.Sdk `6.5.36` (template default).
- **SkiaSharp 4.148.0 CONFIRMED AT RUNTIME.** Managed + native (`SkiaSharp.NativeAssets.Win32`)
  both 4.148.0; the app launches and actively renders the Skia canvas (graph, dot grid, bezier
  edges, animated run, text) with **no managed/native mismatch, no 0xC0000005 AV**. RSS ~230 MB
  with a live GPU surface. **No fallback to 3.119.x needed.** The gating unknown is resolved.

## Runtime verification (step 7) — all spec steps PASS

Verified 2026-07-08. **uno-app MCP was unavailable this session** (its tools never surfaced —
the devserver `--mcp-app` only exposes tools after an app connects, and a subagent can't run
`/mcp` to reconnect). Fell back to: launch the built `PolicyStudio.exe` (Debug) directly +
capture with Win32 `PrintWindow` (PW_RENDERFULLCONTENT — works even when the window is behind
others, which matters because this desktop is contested and steals foreground) + drive the UI
with synthesized `mouse_event`/`keybd_event` after a minimize/restore foreground. Screenshots in
`%TEMP%\ps_*.png`.

1. Launch → MainPage + canvas + audit empty state render (light). ✓
2. Run case A → audit = "Amount $1,840 ≤ $5,000 — pass", "Policy active — pass",
   "Risk score 22 < 60 — pass", "DECISION: AUTO-APPROVE"; taken path relit accent; passed
   diamonds green; status "decision reached · trail exported". ✓
3. Select Claim C → header updates to "Claim C · $560 · expired"; Run → "Amount $560 ≤ $5,000
   — pass", **"Policy expired — fail"** (mentions expired), **"DECISION: DECLINE"**; Policy
   diamond turns red, token relights Policy→Decline. ✓
4. Dark theme (via `AppsUseLightTheme=0`, then restored to 1) renders correctly — dark canvas,
   light-ink nodes, GraphTheme dark palette re-resolved. Light also confirmed. ✓
5. Camera keyboard: `+` zooms in (graph enlarges, crisp), `F` reframes to fit. ✓
6. **Flagged gap fixed & verified:** run token now follows the edge bezier during travel — a
   burst capture caught it riding the Policy→Risk curve upward, not cutting a straight chord.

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

## Commits this session (step 7)

- `1c0970b polish: run token follows edge bezier during travel` — GraphRenderer exposes the two
  cubic control points per edge (`TryGetEdgeControls`) + a shared evaluator (`CubicAt`);
  RunAnimator samples that cubic at the eased travel t (endpoints already matched the edge's
  p0/p3). Allocation-free; falls back to a straight chord if a step has no matching edge.
- `d959837 fix: case picker renders and drives selection into MVUX state` — see next section.

## Exact next action

Step 7 is done. Options: (a) `demo-ready` pass for the recording; (b) begin **Step 8 Phase B**
(needs a spec addendum first — node drag / rewire / condition editor / graph JSON). Nothing is
blocking. If you have the uno-app MCP available (reconnect `/mcp` after a `.sln`-present launch),
re-run the same steps through it for peer-level assertions, but they are already visually
confirmed.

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
- **Token follows the edge bezier** (was straight-chord in v1, fixed in `1c0970b`). RunAnimator
  caches the edge's two control points (from `GraphRenderer.TryGetEdgeControls`) and samples
  `GraphRenderer.CubicAt` at the eased t. Single source of truth: the same c1/c2 the SKPath draws.
- **Case picker is driven imperatively, NOT by SelectedItem two-way binding** (fixed in `d959837`).
  Two runtime-only traps the build can't catch:
  1. `utu:TabBar` is a stretch-fill strip — in a `Width="Auto"` grid column it measures against
     infinite width and collapses to **zero width** (whole picker invisible). It needs an explicit
     `Width` (currently 240). Applies to any TabBar in an Auto/hugging column.
  2. The generated bindable exposes `Selected` as a nested `BindableTestCaseViewModel` with a
     **private setter**, so `SelectedItem="{Binding Parent.Selected, Mode=TwoWay}"` can't write a
     `TestCase` back — `Run` (`await Selected`) always saw the default case. Fix: `SelectedIndex`
     seeds the default, `OnCaseSelectionChanged` pushes the picked `TestCase` into the state via
     `RuleGraphModel.SelectCase` (`Selected.UpdateAsync(_ => tc)`), which also clears the trail.
     Picker item label is now `Name` (compact); full detail shows in the audit header
     `Selected.Display`. Do not restore the two-way binding — it silently no-ops.
- SkiaSharp-4 `SKPath` in-place mutation is obsolete (wants `SKPathBuilder`); suppressed with a
  documented `#pragma warning disable CS0618` in GraphRenderer because SKPathBuilder would
  allocate per frame and break the no-allocation render rule.

## Accepted risks / deferred (from SPEC Unresolved Questions)

- **<900 px behavior:** v1 requires ≥900 px; audit panel does not collapse (accepted default).
- **Phase B** (node drag / rewire / condition editor / graph JSON persistence) out of scope.
- Capacity Planner is a **separate** parallel project — no shared code (copy-don't-abstract).
