# ConveyorBelts v2: belt revamp (one belt, motor tiers, ports on the belt)

Status: **implemented on feat/belt-revamp** (2026-12-28) · Branch: `feat/belt-revamp` · Builds on `main` (`97db1bc`).

Legend: **[You]** = your requirement or answer. **[Call]** = my decision, open to correction.
Where this document disagrees with `PLAN.md` or the v1.1 design, this document wins.

---

## 1. Intent

Fewer buildings and a layout that reads at a glance. There is one belt. Speed comes from the motor. Everything
that moves items on or off a belt is a **port that lives on the belt tile**, configured per tile, drawn as an
animated overlay.

### Goals
1. One belt type; the only upgrade is the motor **[You]**.
2. Every belt tile is selectable and has a **Config** tab for its ports **[You]**.
3. A tile has a **tail** (input) and a **head** (output). Each is **end** or **mid** depending on its neighbours in
   the row **[You]**.
4. Side ports (left, right): input, output or disabled; open by themselves next to a recognizable machine **[You]**.
5. The head becomes a port when it faces a recognizable machine; an end-head with nothing there drops the item on the
   ground **[You]**.
6. Belt drawn from two animated sets per tile (tail + head), port drawn from one animated set on top **[You]**.
7. Config UI laid out by direction (front on top, left, right), with a filter per direction (whitelist or
   blacklist), using the existing filter UI **[You]**.

### Non-goals
- Migrating old saves: old belts, motors' tier-less state and the three port buildings are play-test content **[Call]**.
- Final art. Placeholder sets are generated; yours replace them file for file.
- Balance numbers (speeds, stacks, power, costs) stay placeholders.
- Drawing the item in the arm's grip while it travels (the arm animates, the item moves in one step) **[Call]**.
- Underground belts, curved corner art.

### Anti-goals
- A port that moves anything before the player allowed it: side ports start with nothing allowed **[You: "Idle
  until set"]**.
- Item loss or duplication in any hand-over.
- A port that pulls a live pawn, takes materials out of a construction frame, or breaks a pawn's reservation
  (inherited from v1.1).
- A belt that needs a port (and its arm) to turn a corner: belt-to-belt hand-over stays direct.

---

## 2. Buildings

| Building | defName | Notes |
|---|---|---|
| Conveyor belt | `CB_Belt` | 1 steel. No tier. Selectable, Config tab. |
| Belt motor | `CB_BeltMotor` | 1.5 tiles/s, stack 10, 5 W per tile. 10 steel, 1 component. |
| Fast belt motor | `CB_BeltMotor_Fast` | 3 tiles/s, stack 25, 10 W per tile. 20 steel, 2 components **[Call]**. |
| Express belt motor | `CB_BeltMotor_Express` | 6 tiles/s, stack 75, 20 W per tile. 30 steel, 4 components **[Call]**. |

**Removed:** fast and express belts, Input Port, Output Port, Pusher Port, and their tabs, gizmos, textures and debug
actions. The belt's Upgrade / Downgrade buttons move to the motor.

**Consequence [told you, accepted]:** nothing is a haul destination any more. Items get onto a belt only through a
port pulling from storage, a machine or the cell beside it (or the debug seed actions).

### Motors
- A motor drives the line it faces, as today. Motor power = 20 W + tiles × its per-tile watts + 25 W per open port on
  the line **[Call]**; 5 W on standby.
- The line runs at its **driver's** speed and stack limit. Driver = the powered motor with the highest tier facing the
  line; ties go to the first built **[Call]**. No powered motor: the line stops, ports on it stop.
- Motor gizmos: Rotate motor (as today), Upgrade / Downgrade showing the target motor's picture. The swap is an
  ordinary replace-blueprint on the motor's cell (the line stops while it is rebuilt); god mode swaps at once.

---

## 3. Tail, head, end, mid **[You]**

A **line** is a straight run of same-direction belts (already how motors find what they drive).
- Tail is **mid** when the tile behind is a belt of the same direction, else **end**.
- Head is **mid** when the tile in front is a belt of the same direction, else **end**.
- So a turn starts a new line: the tile before a turn has an end-head even though it feeds a belt, and the corner
  tile has an end-tail even though it is fed from its side.

What the head does, in this order:
1. **A belt in front** (same direction, or sideways into it, never head-on): hands the item straight to it. No port,
   no arm. This is how corners and merges work, exactly as today.
2. **A recognizable machine in front:** the head is a **front port** and pushes into the machine (§4).
3. **Anything else:** the item is placed on the cell in front (merging with a matching stack there). If that cell
   cannot take it (full, a wall), it waits and the belt backs up **[Call]**. A stockpile zone counts as ground here.

---

## 4. Ports

A port is a setting of a belt tile, not a building. Three directions, relative to the belt: **front**, **left**,
**right**. The tail has no port.

| | Front | Left / Right |
|---|---|---|
| Exists when | the head faces a recognizable machine | the side is set to Input or Output |
| Mode | always output | Disabled / Input / Output |
| Filter default | blacklist, empty: allows everything | whitelist, empty: allows nothing |

### 4.1 Recognizable machine
Reuses what the pusher recognised (v1.1 §3.2-3.3), per direction:
- **Takes items (output target):** storage buildings and hoppers (all their cells), fuel users, fermenting barrels
  (wort), graves, construction frames, a stockpile-zone cell, and a belt that is not pointing into the port.
- **Gives items (input source):** storage buildings (all their cells), a building's standard container (transport
  pods, caskets without the person, graves), a fermenting barrel's finished beer (whole batch only), a stockpile-zone
  cell, or loose items lying on the cell beside the belt, plain floor included (as the pusher did; only a side the
  player set to Input by hand ever does this, auto-open never opens toward floor) **[Call]**.
