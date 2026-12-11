# Unity viewer: two-mode design (agreed 2026-12-10)

Decision taken: the viewer has **two separate modes** that share one board renderer and one engine boundary.

| | **Lab mode** (spectator / research) | **Table mode** (play) |
|---|---|---|
| Who it is for | You, studying AIs, replays and the network | You, playing one seat against 2–5 AIs |
| Information shown | Everything: hidden VP, every dev card, AI explanations | Only what your seat may know (built from `Observation`); opponents' hands as card counts only |
| Speed | Step, 1 … 20,000 actions/s, run to end | Table pace; AI turns animated at Normal / Fast / Instant, skippable |
| Animation | None above a threshold; the view snaps to the state | Event-driven (dice, production, pieces, robber, trades) |
| Camera | Flat, orthographic, top-down | Tilted perspective, gentle zoom/pan; flat toggle |
| Time control | Scrub bar, jump to turn N, replays | No rewind (it is a game); replay saved at the end |
| Overlays | Corner pips, legal moves, network top 3 with scores, per-seat explanations | Advisor hint (on by default, can be turned off), legal placements while choosing |

A start screen picks the mode. Each mode is its own scene state and UI; nothing about one mode leaks into the other's
panels. A finished Table game can be opened in Lab mode (it is just a replay).

## Unchanged rules for the viewer

* The engine DLL owns every rule. The viewer only creates sessions, calls `Step()` / `ApplyHuman()` and reads.
* A Lab session for a seed and policies yields exactly the headless game (`ViewerTests` keeps checking this).
* The engine stays a copied DLL (`unity/sync_engine.*`), so Unity runs the same build the CLI ran.

## Architecture

```
ViewerApp            start screen, mode switch, settings
├─ Session layer     PlaybackSession (unchanged) + TimelineIndex (Lab) / TurnDriver (Table)
├─ ViewState         what may be drawn: SpectatorState (reads Game) | SeatState (reads Observation.For(seat))
├─ BoardView         hexes, tokens, harbours, pieces, robber; Sync(ViewState) — shared by both modes
├─ AnimationQueue    consumes Game.Log events; Table mode only; drained instantly when skipped
├─ BoardPicker       mouse → nearest legal vertex / edge / hex from engine coordinates; ghost preview
├─ Overlays          Lab: pips, legal moves, network advice, explanations
└─ UI (UI Toolkit)   LabPanels | TablePanels (hand, build bar, trade composer, player cards, log)
```

### ViewState: hidden information by construction

Table mode draws only from `Observation.For(humanSeat)` and the masked `PublicEventLog`. There is no code path
from Table panels to `Game`. Lab mode reads `Game` on purpose. This turns STATUS limitation 5 into a guarantee.

**Opponents' hands (decided 2026-12-10): card counts only.** Table mode shows each opponent's total
resource count (`Observation.HandSize(p)`), never the per-type breakdown, as in the physical game. Your own
hand is shown in full. Consequences:

* The event log text in Table mode must not give the breakdown away either: production, discards, steals between
  two other players and trades still name resources (they are public at the table), but no panel totals them
  per opponent. A person can still track hands from the log, as at a real table.
