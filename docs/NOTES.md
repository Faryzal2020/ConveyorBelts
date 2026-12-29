# Conveyor Belts: developer and testing notes

A mod for RimWorld 1.7. Adds conveyor belts with built-in ports, driven by motors.

Requires Harmony. Core only. Architect tab: **conveyors**. Design: `docs/superpowers/specs/2026-12-28-belt-revamp-design.md` (v2), `2026-12-28-machine-roles-design.md` (v2.1) and `2026-12-28-underground-belts-design.md` (v2.2); the later one wins where they differ, and all win over `PLAN.md` and the v1.1 design.

## What it does

- **Belt** (one type): two clicks lay an L-shaped path (across first, then up/down). After the first click, **Q**, **E** or a middle-click flips it. With no click pending they rotate the single tile. Right-click cancels a pending start. Nothing else is built on a belt cell except a floor, a wall-mounted item or a power conduit.
- **Tail and head:** a tile's tail is where items come in, its head where they leave. Each is "mid" when the neighbour in the row is a belt heading the same way, else "end". A turn starts a new row (and needs its own motor).
- **Head:** hands the item to a belt in front (never head-on); pushes it into a machine in front (a **front port**); otherwise puts it on the cell in front, and waits while that cell is full or not walkable.
- **Tail port:** when the tail is an end and a producer or storage is behind the belt, the tail is an input port (a still plate, no arm). Items enter at the belt's start whenever there is room. It has its own filter ("Back" in the Config tab).
- **Side ports** (left, right; set in the **Config** tab): Disabled / Input / Output. A side nobody touched opens by itself beside a building, by the building's **role** (below): the tiles of a row that touch the same building form a run; outputs open on its first tiles, inputs on its last, the rest stay closed. A port facing a pure producer or consumer allows **everything**; facing storage or a "both" it allows **nothing** until a filter is set.
  - Output: an item reaching the tile centre that the filter allows goes into the target if it has room; otherwise it carries on. Two side outputs take turns.
  - Input: pulls one allowed stack (at most the line's stack limit) from the cell beside it onto the tile centre. The tile's incoming items wait while the arm is out.
  - Works with: storage buildings (all their cells), fuel users, fermenting barrels (wort in, finished beer out as a whole batch), graves, containers (out only), construction frames (in only), stockpile-zone cells, loose items on the cell (in only, hand-set), another belt (out only).
  - Never: live pawns, materials out of a frame, reserved items, plain ground as an output target.
- **Filters:** front, left and right each have one, whitelist or blacklist. Front starts as "everything", sides as "nothing". The front filter gates every way out of the head. An item the front refuses waits at the centre for a side output that allows it.
- **Config tab:** front on top, left and right as the belt sees them, **Rotate** turns the belt a quarter clockwise in place (items and settings stay). Each direction shows what it faces. Copy / Paste gizmos copy all three directions.
- **Motors** (belt motor, fast, express): put one next to a line; it faces the belt and drives the whole line at its own speed and stack limit. The powered motor with the highest tier drives; others stand by. **Upgrade / Downgrade** on the motor places a replacement on the same cell. No powered motor: the line and its ports stop.
- Right-click a belt tile holding items for "Pick up" / "Haul to stockpile". Belt items keep rotting and count toward colony wealth.
- **Underground belt** (the second tool in the tab): click the entrance, then the exit; the exit snaps into a straight line, 1 to 16 buried tiles. Anything may be above the buried tiles; tunnels may cross at right angles but not run along each other. Ports go on free cells only.
  - The entrance, the tunnel and the exit are part of the row they sit in: one motor drives the belt before, the tunnel and the belt after, at its own speed and stack limit. Each buried tile holds two stacks and takes as long to cross as a surface tile.
  - Items are drawn only on the open half of a port tile (the entrance's first half, the exit's second). What is not drawn cannot be picked up. When the row stops, buried items stay where they are.
  - The entrance takes items only from the belt behind it; the exit only from its tunnel, and hands on like a belt head (belt, machine in front, ground). No side ports, filters, Config tab or Rotate.
  - The two ports are one thing. Cancelling one half's blueprint or frame cancels the other (a finished half is removed with a full refund). Deconstructing either removes both, takes the pair's whole work and drops the buried items beside the port worked on. A port destroyed by damage takes the other with it; buried items come up at the nearer end.
  - Selecting a port draws a line to its partner and shows the tunnel's length and how many stacks are buried.

## Machine roles

What a building is to a belt beside it. A port opens by itself only where the mod can actually move items.

| Building | Role | Opens by default |
|---|---|---|
| storage (shelves, hoppers) | Storage | 1 output; as a tail source: nothing allowed until set |
| turrets, anything with a fuel comp, graves | Consumer | 1 output, everything allowed |
| workbenches | Both | none (recognised only; no bench feature yet) |
| fermenting barrel | Both | 1 output + 1 input, nothing allowed until set |
| caskets, transport pods (containers) | Producer | 1 input, nothing allowed until set (their contents stay put) |
| a building with no rule that the mod can fill or empty | by what it can do | the matching port, nothing allowed until set |
| deep drill | Producer | none (its products are not reachable yet) |

Mortars and other turrets that are not resupplied like fuel are classed as consumers but open nothing yet.

The rules are defs (`Defs/MachineRoleDefs/CB_MachineRoles.xml`). A compatibility mod adds its own; nothing is patched:

```xml
<ConveyorBelts.MachineRoleDef>
  <defName>MyMod_AutoDrill</defName>
  <defNames><li>MyMod_AutoDrill</li></defNames>          <!-- ThingDef names; or: -->
  <!-- <thingClasses><li>MyMod.Building_Drill</li></thingClasses>  class or interface, full name -->
  <!-- <compClasses><li>MyMod.CompDrill</li></compClasses>         comp class, full name -->
  <role>Producer</role>                                  <!-- Producer, Consumer, Both, Storage, None -->
  <autoOutputs>0</autoOutputs>                           <!-- optional; -1 = the role's default -->
  <autoInputs>1</autoInputs>
  <!-- <allowAll>false</allowAll>   optional: default ports let everything through (true) or nothing until set (false);
                                     unset = true for Producer / Consumer, false for Storage / Both -->
</ConveyorBelts.MachineRoleDef>
```

The highest `priority` wins (built-ins are negative, so any rule with the default 0 overrides them); at equal priority a rule naming the def beats one naming a comp, which beats one naming a class. A fuelled workbench (stove) counts as a fuel user: it gets one output for its fuel.

## Buildings

| Building | Speed | Max stack | Power | Cost |
|---|---|---|---|---|
| Conveyor belt | the motor's | the motor's | | 1 steel |
| Belt motor | 1.5 tiles/s | 10 | 20 W + 5 W per tile + 25 W per open port | 10 steel, 1 component |
| Fast belt motor | 3 tiles/s | 25 | 20 W + 10 W per tile + 25 W per open port | 20 steel, 2 components |
| Express belt motor | 6 tiles/s | 75 | 20 W + 20 W per tile + 25 W per open port | 30 steel, 4 components |
| Underground entrance / exit | the motor's | the motor's | a buried tile costs the motor 3× its per-tile watts (15 / 30 / 60 W) | each port 10 steel + 5 stone blocks, 300 work; each buried tile +4 steel, +4 blocks, +150 work, charged to the entrance |

Two items per tile. A port's arm takes one stack per cycle: 20 / 10 / 5 ticks by motor tier. Standby motor: 5 W.

Underground numbers are in `Defs/ThingDefs_Buildings/CB_Underground.xml` (the entrance's `UndergroundExtension`). The ports are made of any one kind of stone block, picked when placing; the stone changes hit points only, never the work. A finished port's work (what deconstructing it takes) is the pair's total: 750 with 1 buried tile, 3000 with 16.

## Textures

All belt and port art is 256×256, drawn for a belt heading **north**; the code rotates it. Every layer is drawn full-tile on the same spot.

| Folder under `Textures/ConveyorBelts/` | Frames | Paints |
|---|---|---|
| `Belt/Tail_End/`, `Belt/Tail_Mid/` | `0.png`…`7.png` | the back half of the tile (bottom half of the image) |
| `Belt/Head_End/`, `Belt/Head_Mid/` | `0.png`…`7.png` | the front half (top half of the image) |
| `Port/Output/` | `0.png`…`7.png` | side outputs and the front port: the arm, drawn as the **front** port (at rest over the centre, out to the top edge, back) |
| `Port/Input/` | `0.png`…`7.png` | side inputs: the same motion, its own art |
| `Port/Tail/` | `0.png` | the tail port: one still frame at the belt's back (bottom) edge, no arm |
| `Belt/Icon.png` | | build icon, blueprint, ghost |
| `Underground/Entrance/` | `0.png` | the entrance's cover: a still plate over the front half (top half of the image); the tail belt set shows on the other half |
| `Underground/Exit/` | `0.png` | the exit's cover: over the back half (bottom half of the image); the head belt set shows on the other half |
| `Underground/EntranceIcon.png`, `ExitIcon.png` | | blueprint, frame and ghost of each port; the entrance icon is also the tool's icon |

One loop of a belt set moves the pattern by one segment; a tile is 5 segments. A folder may hold more or fewer frames (numbered from 0 without gaps); the code uses what it finds. The files in the repo are placeholders from `python3 -I tools/make_textures.py`; replace them file for file.

## Build and test

```bash
cd Source/ConveyorBelts && dotnet build -c Release     # writes ../../Assemblies/ConveyorBelts.dll
cd ../ConveyorBelts.Tests && dotnet test               # 137 unit tests (Sim/ only, no RimWorld references)
```

Needs the game's `Assembly-CSharp.dll` (see the csproj). No hot reload in 1.7: restart after rebuilding. Dev-mode debug actions (category "Conveyor Belts") build port scenarios, dump state, log what the renderer draws, and run the perf layouts; they were driven with `RimTestHarness`.

## Verification (2026-12-28, RimWorld 1.7.5041, quicktest map, `log level=error` empty)

| Check | Result |
|---|---|
| A: shelf → side input → belt → front port → shelf | all 75 steel arrived, 10 per stack |
| B: untouched side beside a shelf | opened as Output (auto), nothing moved |
| C: sorter (side output, whitelist wood, room for 75) | 75 wood into the side shelf; the other 40 wood and 30 steel passed on to the end shelf |
| D: splitter (front = steel only, right side = all but steel) | 30 steel dropped at the end; 75 wood into the side shelf; the rest waits at that tile's centre and the line backs up |
| E: open end, cell taken by another item | 20 steel wait at the head; they drop once the cell is cleared |
| F: hand-set output loses its shelf | mode stays Output, faces "None", 40 steel carried on to the end |
| G: belt destroyed while its input arm was out | 20 steel stayed on the shelf, no error |
| H: torch lamp beside a belt | Output (auto), nothing allowed; after allowing wood: fuel 0 → 20, auto off |
| I / motor upgrade | fast line moves 25-stacks; god-mode Upgrade to express: stack 10 → 75; without god mode a replacement blueprint is placed once |
| Motor upgrade built by pawns | blueprint over the basic motor; colonists replaced it with the fast motor (line tier 0 → 1) |
| Input rate (one input, basic motor) | 5 stacks in 205 ticks (one per ~40 ticks, the centre rule's limit); it was 4 before the review fix |
| Config operations | set mode, allow an item ("Filter: 1 items"), blacklist ("all but 1"), Rotate (items and settings kept), paste on another belt |
| Roles | 8 rules load, every type name resolves; shelf Storage, torch / generator / turrets / stove / grave Consumer, machining table Both (no ports), barrel Both, pod / casket / deep drill Producer |
| N: belt passing a 2-cell shelf and a 2×2 generator | one port each: the first touching tile opens (shelf: nothing allowed; generator: everything), the second stays closed; generator fuel 22.5 → 62.1, steel passed on |
| N: run changes | removing the first touching tile makes the next one open; a tile set by hand is kept and the others do not change |
| H (v2.1): torch lamp | refuelled 0 → 20 without touching the filter |
| K: shelf behind the tail | tail port opens, nothing moves; after allowing steel all 30 arrive; shelf destroyed: port closes, filter kept |
| L: transport pod behind the tail | tail port opens, nothing moves (containers start closed); after allowing steel all 20 arrive |
| Save / load (v2.1) | 32 dump lines identical, tail ports included |
| Totals | steel 1535 = 1535 and 1900 = 1900; wood equal apart from 20 burnt as fuel and 5 removed by a test action |
| Save / load mid-flow | 38 dump lines (items and port settings) identical before and after, items keep moving |
| Wealth | item wealth 9579.3 with 483.0 on belts, same after load |
| Perf, 2,000 tiles / 4,000 items | tick 0.15-0.35 ms (ports 0.01 ms); draw 2.1 ms/frame with everything in view, 60 fps |
| What is drawn ("Test: log draw plan") | end/mid halves per tile correct; left port faces W/N/E/S on belts heading N/E/S/W; belt frame advances on running lines |

## Verification, underground belts (2026-12-29, RimWorld 1.7.5041, quicktest map, `log level=error` empty)

Debug actions "UG: …" build the examples and run the test tables; all of it was driven with `RimTestHarness`.

| Check | Result |
|---|---|
| A (5 tiles, motor) → entrance → 8 buried under a wall and a crossing row → exit → B (5 tiles, no motor) | one row, "Driving 20 tiles, 200 W"; 3 stacks buried at 450 ticks, 30 steel on the ground after B at 1000 |
| Exit spawned before the entrance, motor on the far side, shelf in front of B | linked; 30 steel in the shelf |
| Motor power cut with 3 stacks buried, 600 ticks | progress of every stack unchanged |
| Save / load with stacks buried in both examples | belt dump (8 lines) identical before and after; both pairs linked; items keep moving |
| Totals | 60 steel in, 60 out on each example |
| A buried stack's thing destroyed (as if rotted away) | purged, one stack fewer, no error |
| Deconstruct the exit with the motor off and 2 stacks buried | both ports gone; the 20 buried steel beside the exit; each port's refund beside itself |
| Kill the entrance with 3 stacks buried | both ports gone; 10 steel at the entrance, 20 at the exit (split by the tunnel's middle) |
| Drawing plan, four directions | entrance: tail half + cover; exit: head half + cover; rotation follows the row |
| Windowed run, 3 stacks buried + 1 on a surface tile in view | "1 items in view", 60 fps; no error with a port selected (selection line) or with the tool's ghost showing |
| Pick-up menu on the entrance with stacks buried | no options; a colonist sent for a stack that went under took nothing |
| "UG: placement tests" | 24/24: lengths 1, 8, 16; refusals (0, 17, same cell, port on a belt / wall / belt blueprint, along / inside / containing / overlapping another tunnel, opposite direction, map edge, exit off the map); crossing; tunnel right after another; belt path over a planned or built port; god mode |
| "UG: price tests" | 18/18: blueprint, frame and refund prices for 1, 8, 16 buried (8: entrance 42 steel / 37 blocks / 1500 work, exit 10 / 5 / 300); port work 300 whatever the stone; finished pair 1800 and 3000; cancel each half in each stage; failed construction keeps the pair; deconstruct refunds; a finished half removed while the other is still planned takes the plan with it and refunds the tunnel's share; cancelling or god-deconstructing both halves together logs nothing |
| Built by colonists, 3 buried | 22 steel + 17 blocks delivered to the entrance, 10 + 5 to the exit; linked; a stack went through; exit designated for deconstruction: both gone, half the materials back |

## Not checked on screen

Underground belts: the covers and belt halves in all four directions, items sliding under a cover, the line and outline when a port is selected, the tool's ghost and price read-out, the tool's button in the architect tab. (The code that draws them ran in a windowed game without errors; nobody has looked.)


The harness could not take a screenshot on this machine, so nobody has looked at these yet:

- The belt and port animations, and that the port art points the right way on all four belt directions.
- The input, output and tail port sets (colours differ in the placeholders), where the tail plate sits, and the "Back" block in the Config tab.
- The Config tab's layout and clicks (mode menu, filter buttons, whitelist / blacklist switch, Rotate).
- From earlier versions: Q/E and middle-click flip, ghost preview, Select line, right-click belt menu.

## Known limits

- Underground ports go on free cells only: remove a belt tile before putting a port there.
- An underground entrance is fed only by the belt directly behind it (no storage or machine behind it, no side inputs); a belt pointing at a port from the side, or at an exit from behind, waits.
- Underground ports have no filters. Buried items rot at the temperature of the entrance cell.
- A port's cover is not tinted by the stone it is made of.
- From the branch review, not fixed: the info card's "work to build" on a finished port can show 300 on the port built first (the game caches the stat; deconstruction time is right); with "rebuild destroyed" on, a killed port frame, or a killed pair with only one port in the home area, can leave one blueprint that is built into an inert port; a port tile beside a wide machine is counted in that machine's auto-port run and can take the slot of a tile that could open a port; the architect panel shows one port's price before the first click (the full price is beside the mouse after it); the 2,000-tile perf layout was not re-measured.
- Old saves are not migrated: v1 belts, fast/express belts and the three port buildings disappear on load; items that were on them are dropped on their cells.
- Nothing is a haul destination: items get onto a belt only through an input port.
- A side input needs the tile's centre free to start (no other item on the tile except one at the very start or end), so on a packed line it waits.
- An item no exit allows goes to the head and stays there, blocking the belt (a mis-set filter).
- The arm animates but the item moves in one step (it is not drawn in the arm's grip).
- Fast lines show the belt animation at most one frame per screen frame, so fast and express look alike.
- Ports opening by themselves ignore construction frames, zones and loose items; set those by hand.
- Workbenches, mortars and deep drills are classed but nothing opens for them: the mod cannot feed or empty them yet.
- A run is followed for at most 16 tiles each way.
- Belt items don't deteriorate outdoors; item comps other than rotting pause on a belt.
- Barrel beer moves only as a whole batch: needs a line whose stack limit is at least the batch (fast or express).
- An idle motor re-faces another adjacent belt when its belt is removed and doesn't turn back.
- Headless harness: the daily autosave stalls `tick` after about 60000 ticks.
