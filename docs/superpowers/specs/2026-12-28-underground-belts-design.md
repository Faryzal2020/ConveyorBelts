# ConveyorBelts v2.2: underground belts

Status: **design, awaiting approval** (2026-12-28) · Branch: `feat/underground-belts` (to be created) · Builds on the
v2 and v2.1 designs; where they differ, this one wins.

Legend: **[You]** = your requirement or answer. **[Call]** = my decision, open to correction.

## Intent
Carry a belt row past things a surface belt cannot cross (walls, rock, buildings, other belt rows) by sending it
below ground between two one-tile ports **[Call: my reading of why]**. It costs noticeably more than surface belt,
in materials, work and power, and more the further it goes **[You]**.

## Goals
1. Two new one-tile buildings, an **entrance** (input) and an **exit** (output), always joined in a straight line
   **[You]**.
2. Items that go in are not drawn, travel at belt pace (never instantly), and come out at the exit **[You]**.
3. When the belt stops, buried items stay buried: nobody can see, reach or take them **[You]**.
4. The pair's price counts every tile between the ports: more work, steel, stone blocks and power per tile, on top
   of the ports' own price **[You]**.
5. The pair is one thing: deconstructing either port removes both and gives back the buried items, and takes
   longer the longer the tunnel is **[You]**.
6. The tunnel is part of the row it sits in. One motor drives the belt before it, the tunnel and the belt after it
   **[You]**. Your example: rows A and B, 5 tiles each, 10 tiles apart, a motor on A. With an entrance after A's
   head and an exit before B's tail, A, the tunnel and B run off that one motor.
7. The connection is shown only while one of the ports is selected **[You]**.

## Non-goals
- Turns, branches or more than two ports per tunnel.
- Side ports, filters or a Config tab on the ports **[Call]**.
- Feeding an entrance from anything but the belt behind it (no storage or machine behind it, no hauling into it)
  **[Call]**.
- Placing a port on top of an existing belt tile. Ports go on free cells; remove the belt tile first **[Call]**.
- Final art. The cover art is a placeholder you replace.
- Migrating anything: the feature is additive and old saves load unchanged.

## Anti-goals
- Items teleporting, or arriving faster than a surface belt of the same length would carry them.
- A way to get at buried items without deconstructing (right-click, hauling, a stopped line spilling them).
- A port standing alone as a working building.

## 1. What the player sees

**Placing.** One tool, "underground belt", in the conveyors tab **[Call]**. Click the entrance cell, then the exit
cell. The exit snaps onto the straight line from the entrance along whichever axis the mouse is further along. Items
travel from the first click to the second. Right-click or Esc with the first click pending clears only that click,
as with the belt tool.

While the first click is pending, the ghost shows both ports, a line between them, and the price of the whole pair
next to the mouse: buried tiles, steel, blocks, work. The ghost is red and the click refused when:
- there are fewer than 1 or more than **16** buried tiles between the ports **[Call]**;
- either port cell is not free in the way a belt tile needs (same rules as placing a belt tile);
- the tunnel would run along another tunnel (see §3).

Anything may sit above the buried tiles: walls, rock, buildings, water, other belts, other tunnels' ports **[Call]**.

**The ports** (art authored for a row heading north, rotated in code, like the belt sets):
- Entrance: the animated **tail** belt half on the back half of the tile, and a still cover on the front half
  **[You]**.
- Exit: a still cover on the back half, and the animated **head** belt half on the front half **[You]**.
- The belt half is "end" or "mid" by its surface neighbour, exactly as on a belt tile, and animates with the row.
- The cover is drawn above items. An item is drawn only while it is on the open half of a port tile: the first
  half of the entrance, the second half of the exit **[Call]**.
- The ports are made of stone blocks, but the cover is not tinted by the kind of stone **[Call]**.

**Selecting** either port draws a line between the two and highlights the partner **[You: only when clicked]**. The
inspect pane shows the tunnel length, how many stacks are buried, and running or stopped. A port with no built
partner says so.

**Not available on a port:** the Config tab, Copy / Paste, Rotate. "Select line" stays.

## 2. Behaviour

- **One row.** Entrance, buried tiles and exit belong to the row they are in. The row's driving motor moves them at
  its speed and stack limit. A motor may face a port tile. "Driving N tiles" on the motor counts buried tiles.
- **Power.** The driving motor pays **3×** its per-tile watts for each buried tile (15 / 30 / 60 W by tier)
  **[Call]**. The two port tiles cost what a belt tile costs.
- **Travel.** An item crosses each buried tile in the time a surface tile takes. Each buried tile holds two stacks,
  like a surface tile **[Call]**. When the exit is blocked, the tunnel fills up and the row backs up behind it.