* The AIs still see exact hands (the engine's privileged variant), so they know more than the person. This is
  accepted for now. Hiding hands from the AIs too would be an engine option (`Observation` with counts only),
  and the heuristics and the trained network would need re-checking or retraining under it.
* Lab mode is unaffected: it shows exact hands.

**Advisor (decided 2026-12-10): on by default** in Table mode, as today, with a toggle to turn it off.
Note: the network reads the full `Observation`, which includes every opponent's exact hand. Its advice can
therefore reflect cards the person is not shown (for example, not offering a trade an opponent cannot meet).
Accepted for now; the panel should label the advice as coming from a player that sees every hand.

### Sync model: hybrid

`BoardView.Sync(state)` stays the source of truth and is cheap enough for every frame. Animation is a
presentation layer on top:

1. After each engine step, new `Game.Log` entries are queued.
2. Table mode plays them one by one (dice roll → `Produced` resources fly to player cards → `TurnEnded`).
   While animations are pending, the engine does not step further (the AI "waits" for the table).
3. Skip / fast-forward drains the queue and the board snaps to the state. The board can never disagree with
   the engine, only lag it.

**Table pacing (decided 2026-12-10): a speed-up setting for AI turns.** Settings offer Normal, Fast (about 3×
shorter animations) and Instant (AI turns skip animation and the board snaps, but the queue still pauses on
anything that needs you: your turn, a discard, a robber steal from you, a trade offer to you). The setting
changes only animation durations, never the engine, so a game plays the same at every speed. A one-off
"skip this turn" button stays available at Normal. Your own actions always animate quickly.

Lab mode never queues animations above ~15 actions/s; below that, it may reuse the same queue with short
durations.

### Timeline (Lab mode)

Seeking re-simulates from the replay start (800–1,500 games/s per thread, so any point of one game is
effectively instant). An index of turn starts is built from `Game.Log` (`TurnStarted`) for "jump to turn N".
Keyframes / `Game.Clone()` only if scrubbing feels slow.

### Input (Table mode)

`BoardPicker` works out the nearest vertex/edge/hex from the mouse position using `BoardTopology`
coordinates; no colliders. While a placement is possible, only legal spots (from `HumanLegalActions`) are
highlighted, with a see-through ghost of the piece under the mouse. A click produces a `GameAction` that goes
through `ApplyHuman` like today.

### Trading (Table mode)

One composer: "you give" and "you get" side by side, tap resources to add/remove, live legality from
`IsLegal`. AI answers appear as accept/reject badges on each player card; you then confirm a partner or
withdraw. Answering an AI offer is a small card with the two bundles and Accept / Reject.

### UI

UI Toolkit (UXML/USS) for both modes, so layout scales with resolution and both modes share one stylesheet.
Visual values (player colours, terrain colours, sizes, animation durations) go into a `ViewerTheme`
ScriptableObject. The scene is still built from code, as today.

### Look

Lab keeps today's flat, high-contrast board. Table uses the same layout with a tilted camera, simple low-poly
pieces and soft lighting, in this project's own generic hex style (not the published CATAN art or look).

## Suggested order of work

1. Split `CatanViewer.cs` into the pieces above with no visible change; tests still pass.
   **Done 2026-12-10:** `ViewerController` (session, settings, speed, replays; no drawing), `ViewerStyles`,
   `PlayersPanel`, `InfoPanel`, `AdvicePanel`, `SelfTest`, and a thin `CatanViewer` MonoBehaviour. Checked by
   building the player before and after and running `-selftest -seed 42` on both: same result file and three
   byte-identical screenshots. A batch-mode check of the controller (3, 4 and 6 AI players: Step, pause, game
   equals headless, replay save/load/restart) passed 31/31.
2. `ViewState` (Spectator / Seat) and the start screen with the two modes.
   **Done 2026-12-11:** `Catan.Engine/Runner/GameView.cs` (`Spectator` / `ForSeat`, opponents' hands as counts),
   `PlaybackSession.View()` (seat view until the game ends, then everything), Table event text hides the card
   taken in steals between other players, start screen, Table and Lab controls, Open in Lab after a Table game.
   Board, players panel, info panel and the person's controls all draw from the `GameView`. Checked: 133 NUnit
   tests (9 new in `GameViewTests`), player build, `-selftest -seed 42` (start screen → Table game won in 75 turns
   with 0 refused moves → Open in Lab → replay ends in the same state hash). Note: the public bank still lets a
   person work out the opponents' combined holdings per resource, as at a real table.
3. Move panels to UI Toolkit; check 1280×720, 1920×1080 and a narrow window.
4. `BoardPicker` with ghost previews; remove the IMGUI "+" buttons.
5. Lab: scrub bar, jump to turn, overlays.
6. Table: animation queue, tilted camera, trade composer.
7. Windows standalone build (Mono) checked by hand with a mouse (closes STATUS limitation 9), plus the
   Determinism Report run in that build.

## Open questions

None left. Decided 2026-12-10: Lab + Table modes; opponents' hands as counts in Table mode; advisor on by
default; Normal / Fast / Instant AI pacing; **desktop only** (Windows standalone, Mono scripting backend, the
backend already shown to match the CLI). WebGL is out of scope: it would need IL2CPP, where determinism is
untested (STATUS limitation 7).