- A belt is never an input source: belts hand over to each other directly (§3).
- Never: live pawns, materials out of a frame, reserved items, plain ground as an output target.
- Forbidden items are pulled (the v1.1 default); the per-pusher toggle is gone **[Call]**.

For **auto-open** and for the **front port**, "machine" is narrower: a *building* that takes or gives, not a zone,
not loose items, not a belt, not a construction frame **[Call]** (frames would make ports blink open and shut beside
every building site).

### 4.2 Auto-open **[You]**
Each side starts in **auto**. While auto: next to a machine that takes → Output; next to one that only gives → Input;
otherwise Disabled. Storage both gives and takes → Output **[You: idle until set]**. Auto is re-checked when the belt
is built and whenever a building next to it appears or goes. The first time the player changes that side's mode or
filter, auto ends for that side and nothing changes it again except the player (or a paste).

### 4.3 How a port moves an item
All ports work at the **tile centre** and need the line running (motor powered).
- **Arm cycle:** one hand-over per cycle. Cycle length = the time an item needs for half a tile at the line's speed
  (20 / 10 / 5 ticks) **[Call]**, so an arm keeps up with a full belt.
- **Output (side or front):** when an item reaches the centre and this port allows it and the target has room, the
  port takes as much of the stack as the target takes; the rest stays and is looked at again. The item leaves the
  belt when the cycle starts.
- **Input (side):** when the machine holds an allowed item and the tile centre is free (no other item in the tile
  except one waiting at the very end or one just entering), the arm starts a cycle and the item lands on the centre
  when the cycle ends (it is re-checked then; if it is gone, nothing happens). While the arm is out, items coming
  into the tile wait behind the centre, so the place stays free **[Call, added while building]**. At most one line-stack per cycle. Items
  that came in through an input skip the same tile's **side** outputs and carry on to the head **[Call]**.
- **Items already at the head** (they came in through an input on this tile, or were past the centre when a machine
  was built in front): the front port takes them from the head too, under the same filter, room and arm rules, so a
  one-tile belt with a shelf beside it and a machine in front works as the old pusher did **[Call]**.
- Nothing is ever held: a part the target refuses goes back where it came from.

### 4.4 Which exit an item takes
Exits of a tile: left output, right output, front (the head, whatever is in front).
At the centre, for each item, in order:
1. A **side output** that allows it and whose target has room takes it (two such sides take turns). If its arm is
   busy, the item **waits** at the centre.
2. Else, if the tile has a **front port** and the front filter allows it: the front port takes it when the machine
   has room; otherwise the item waits at the centre (belt backs up).
3. Else, if the **front filter allows** it: it carries on to the head (a full side target never blocks a line whose
   front is open: overflow passes on).
4. Else (front refuses it): it waits at the centre if some side output's filter allows it (until that side has
   room); if no exit allows it at all it carries on to the head and stays there, blocking the belt. That is a
   mis-set filter and is visible as a stopped item.

The **front filter** gates every way out of the head: handing to the next belt, the front port, and dropping on
the ground.

---

## 5. Config tab **[You]**

A belt tile shows a **Config** inspector tab and a **Config** gizmo that opens it.

```
Conveyor belt                                        [Rotate]
                        Front
                   → Shelf            (or "Belt", "Ground", "None")
                   [ Filter: all ]

   Left                 ┌───────┐                Right
   → Fueled stove       │   ▲   │                → None
   [ Output      ▾ ]    │ belt  │                [ Disabled   ▾ ]
   [ Filter: 3 items ]  └───────┘                [ Filter: none ]
──────────────────────────────────────────────────────────────
Left filter            (•) Whitelist  ( ) Blacklist   [All] [None]
[ search…                                                    ]
┌ Categories ─────────────────┐ ┌ Allowed (3) ───────────────┐
│ …the existing filter panes… │ │ …                          │
└─────────────────────────────┘ └────────────────────────────┘
```
- Front is always on top; left and right are the belt's own left and right. **Rotate** turns the belt a quarter turn
  clockwise in place (items stay, settings stay with their side); the picture does not turn **[You]**.