- **Entrance.** Takes items only from the belt directly behind it. A belt running into its side waits. It has no
  tail port.
- **Exit.** Takes items only from its tunnel. A surface belt pointing at it from behind or from the side waits.
  Its head acts like a belt head: it hands to a belt in front, pushes into a machine in front (shown as a front
  port, everything allowed, no filter to set), or puts the item on the ground in front.
- **Stopped row.** Nothing moves; buried items stay where they are.
- **Taking items by hand.** The right-click "Pick up" / "Haul" menu lists only items that are drawn. Buried items
  and items under a cover are not listed, and a pawn who arrives after the item went under gets nothing.
- **Buried items** keep rotting (at the temperature of the entrance cell **[Call]**) and count toward colony
  wealth, like every belt item.
- **Unfinished pair.** Until both ports are built, the entrance accepts nothing (the belt behind it backs up) and
  the exit is an empty tile.
- **Rotation.** A port's direction is fixed when placed. Laying a belt path over a port skips it if the direction
  matches and refuses that tile otherwise.

## 3. Pairing rules

- A pair is an entrance and an exit facing the same way, in one straight line, with 1 to 16 cells between them.
- **Tunnels may cross at right angles. They may not run along each other**: a tunnel's cells (both ports and
  everything between) may not include a cell of another tunnel on the same axis, in either direction **[Call]**.
  This applies to built ports, frames and blueprints alike.
- Because of that rule, a port's partner can always be found by position: the first port of that axis ahead of an
  entrance (behind an exit) in its row, if it is the matching kind, faces the same way and is within range.
- **A port never stands alone [Call]:**
  - Cancelling either blueprint or frame cancels the other half too. If the other half is already built, it is
    removed with a full refund.
  - Deconstructing either built port removes both (§5).
  - A port destroyed by damage takes its partner with it.
  - A failed construction attempt (the frame falls back to a blueprint) is not a removal.
- If a port ends up alone anyway (dev tools, another mod), it is inert, says "no partner", and deconstructs at its
  own base price.

## 4. Price

All numbers live in XML and are first guesses to tune **[Call]**.

| | Steel | Stone blocks | Work |
|---|---|---|---|
| Entrance | 10 | 5 | 300 |
| Exit | 10 | 5 | 300 |
| Each buried tile | +4 | +4 | +150 |

- "Stone blocks" means any one kind: the ports are stuffable with stony materials, and you pick the kind when
  placing, as with a wall. Both ports of a pair use the same kind **[Call]**.
- The buried tiles' price is added to the **entrance** (its blueprint, its frame, and the finished building's
  refund), because colonists cannot deliver to tiles under a wall **[Call]**. The exit always costs its base price.
- **Work is what the table says, whatever the stone.** In the game every kind of stone block multiplies a
  building's work by 5 to 6 and adds 140, which would turn a 300-work port into roughly 1,600 to 1,900 and push
  every pair past the deconstruction cap (§5). The ports ignore that: the stone kind changes hit points and
  nothing else **[Call, after review]**.
- Example, 8 buried tiles: entrance 42 steel + 37 blocks + 1500 work; exit 10 steel + 5 blocks + 300 work.
- God mode places both ports at once, free, as it does for belts.

## 5. Removal

- **Deconstructing** either port takes the **pair's total work** (both ports plus every buried tile), so a longer
  tunnel takes longer **[You]**. With the numbers above that runs from 750 work (1 buried tile) to 3000 (16), and
  3000 is exactly the game's cap on deconstruction work; if the numbers are raised, the cap is lifted for ports.
- When the job finishes both ports go. Materials come back at the normal deconstruction rate, each port's beside
  itself. Every buried item is dropped beside the port the colonist worked on **[You: reclaimed; where is my call]**.
- **Destroyed by damage:** both ports go, with a belt tile's normal leavings (none). Buried items surface at the
  nearer end: the first half of the tunnel at the entrance, the rest at the exit **[Call]**.
- Items on the open halves of the port tiles drop on their own tile, as on a belt tile.

## 6. Textures

256×256, authored for a row heading north. Placeholders come from `tools/make_textures.py`; replace file for file.

| File under `Textures/ConveyorBelts/` | Paints |
|---|---|
| `Underground/Entrance/0.png` | the cover on the front (top) half of the entrance |
| `Underground/Exit/0.png` | the cover on the back (bottom) half of the exit |
| `Underground/EntranceIcon.png`, `Underground/ExitIcon.png` | blueprint, frame and ghost of each port; the entrance icon is also the tool's icon |

