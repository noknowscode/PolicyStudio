# Policy Studio — Phase B SPEC (addendum)

Extends `POLICY-STUDIO-SPEC.md`. Phase A (viewer + runner) is built, runtime-verified, and committed. Phase B turns the read-only rule graph into an **editable** one: move nodes, rewire edges, edit conditions, and save/load graphs as JSON. Read the base spec first — its Architecture/Design/Interaction decisions are inherited and only the deltas are stated here.

**Inherited and unchanged:** MVUX; single `MainPage`, no Navigation Extensions; `SKCanvasElement` renderer/element split; SkiaSharp 4.148.0 (runtime-confirmed); copy-don't-abstract (no shared library with Capacity Planner); `NodeId` stays a plain `readonly struct`; data records keep `[ReactiveBindable(false)]`; `Condition.Op` (not `Operator`).

---

## Architecture Brief (deltas)

### The editing-state problem

The base spec keeps the graph as an immutable `IFeed<RuleGraph>` loaded once from the catalog. Phase B needs the graph to be **mutable and user-owned**, while runs still consume an immutable snapshot.

**Decision:** promote the graph from `IFeed` to `IState<RuleGraph>`.
- `public IState<RuleGraph> Graph => State.Async(this, Catalog.LoadGraph);` (was `Feed.Async`).
- All edits are `Graph.UpdateAsync(g => g.With…(...))` on immutable records — same pattern Capacity Planner uses for `Schedule`. Undo is a bounded snapshot stack of prior `RuleGraph` values inside the model (10 entries), identical to Capacity Planner's `BoundedUndoStack` (copy it; do not extract a shared type).
- A run reads `await Graph` at `Run` start, so it always evaluates the current edited graph.

**Transient edit state stays out of MVUX** (same rule as pan/zoom): the in-progress node drag, the half-drawn edge (from-node + live pointer end), and the marquee selection live in plain fields on an `EditController` in `Interaction/`. Only the *commit* (drop a node, complete an edge, delete a selection) round-trips through `Graph.UpdateAsync`.

### New records / operations (immutable, `with`-based)

- `RuleGraph` gains pure operations, each unit-tested: `WithNodeMoved(NodeId, SKPoint)`, `WithEdgeAdded(NodeId from, NodeId to, bool? on)`, `WithEdgeRemoved(edge)`, `WithNodeUpdated(NodeId, Condition)`, `WithNodeRemoved(NodeId)` (cascades its edges), `WithNodeAdded(RuleNode)`.
- `RuleNode` gains a persisted `SKPoint Position` (Phase A computed positions via `GraphLayout`; Phase B stores them so user layout survives save/load). `GraphLayout` becomes the **initial** auto-layout for graphs without stored positions, and the "re-layout" command; it no longer runs every load.
- `GraphValidation` (new, pure): returns structural problems — unreachable nodes, conditions with no outgoing edge for a result, outcome nodes with outgoing edges, cycles. Surfaced as non-blocking warnings (edits are never prevented, only flagged), consistent with the base spec's "never crash the run loop" stance.

### Services (deltas)

- `IRuleGraphFileService` (new): Save/Load `RuleGraph` as JSON. Reuse Capacity Planner's persistence learnings verbatim (copy, don't share): `FileSavePicker`/`FileOpenPicker` on the UI thread via `DispatcherQueue.TryEnqueue` + `TaskCompletionSource`; `InitializeWithWindow` on WinAppSDK; a **compact** `JsonSerializerOptions`; a typed `InvalidGraphFileException` for the error state. `NodeId`/`SKPoint` need explicit `JsonConverter`s (or DTOs) since they are structs — mirror Capacity Planner's `JobDto` pattern.
- `IRuleCatalogService` unchanged (still seeds the starter graph + 3 cases).

### Testing (deltas)

- xUnit for every new `RuleGraph` operation and `GraphValidation` rule (target: the ~7 operations + 5 validation rules, ~20 new tests on top of the existing 29).
- Editing is pointer-driven, so runtime verification inherits the base spec's synthetic-input limitation: **assert against the model, not the canvas** — after an injected edit, read back `await Graph` (exposed for test via a debug hook) and assert structure. The graph-JSON round-trip is the drag-free persistence verification path, same role Save/Load plays in Capacity Planner.

---

## Design Brief (deltas)

Editing chrome must read as a distinct mode without adding a second screen.