- Each direction shows what it currently sees ("→ Shelf"), "None" when nothing.
- Left / Right: a mode button (Disabled / Input / Output). Front has no mode.
- Each direction has a **Filter** button showing a short summary; clicking it selects that direction, and the lower
  half of the tab is the existing filter editor for it, plus a **Whitelist / Blacklist** switch. In blacklist mode
  the right pane reads "Blocked (n)" **[Call]**.
- Gizmos on a belt: Select line (as today), Config, Copy / Paste (all three directions at once; a paste ends auto on
  both sides) **[Call]**.
- Inspect line: "Line: 8 tiles, running · Items: steel x10".

---

## 6. Drawing **[You]**

All textures are **256×256**, authored for a belt heading **north** (up), and rotated in code. Every layer is drawn
full-tile on the same spot, no offset.

| Set (folder under `Textures/ConveyorBelts/`) | Frames | Paints |
|---|---|---|
| `Belt/Tail_End/` | `0.png` … `3.png` | the back half of the tile, with the belt's rear end |
| `Belt/Tail_Mid/` | 4 | the back half, running on to the tile behind |
| `Belt/Head_End/` | 4 | the front half, with the belt's front end |
| `Belt/Head_Mid/` | 4 | the front half, running on to the tile in front |
| `Port/` | `0.png` … `7.png` | the arm: frame 0 at rest over the centre, out to the top edge, and back |

- A tile = one tail set + one head set, picked by §3.
- **Belt animation:** 4 frames move the pattern by one segment; a tile is 6 segments, so 24 frame steps per tile of
  travel. A running line steps at its speed; a stopped line shows frame 0. The step rate is capped at one frame per
  screen frame so fast lines never appear to run backwards **[Call]**; items always move at true speed.
- **Port:** authored as the *front* port (arm reaching up); turned a quarter left or right for the side ports. Shows
  frame 0 when idle and plays the set once per hand-over. Input and output look the same.
- The loader takes however many numbered frames a folder holds, so a set can grow later without code changes
  **[Call]**.
- Placeholder art for all five sets and the three motors is generated by `tools/make_textures.py`.
- The belt's build icon and blueprint use a single still (`Belt/Icon.png`) **[Call]**.

---

## 7. Approaches considered

**Where port logic lives**

| | Approach | Trade-off |
|---|---|---|
| **A (chosen)** | Ports are per-tile settings on the belt building; the game-free belt simulation gains three small things (a stop-at-centre gate, a centre insert, a list of items waiting at an open end) and the existing pusher source/target code does the machine side. | Keeps the simulation unit-testable and reuses the v1.1 machine handling unchanged. The port pass runs after the simulation each tick. |
| B | Keep port buildings, restyle them to look attached to belts. | Least code, but ports stay their own tiles, which is what you asked to remove. |
| C | Put machine hand-over inside the simulation via callbacks. | One pass, but the simulation would call into game code mid-tick; today's rule that callbacks never change belts would be hard to keep. |

**How belts are drawn**

| | Approach | Trade-off |
|---|---|---|
| **A (chosen)** | Draw visible belt tiles each frame from the map component (two quads per tile, plus a quad per open port), frame picked per line. | Simple, exact, rotation in code. Cost grows with tiles on screen; measured with the existing perf actions. |
| B | Bake belts into the map mesh and swap the shared texture each frame. | Nearly free per tile, but depends on how this engine batches and atlases map textures; risky. Fallback if A is too slow. |

---

## 8. Testing
- Unit tests (simulation only): motor tier picks speed and stack; highest powered tier drives; the centre gate stops,
  releases and holds; centre insert spacing; front filter blocks hand-over; items waiting at an open end are
  reported; no sinks.
- In game (RimTestHarness, headless): shelf → side input → belt → front port → shelf; side output with a whitelist
  (sorter) and overflow passing on; front filter + side output (splitter that waits); end-head drops on the ground
  and waits when the cell is full; auto-open next to a shelf (Output, nothing moves) and next to a fuel user;
  auto ends after a manual change; Rotate keeps items and settings; motor upgrade changes line speed; unpowered
  line: ports idle; save/load mid-flow; wealth; perf layout (2,000 tiles).
- Manual window checks for you: the animations, the Config tab's clicks, port overlay orientation on all four
  rotations.

## 9. Left to the builder
Exact altitudes, how neighbour changes are detected, tick throttling of idle inputs, translation keys, which debug
actions survive, placeholder art details, as long as the behaviour above holds.