Each cover folder is a set like the others (`0.png`, `1.png`, …); only frame 0 is used now.

## Approaches

1. **The entrance is a long tile in the simulation (chosen).** The buried stretch is not a set of cells: the
   entrance tile is simply `1 + n` tiles long, and its front is the exit instead of the next cell. Rows, motors,
   speed, stack limits, spacing, saving and rotting all keep working on it with small changes. Nothing is stored
   under the cells in between, so walls, belts and crossing tunnels above cannot collide with it.
2. **Buried cells as real cells on a second level.** Every cell reference gains a level. It reuses the per-tile
   code unchanged, but every place the mod turns a simulation cell back into a map cell (drawing, right-click,
   saving, select line) would silently land on whatever surface belt is above unless each one is fixed. More to
   change and easy to get subtly wrong.
3. **A separate machine with its own queue**, outside the belt simulation, pulling from the belt behind and
   pushing into the belt ahead. Simple to isolate, but it would not be part of the row, so one motor could not
   drive A, the tunnel and B, which is what you asked for.

Approach 1 **[Call: you left the how to me]**.

## How it is built (decided)

- **Simulation (`Sim/`, no game references, unit-tested).** A belt cell gains a length in tiles (1 for every tile
  but a linked entrance), an optional front cell that replaces "the next cell", and an optional rear cell on the
  exit for the reverse lookup. Item progress on a long tile runs from 0 to its length; capacity is two per tile of
  length. Everything that today steps to "the cell in front" or "the cell behind" (advance order, the gap cap,
  hand-over, round-robin intake, row building, head detection) goes through those two lookups. A row continues
  from one cell to the next only when the next cell's rear is this cell, so a surface belt above the tunnel never
  joins or steals the row. Two flags: an entrance or exit takes items only from its rear; an unlinked entrance
  takes none. Motor watts count a long tile as one tile plus its buried tiles at the buried rate.
- **Linking.** The sim gets "link tunnel (entrance cell, exit cell)" and "unlink". The map component links a pair
  when its second port spawns and after a load before belt items are restored, and unlinks on removal.
- **Buildings.** Two defs, `CB_UndergroundEntrance` and `CB_UndergroundExit`, sharing one class that derives
  from the belt building with its ports switched off, so the ports count as belt tiles everywhere belts are
  looked up (placement rules, neighbours, drawing list, hand-over at the head). The tunable numbers sit in a mod
  extension on the entrance def.
- **Per-pair price.** Verified against 1.7.5041: build cost and work come from `Blueprint_Build.TotalMaterialCost`
  / `WorkTotal` and `Frame.TotalMaterialCost` / `WorkToBuild`; the refund from
  `CostListCalculator.CostListAdjusted(Thing)`; deconstruction work from the building's `WorkToBuild` stat,
  clamped to 20..3000 in `JobDriver_Deconstruct`. None but the first is virtual, so they are adjusted with Harmony
  postfixes that act only on underground ports. Materials are **added to** (the tunnel's share on top of the
  def's cost); work is **replaced** (the table's port work plus the tunnel's, for build; the pair's total, for the
  finished building's stat), which is what cancels the stone's work factor (Core `Various_Stone.xml`:
  `WorkToBuild` ×5 to ×6, +140).
- **Drawing.** `BeltRenderer` draws one belt half plus the cover for a port, and skips items that are not on an
  open half.

## Left to the builder

- Whether a blueprint and frame remember their tunnel length (own subclasses) or look it up by position each time.
- The exact shape of the price read-out beside the mouse and of the inspect lines; the new translation keys.
- How the partner is highlighted and the line drawn on selection.
- The placeholder art.
- Debug actions and harness scenarios for the checks below.

## Verification

- Unit tests (sim): an item takes `n` tiles' worth of ticks to cross; capacity and spacing underground; a blocked
  exit backs the tunnel and the row up; one row through the tunnel and one motor driving all of it; buried tiles'
  watts; a surface belt above the tunnel or behind the exit neither joins the row nor hands over; unlinked
  entrance refuses; items stay put while the row is stopped; unlink returns the buried items.
- In game (harness, log-based): your A / tunnel / B example with one motor; totals in equal totals out; save and
  load mid-flow with items buried; price charged for 1, 8 and 16 buried tiles; deconstruct each end (both go,
  items returned, work scales); cancel each half at each stage; kill one port; a tunnel under a wall, under a
  crossing belt, and two tunnels crossing; a second tunnel along the first is refused.
- By eye (the harness cannot take screenshots on this Mac): the covers and belt halves on all four directions,
  items disappearing under the cover, the selection line, the ghost and price read-out.