- **Mode affordance:** a segmented `View / Edit` toggle in the command bar (Toolkit `TabBar`, segmented style — same control as the case picker). In Edit mode the dot grid brightens one step and a thin "EDIT" pill appears; in View mode the canvas is exactly Phase A.
- **Editing palette:** a slim left rail (collapsible, ≤56 px) appears only in Edit mode with add-node affordances (Condition, Outcome). Do not add a second window or a dialog-heavy flow.
- **Selection & handles:** selected node draws an accent ring + 8 small square resize/no-resize handles are **out of scope** (nodes are fixed-size); selection shows a delete affordance and a drag cursor. Edge hover shows a delete target at its midpoint.
- **Condition editor:** an inline flyout anchored to the node (plain XAML `Flyout`, still no router) with three controls — field (`ComboBox`), operator (`ComboBox`), operand (`NumberBox`) — bound to a scratch `IState<Condition>` committed on "Apply". Reuse Material input styles; no custom controls.
- All new colors/brushes go in the existing app-level dictionary (the base spec's plain root-level dictionary; not `ColorPaletteOverride.xaml`). Both themes.

---

## Interaction Brief (deltas)

### Flows

1. **Enter Edit:** toggle View→Edit; grid brightens, palette rail slides in (180 ms), existing run visuals clear.
2. **Move node:** press a node, drag (snaps to the 26 px dot grid), drop → `WithNodeMoved` commit. Ghost at origin during drag (reuse the delta-chip pattern conceptually; here just a dashed origin outline).
3. **Draw edge:** press a node's output edge-stub, drag to a target node; a live rubber-band Bézier follows the pointer; drop on a valid target → a "yes/no/—" picker (tiny inline segmented) if the source is a condition, then `WithEdgeAdded` commit. Dropping on empty space cancels.
4. **Edit condition:** double-click a condition node → inline flyout; Apply commits `WithNodeUpdated`; the node label re-renders.
5. **Delete:** select node/edge → Del key or the inline delete target → `WithNodeRemoved`/`WithEdgeRemoved` (node delete cascades edges, with an Undo-able snapshot).
6. **Validate:** structural warnings render as amber badges on offending nodes/edges live; hovering shows the reason. Never blocks editing or running.
7. **Save / Load / New / Re-layout / Undo:** command-bar buttons. Load into an invalid file → base spec's error template. Re-layout runs `GraphLayout` and animates nodes to new positions (300 ms ease-out).
8. **Run in Edit mode:** allowed — runs the current edited graph; the run animation is identical to Phase A.

### Input / states / motion

- Keyboard: Del deletes selection; Ctrl+Z undo; Esc cancels an in-progress edge/drag; the base spec's camera keys still apply.
- Empty graph (user deleted everything): canvas shows "Add a node to start your rule graph" + the palette.
- Edge-draw rubber band: allocation-free per-frame (cache the scratch path, evaluate by formula), animation timer runs only while dragging — same discipline as Phase A's token.
- Motion numbers reuse Phase A's table; new ones: palette slide 180 ms ease-out; re-layout node move 300 ms ease-out cubic; handle/selection ring fade 120 ms.
- Accessibility: the audit panel is Phase A's mirror; Phase B adds a keyboard-navigable node list (Tab cycles nodes, Enter opens the condition editor) so editing is not pointer-only — this is the a11y story for the editor and must ship with it, not after.

### Runtime verification (deltas)

Same tooling caveats as Phase A. Drive: enter Edit, inject a node move, read back `await Graph` and assert `Position` changed; inject an edge add, assert edge count; edit a condition via the flyout controls (these ARE in the automation tree — real peers), assert the node's condition; Save → New → Load, assert the round-tripped graph equals the edited one; Run the edited graph, assert the decision changed as expected.

---

## Implementation Plan

1. **Promote Graph to IState + operations + tests** — `Feed`→`State`, add the `With…` operations, `RuleNode.Position`, `GraphValidation`; unit tests green before any UI. `feat: editable rule graph model`
2. **Edit mode chrome** — View/Edit toggle, palette rail, grid brightening, selection ring rendering. `feat: edit mode shell`
3. **Node move** — `EditController` drag (off-MVUX), snap, ghost, commit; undo stack. `feat: node move editing`
4. **Edge draw/delete** — rubber-band Bézier, valid-target hit test, yes/no picker, edge delete targets. `feat: edge editing`
5. **Condition editor** — inline flyout, scratch state, Apply commit, node relabel. `feat: condition editor`
6. **Validation + persistence** — live structural warnings; `IRuleGraphFileService` Save/Load/New/Re-layout with error state; JSON converters for structs. `feat: graph validation + persistence`
7. **Editor a11y + verify** — keyboard node navigation, Del/Undo/Esc, full runtime pass. `feat: editor keyboard + verify`

Estimated 3–4 weeks part-time on top of Phase A.

## Unresolved Questions

- Node resize / free-form sizing: out of scope (nodes are fixed-size by kind) — confirm that's acceptable for the sample's story.
- Multi-select + marquee: ship in v1 of Phase B, or single-select first? (Plan assumes single-select; marquee is a fast follow.)
- Graph JSON schema versioning: add a `schemaVersion` field now for forward-compat, or defer? (Recommend adding it now — one line, cheap.)
- Does Phase B gate publishing the sample publicly, or does the Phase A viewer+runner clip stand alone as the headline and Phase B ship as a follow-up post? (Base spec's open question, still open.)
- Re-layout animation vs instant: animation is nicer but adds a transient timer path — accept the small cost, or make re-layout instant?
