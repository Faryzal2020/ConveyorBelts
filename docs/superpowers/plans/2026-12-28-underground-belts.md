# Underground Belts (v2.2) Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** An entrance and an exit, one tile each, joined in a straight line below ground: items go in, are hidden, travel at belt pace as part of the row, and come out; the pair's price, power and deconstruction time grow with its length.

**Architecture:** In the simulation the buried stretch is not a set of cells: a linked entrance tile is `1 + n` tiles long and its front is the exit (`Sim/BeltSim.Tunnels.cs`, unit-tested). The two ports are one class derived from `Building_Belt` with its ports switched off, so they are belt tiles everywhere belts are looked up. A pair is found by position, never stored. The per-pair price is added by Harmony postfixes on the blueprint, frame and refund cost lookups.

**Tech Stack:** as v2.1 (C# net10.0, RimWorld 1.7.5041, Harmony, xunit, RimTestHarness).

**Spec:** `docs/superpowers/specs/2026-12-28-underground-belts-design.md`

## Global Constraints
- Work on branch `feat/underground-belts`; one commit per task.
- `Sim/` stays free of game references; nothing inside `BeltSim.Tick()` changes the sim through the host.
- Existing behaviour and the 120 existing unit tests are unchanged for rows without ports.
- Def names: `CB_UndergroundEntrance`, `CB_UndergroundExit`. Class: `ConveyorBelts.Building_UndergroundPort`.
- Numbers (all in XML, on the entrance def's `UndergroundExtension`): `maxBuried` 16, `steelPerTile` 4, `stuffPerTile` 4, `workPerTile` 150, `portWork` 300, `buriedWattsFactor` 3. Each port def: `costList` Steel 10, `stuffCategories` Stony, `costStuffCount` 5, `WorkToBuild` 300.
- Port work never includes the stone's work factor: build work is `portWork` (+ `buried × workPerTile` on the entrance); a finished port's `WorkToBuild` is the pair total `2 × portWork + buried × workPerTile`.
- An item on a port tile is visible only on the open half: entrance `Progress < 0.5`, exit `Progress >= 0.5`. Whatever is not visible is not drawn and cannot be taken by hand.
- Ports go on free cells only; a port's direction never changes after placing.
- Texture files: `Underground/Entrance/0.png`, `Underground/Exit/0.png`, `Underground/EntranceIcon.png`, `Underground/ExitIcon.png` under `Textures/ConveyorBelts/`, 256×256, north-authored.
- Build: `cd Source/ConveyorBelts && dotnet build -c Release`. Unit tests: `cd Source/ConveyorBelts.Tests && dotnet test`.
- In-game checks run headless through `../RimTestHarness` (`node runner/runner.js …`, see its README): debug actions are addressed as `path=Actions\<label>`, a fresh map is `new_quicktest_game`, saving is `save_game name=X`, loading is `load_save name=X pause=true`. Screenshots do not work on this Mac: verify from the log.
- Every in-game check ends with the error log empty (`log level=error`).

## Review Focus
1. After a load the two ports spawn in either order and the buried items are restored at the same place and keep moving. (Task 3: scenario pairs built entrance-first and exit-first, save / load with items buried.)
2. A buried item's thing is destroyed (it rotted away) while underground: its sim item is purged, nothing errors, the count buried drops by one. (Task 3: `UG: destroy first buried item`.)
3. The second click lands where the snapped exit is off the map or the first click is at the map edge: refused with a message, no exception. (Task 5: placement test cases `edge`.)
4. A colonist is ordered to pick up an item on the entrance and it goes under the cover before they arrive: the job ends, the item stays on the belt. (Task 4: `UG: take hidden item`.)
5. The price is read while the two halves are in different stages (entrance frame, exit already built; entrance blueprint, exit frame): the entrance still carries the tunnel's share. (Task 6: price test cases `mixed`.)

---

### Task 1: Simulation, long tiles and tunnel links

**Files:**
- Create: `Source/ConveyorBelts/Sim/BeltSim.Tunnels.cs`
- Modify: `Source/ConveyorBelts/Sim/BeltSim.cs` (cell fields, `RemoveBelt`), `Source/ConveyorBelts/Sim/BeltSim.Items.cs`, `Source/ConveyorBelts/Sim/BeltSim.Ports.cs`
- Test: `Source/ConveyorBelts.Tests/TunnelTests.cs`

**Interfaces:**
- Produces (all on `BeltSim` unless noted):
  - `public enum TunnelEnd : byte { None = 0, Entrance = 1, Exit = 2 }` (namespace `ConveyorBelts.Sim`)
  - `public void SetTunnelEnd(Cell c, TunnelEnd end)` marks an existing belt as a port tile (unlinked).
  - `public bool LinkTunnel(Cell entrance, Cell exit)` returns false and changes nothing unless both are belts marked `Entrance` / `Exit`, both unlinked, same `Dir`, and the exit lies `k >= 2` steps ahead of the entrance in that `Dir` (buried = `k − 1`). The sim sets no upper limit.
  - `public void UnlinkTunnel(Cell end, List<BeltItem> buried)` takes either end; no-op when not linked. Items on the entrance with `Progress > 1 + Eps` are removed into `buried`, front first.
  - `public int BuriedTiles(Cell c)` is `n` for either end of a linked pair, else 0.
  - `public bool TryGetTunnelPartner(Cell c, out Cell partner)`
  - `public bool IsVisible(Cell c, BeltItem item)`
- Rules the implementation must follow (the tests pin them):
  - `BeltCell` gains `TunnelEnd End; bool Linked; int Buried; Cell Partner`. A tile's length is `1 + Buried` for a linked entrance, 1 otherwise. Two private lookups replace every "next cell" / "cell behind": `FrontOf(cell, b)` is `Partner` for a linked entrance, else `cell.Step(b.Dir)`; `RearOf(cell, b)` is `Partner` for a linked exit, else `cell.Step(b.Dir.Opposite())`.
  - On a long tile `Progress` runs `0..length`; the end test, the `limit`, `TryGetEndItem` and `TryTransfer`'s source test use `length` where they use `1f` today. Capacity is `ItemsPerTile × length`. The receiver gap cap becomes `(length − 1) + MinGap + rearItem.Progress`.
  - A port tile takes items only from its rear (`fromSide == Dir.Opposite()`), and none while unlinked: in `TryTransfer`, `CanInsert`, `TryInsert`. `CanInsertCenter` / `TryInsertCenter` refuse any port tile.
  - In the round-robin pass the source for direction `d` is `RearOf` when `d` is the receiver's rear side, else `r.Step(d)`.
  - An unlinked entrance never hands its front item on: no `pending` entry and no `EndWaiting` entry.
  - `RemoveBelt` on either end of a linked pair unlinks first and adds the buried items to `dropped`.

- [ ] **Step 1: Create the branch**

```bash
git checkout -b feat/underground-belts
```

- [ ] **Step 2: Write the failing tests** in `TunnelTests.cs`. Helpers: `New(bool motors = false)` and `Ticks` as in `ItemTests`; `static (Cell In, Cell Out) Tunnel(BeltSim s, int n, int x = 1)` adds east-heading belts at `(x,0)` and `(x+n+1,0)`, marks them, links them and asserts the link returned true. Basic tier moves 0.025 tiles per tick.

```csharp
[Fact] public void Link_RequiresMarkedEndsInLine() {
    var (s, _) = New();
    s.AddBelt(new(1,0), Dir.East); s.AddBelt(new(2,0), Dir.East); s.AddBelt(new(5,0), Dir.East);
    s.AddBelt(new(5,3), Dir.East); s.AddBelt(new(7,0), Dir.North);
    s.SetTunnelEnd(new(1,0), TunnelEnd.Entrance);
    Assert.False(s.LinkTunnel(new(1,0), new(5,0)));                 // exit not marked
    foreach (var c in new[] { new Cell(2,0), new Cell(5,0), new Cell(5,3), new Cell(7,0) }) s.SetTunnelEnd(c, TunnelEnd.Exit);
    Assert.False(s.LinkTunnel(new(1,0), new(2,0)));                 // nothing buried
    Assert.False(s.LinkTunnel(new(1,0), new(5,3)));                 // not in line
    Assert.False(s.LinkTunnel(new(1,0), new(7,0)));                 // other direction
    Assert.False(s.LinkTunnel(new(5,0), new(1,0)));                 // wrong way round
    Assert.True(s.LinkTunnel(new(1,0), new(5,0)));
    Assert.Equal(3, s.BuriedTiles(new(1,0))); Assert.Equal(3, s.BuriedTiles(new(5,0)));
    Assert.True(s.TryGetTunnelPartner(new(5,0), out var p)); Assert.Equal(new Cell(1,0), p);
    Assert.False(s.LinkTunnel(new(1,0), new(5,0)));                 // already linked
}
[Fact] public void Item_CrossesTunnelAtBeltPace() {
    var (s, _) = New(); var (i, o) = Tunnel(s, 3);
    Assert.True(s.TryInsert(i, Dir.West, 1, 1));
    Ticks(s, 159);
    Near(3.975f, s.ItemsAt(i).Single().Progress); Assert.Empty(s.ItemsAt(o));
    Ticks(s, 2);
    Assert.Empty(s.ItemsAt(i));
    var it = s.ItemsAt(o).Single(); Assert.Equal(Dir.West, it.EnteredFrom); Assert.True(it.Progress < 0.05f);
}
[Fact] public void Tunnel_HoldsTwoStacksPerTile_AndBacksUp() {
    var (s, _) = New(); var (i, o) = Tunnel(s, 2);      // exit's head is open: its items wait there, never drained
    long h = 1;
    for (int t = 0; t < 2000; t++) { if (s.CanInsert(i, Dir.West)) s.TryInsert(i, Dir.West, h++, 1); s.Tick(); }
    Assert.Equal(2, s.ItemsAt(o).Count); Assert.Equal(6, s.ItemsAt(i).Count);
    Assert.False(s.CanInsert(i, Dir.West));
    var p = s.ItemsAt(i).Select(x => x.Progress).ToArray();
    for (int k = 1; k < p.Length; k++) Assert.True(p[k - 1] - p[k] >= 0.5f - 1e-3f);
    Assert.DoesNotContain(s.EndWaiting, e => e.Cell == i);
}
[Fact] public void Entrance_TakesOnlyFromBehind() {
    var (s, _) = New(); var (i, _) = Tunnel(s, 2);
    Assert.True(s.CanInsert(i, Dir.West)); Assert.False(s.CanInsert(i, Dir.North)); Assert.False(s.CanInsert(i, Dir.South));
    Assert.False(s.CanInsertCenter(i));
    s.AddBelt(new(1,1), Dir.South); s.TryInsert(new(1,1), Dir.North, 9, 1);
    Ticks(s, 200);
    Assert.Equal(1f, s.ItemsAt(new(1,1)).Single().Progress); Assert.Empty(s.ItemsAt(i));
    Assert.DoesNotContain(s.EndWaiting, e => e.Cell == new Cell(1,1));
}
[Fact] public void Exit_TakesOnlyFromItsTunnel() {
    var (s, _) = New(); var (_, o) = Tunnel(s, 2);                  // exit at (4,0)
    Assert.False(s.CanInsert(o, Dir.West)); Assert.False(s.CanInsert(o, Dir.North));
    s.AddBelt(new(3,0), Dir.East); s.TryInsert(new(3,0), Dir.West, 9, 1);   // surface belt above the last buried tile
    s.AddBelt(new(4,1), Dir.South); s.TryInsert(new(4,1), Dir.North, 8, 1); // belt into the exit's side
    Ticks(s, 200);
    Assert.Equal(1f, s.ItemsAt(new(3,0)).Single().Progress); Assert.Equal(1f, s.ItemsAt(new(4,1)).Single().Progress);
    Assert.Empty(s.ItemsAt(o)); Assert.Empty(s.EndWaiting);
}
[Fact] public void UnlinkedEntrance_RefusesAndNeverHandsOn() {
    var (s, _) = New();
    s.AddBelt(new(0,0), Dir.East); s.AddBelt(new(1,0), Dir.East); s.AddBelt(new(2,0), Dir.East);
    s.SetTunnelEnd(new(1,0), TunnelEnd.Entrance);
    s.TryInsert(new(0,0), Dir.West, 1, 1);
    Ticks(s, 200);
    Assert.Equal(1f, s.ItemsAt(new(0,0)).Single().Progress); Assert.Empty(s.ItemsAt(new(1,0))); Assert.Empty(s.EndWaiting);
}
[Fact] public void Unlink_ReturnsBuriedItemsFrontFirst_AndLeavesTheRestSealed() {
    var (s, _) = New(); var (i, o) = Tunnel(s, 3); s.AddBelt(new(2,0), Dir.East);
    s.TryInsert(i, Dir.West, 1, 1); Ticks(s, 60); s.TryInsert(i, Dir.West, 2, 1); Ticks(s, 30); s.TryInsert(i, Dir.West, 3, 1); Ticks(s, 10);
    var buried = new List<BeltItem>();                              // progress now 2.5, 1.0, 0.25
    s.UnlinkTunnel(o, buried);
    Assert.Equal(new long[] { 1 }, buried.Select(b => b.Handle));
    Assert.Equal(new long[] { 2, 3 }, s.ItemsAt(i).Select(b => b.Handle));
    Assert.Equal(0, s.BuriedTiles(i)); Assert.False(s.TryGetTunnelPartner(i, out _));
    Ticks(s, 200);                                                  // sealed: nothing moves onto the surface belt ahead
    Assert.Equal(2, s.ItemsAt(i).Count); Assert.Empty(s.ItemsAt(new(2,0))); Assert.Empty(s.EndWaiting);
}
[Fact] public void RemoveBelt_OnEitherLinkedEnd_DropsTheBuriedItems() {
    foreach (bool removeExit in new[] { false, true }) {
        var (s, _) = New(); var (i, o) = Tunnel(s, 3);
        s.TryInsert(i, Dir.West, 1, 1); Ticks(s, 80);              // progress 2.0
        var dropped = new List<BeltItem>();
        s.RemoveBelt(removeExit ? o : i, dropped);
        Assert.Equal(1, dropped.Single().Handle);
        Assert.Equal(0, s.BuriedTiles(removeExit ? i : o));
    }
}
[Fact] public void StoppedRow_KeepsBuriedItemsInPlace() {
    var (s, _) = New(motors: true); var (i, _) = Tunnel(s, 3);
    s.RestoreItem(i, new BeltItem { Handle = 1, Count = 1, Progress = 2.3f, EnteredFrom = Dir.West });
    Ticks(s, 100);
    Near(2.3f, s.ItemsAt(i).Single().Progress);
}
[Fact] public void IsVisible_OnlyOnOpenHalves() {
    var (s, _) = New(); var (i, o) = Tunnel(s, 3); s.AddBelt(new(9,9), Dir.East);
    BeltItem At(float p) => new BeltItem { Progress = p };
    Assert.True(s.IsVisible(i, At(0.49f))); Assert.False(s.IsVisible(i, At(0.5f))); Assert.False(s.IsVisible(i, At(2f)));
    Assert.False(s.IsVisible(o, At(0.49f))); Assert.True(s.IsVisible(o, At(0.5f)));
    Assert.True(s.IsVisible(new(9,9), At(0.2f)));
}
```

- [ ] **Step 3: Run them to see them fail**

Run: `cd Source/ConveyorBelts.Tests && dotnet test --filter TunnelTests`
Expected: build error, `SetTunnelEnd` / `LinkTunnel` not defined.

- [ ] **Step 4: Implement** the interface and rules above. `IsVisible`, the link API and the two lookups go in `BeltSim.Tunnels.cs`; the changed arithmetic stays where it is today.

- [ ] **Step 5: Run all unit tests**

Run: `cd Source/ConveyorBelts.Tests && dotnet test`
Expected: 130 passed (120 existing + 10).

- [ ] **Step 6: Commit**

```bash
git add Source/ConveyorBelts/Sim Source/ConveyorBelts.Tests/TunnelTests.cs
git commit -m "feat(sim): tunnels as long tiles: link, hidden travel, port intake rules"
```

---

### Task 2: Simulation, rows and motors through a tunnel, click snapping

**Files:**
- Modify: `Source/ConveyorBelts/Sim/BeltSim.Lines.cs`, `Source/ConveyorBelts/Sim/BeltSim.Motors.cs`
- Create: `Source/ConveyorBelts/Sim/TunnelGeom.cs`
- Test: `Source/ConveyorBelts.Tests/TunnelRowTests.cs`

**Interfaces:**
- Consumes: Task 1's `FrontOf` / `RearOf`, `SetTunnelEnd`, `LinkTunnel`, `UnlinkTunnel`.
- Produces:
  - `public int LineTiles(int lineId)` is the sum over the row's cells of `1 + buried tiles`.
  - `public float BuriedWattsFactor { get; set; } = 3f;`
  - `MotorStatus.LineTiles` reports `LineTiles` (driving and standby); watts are `MotorBaseWatts + Σ cells (1 + buried × BuriedWattsFactor) × WattsPerTile + ports × PortWatts`.
  - `public static class TunnelGeom { public static (Cell End, Dir Dir, int Buried) Snap(Cell start, Cell mouse, Dir fallback); }` The axis is X when `|dx| >= |dz|`; `End` is `start` moved along that axis only; `Buried` is the step count minus 1; `mouse == start` gives `(start, fallback, -1)`.
- Row rules: a cell is a row's first cell unless its `RearOf` cell is a belt of the same `Dir` whose `FrontOf` is this cell. A row continues from a cell to its `FrontOf` cell only while that cell has the same `Dir` and its `RearOf` is the cell just left. `LineCells` lists surface cells only (the entrance once).

- [ ] **Step 1: Write the failing tests.** Helper `Example()` builds the spec's example: east-heading belts at x = 0..4 (A), entrance at 5, exit at 14 (8 buried), belts at 15..19 (B), all at z = 0, linked.

```csharp
[Fact] public void Row_RunsThroughTheTunnel() {
    var s = Example(); int id = s.LineIdAt(new(0,0));
    foreach (int x in new[] { 4, 5, 14, 15, 19 }) Assert.Equal(id, s.LineIdAt(new(x,0)));
    Assert.Equal(12, s.LineCells(id).Count); Assert.Equal(20, s.LineTiles(id));
}
[Fact] public void OneMotorOnA_DrivesTunnelAndB() {
    var s = Example();
    s.AddMotor(new(2,1), Dir.South, Tiers.Basic); s.SetMotorPowered(new(2,1), true);
    Assert.Equal(new MotorStatus(MotorState.Driving, 20, 200f), s.GetMotorStatus(new(2,1)));   // 20 + 12×5 + 8×15
    Assert.True(s.IsLineRunning(s.LineIdAt(new(19,0))));
    Assert.True(s.TryInsert(new(0,0), Dir.West, 7, 1));
    for (int t = 0; t < 790; t++) s.Tick();
    Assert.DoesNotContain(s.EndWaiting, e => e.Handle == 7);
    for (int t = 0; t < 20; t++) s.Tick();
    Assert.Contains(s.EndWaiting, e => e.Cell == new Cell(19,0) && e.Handle == 7);            // 20 tiles = 800 ticks
}
[Fact] public void MotorOnB_OrFacingAPort_DrivesTheWholeRow() {
    foreach (var pos in new[] { new Cell(17,1), new Cell(5,1), new Cell(14,1) }) {
        var s = Example(); s.AddMotor(pos, Dir.South, Tiers.Fast); s.SetMotorPowered(pos, true);
        Assert.Equal(new MotorStatus(MotorState.Driving, 20, 380f), s.GetMotorStatus(pos));   // 20 + 12×10 + 8×30
        Assert.True(s.IsLineRunning(s.LineIdAt(new(0,0))));
    }
}
[Fact] public void BuriedWattsFactor_IsApplied() {
    var s = Example(); s.BuriedWattsFactor = 1f;
    s.AddMotor(new(2,1), Dir.South, Tiers.Basic); s.SetMotorPowered(new(2,1), true);
    Assert.Equal(120f, s.GetMotorStatus(new(2,1)).Watts);                                     // 20 + 20×5
}
[Fact] public void SurfaceBeltsAboveTheTunnel_AreTheirOwnRow() {
    var s = Example();
    for (int x = 6; x <= 13; x++) s.AddBelt(new(x,0), Dir.East);
    int tunnelRow = s.LineIdAt(new(5,0)), above = s.LineIdAt(new(6,0));
    Assert.NotEqual(tunnelRow, above); Assert.Equal(above, s.LineIdAt(new(13,0)));
    Assert.Equal(8, s.LineCells(above).Count);
    Assert.Equal(tunnelRow, s.LineIdAt(new(14,0))); Assert.Equal(12, s.LineCells(tunnelRow).Count);
}
[Fact] public void UnlinkedPorts_SplitTheRow() {
    var s = Example(); s.UnlinkTunnel(new(5,0), new List<BeltItem>());
    Assert.NotEqual(s.LineIdAt(new(0,0)), s.LineIdAt(new(19,0)));
    Assert.Equal(6, s.LineTiles(s.LineIdAt(new(0,0)))); Assert.Equal(6, s.LineTiles(s.LineIdAt(new(19,0))));
}
[Fact] public void Snap_PicksTheLongerAxis() {
    Assert.Equal((new Cell(5,0), Dir.East, 4), TunnelGeom.Snap(new(0,0), new(5,2), Dir.North));
    Assert.Equal((new Cell(-3,0), Dir.West, 2), TunnelGeom.Snap(new(0,0), new(-3,1), Dir.North));
    Assert.Equal((new Cell(0,-7), Dir.South, 6), TunnelGeom.Snap(new(0,0), new(2,-7), Dir.North));
    Assert.Equal((new Cell(3,0), Dir.East, 2), TunnelGeom.Snap(new(0,0), new(3,3), Dir.North));
    Assert.Equal((new Cell(1,0), Dir.East, 0), TunnelGeom.Snap(new(0,0), new(1,0), Dir.North));
    Assert.Equal((new Cell(0,0), Dir.North, -1), TunnelGeom.Snap(new(0,0), new(0,0), Dir.North));
}
```

- [ ] **Step 2: Run them to see them fail**

Run: `cd Source/ConveyorBelts.Tests && dotnet test --filter TunnelRowTests`
Expected: build error, `LineTiles` / `TunnelGeom` not defined.

- [ ] **Step 3: Implement** `EnsureLines` / `Walk` with the row rules, `LineTiles`, the watts formula and `TunnelGeom.Snap`.

- [ ] **Step 4: Run all unit tests**

Run: `cd Source/ConveyorBelts.Tests && dotnet test`
Expected: 137 passed.

- [ ] **Step 5: Commit**

```bash
git add Source/ConveyorBelts/Sim Source/ConveyorBelts.Tests/TunnelRowTests.cs
git commit -m "feat(sim): rows and motors run through tunnels; straight-line snap"
```

---

### Task 3: The port buildings: defs, linking, behaviour, removal

**Files:**
- Create: `Defs/ThingDefs_Buildings/CB_Underground.xml`, `Source/ConveyorBelts/Buildings/UndergroundExtension.cs`, `Source/ConveyorBelts/Buildings/Building_UndergroundPort.cs`, `Source/ConveyorBelts/Placement/UndergroundRules.cs`, `Source/ConveyorBelts/Debug/CB_UndergroundScenarios.cs`
- Modify: `Source/ConveyorBelts/Buildings/Building_Belt.cs`, `Building_Belt.Ports.cs`, `Source/ConveyorBelts/Placement/BeltGizmos.cs`, `Designator_BeltPath.cs`, `Source/ConveyorBelts/Map/MapComponent_Belts.cs`, `Source/ConveyorBelts/ConveyorBeltsMod.cs`, `Source/ConveyorBelts/Debug/CB_PortScenarios.cs` (helpers `Line`, `Building`, `Put`, `ForcePower`, `CurMap` become `internal`), `tools/make_textures.py`

**Interfaces:**
- Consumes: Tasks 1 and 2.
- Produces:
  - `public class UndergroundExtension : DefModExtension { public TunnelEnd end; public int maxBuried = 16, steelPerTile = 4, stuffPerTile = 4; public float workPerTile = 150f, portWork = 300f, buriedWattsFactor = 3f; }` Both defs carry it (`end`); the numbers are read from the entrance def's.
  - `public static class UndergroundRules`:
    - `public static ThingDef EntranceDef, ExitDef; public static UndergroundExtension Props;`
    - `public static TunnelEnd EndOf(BuildableDef def)` (None for anything else)
    - `public static Thing PortThingAt(IntVec3 c, Map map, out TunnelEnd end)` returns a built port or a blueprint / frame of one.
    - `public static Thing PartnerOf(IntVec3 cell, Rot4 rot, TunnelEnd end, Map map, out int buried)` and `PartnerOf(Thing port, out int buried)`. Walk from `cell` forward for an entrance, backward for an exit, `k = 1 .. Props.maxBuried + 1`. Skip cells with no port thing and port things on the other axis. The first port thing on this axis decides: it is the partner when it is the other kind, has the same rotation and `k >= 2` (`buried = k − 1`); otherwise there is none.
    - `public static bool RemovingPair;` (re-entrancy guard, also used by Task 6)
  - `Building_Belt`: `public virtual bool Configurable => true;` (false: side and tail ports never open, `SetMode` and `SetDirection` do nothing, `BeltGizmos.For` yields "Select line" only), `protected virtual bool FrontPortAllowed => true;`, `internal virtual void HandleEnd(long handle)`.
  - `public class Building_UndergroundPort : Building_Belt`: `public TunnelEnd End`, `public Building_UndergroundPort Partner` (built and spawned, by position), `public bool Linked`, `public int Buried`, `public float PairWork` (`2 × portWork + Buried × workPerTile` when linked, else `portWork`). `Configurable` false; `FrontPortAllowed` only for the exit; the entrance's `HandleEnd` does nothing.
- Behaviour to implement:
  - Defs: copy `CB_Belt`'s shape (non-edifice, `drawerType` None, `canGenerateDefaultDesignator` false, no `inspectorTabs`), `MaxHitPoints` 120, labels "underground belt entrance" / "underground belt exit", graphic and `uiIconPath` `ConveyorBelts/Underground/EntranceIcon` / `ExitIcon`. `BeltDefFixups` sets `canGenerateDefaultDesignator` back to true for both.
  - `SpawnSetup`: after the base, `Sim.SetTunnelEnd`, then link with `Partner` if there is one (whichever port spawns second links, also after a load). `MapComponent_Belts` sets `Sim.BuriedWattsFactor` from `Props`.
  - `Destroy(mode)` when spawned and not `RemovingPair`: unlink first and drop each buried item (`comp.DropItems`) beside this port when `mode` is `Deconstruct`, otherwise at the entrance when `Progress − 1 < Buried / 2f` and at the exit when not; then destroy this port and, with the same mode, its partner, with `RemovingPair` set.
  - `Designator_BeltPath.Evaluate`: a tile holding a belt that is not `Configurable` is `Skip` when the rotation matches, else `Refused`.
  - `tools/make_textures.py` writes the four files of Global Constraints (cover: an opaque dark plate with a lighter rim over its half of the tile; icons: the cover plus the matching belt half and an arrow).
  - `CB_UndergroundScenarios` debug actions (category "Conveyor Belts"), all logging with the prefix `[CB] UG`:
    - `UG: build A-tunnel-B`: on a cleared area, the spec's example heading east: A (5 belts, powered basic motor behind its first tile), entrance, 8 buried, exit, B (5 belts, no motor); a wall across buried tile 4 and a 3-tile north-heading row across buried tile 6. Ports are spawned entrance first.
    - `UG: build B-first pair`: a second example two rows up, 3 buried, exit spawned first, powered motor facing a B tile, a shelf in front of B's head.
    - `UG: seed 30 steel`: three stacks of 10 onto each example's first A tile.
    - `UG: report`: per example: linked, buried, `LineTiles`, the motor's inspect string, every belt item as `x<count> tile<i> p=<progress>` with `buried` appended when not visible, loose items in the area with their cell.
    - `UG: toggle motor power`, `UG: deconstruct exit`, `UG: deconstruct entrance`, `UG: kill entrance` (first example), `UG: destroy first buried item`.

- [ ] **Step 1: Write the scenario actions and the defs**, then build.

Run: `cd Source/ConveyorBelts && dotnet build -c Release`
Expected: errors for `Building_UndergroundPort` and `UndergroundRules` (not written yet).

- [ ] **Step 2: Implement** the classes and hooks above; run `python3 -I tools/make_textures.py`; build with 0 errors; `dotnet test` still 137 passed.

- [ ] **Step 3: Check in game** (harness, fresh quicktest map). After `UG: build A-tunnel-B`, `UG: build B-first pair`, `UG: seed 30 steel`, run `UG: report` at these points:

| When | Expected in the report |
|---|---|
| right after building | both examples `linked=True`; first: `buried=8`, 20 tiles, "Driving 20 tiles, 200 W"; second: `buried=3` |
| 450 ticks after seeding | first example: all three stacks on the entrance tile marked `buried`, nothing loose |
| 1000 ticks after seeding | first example: 30 steel loose on the cell after B, nothing on belts; second example: 30 steel in the shelf |
| seed again, tick 450, `UG: toggle motor power`, tick 600 | progress of every buried stack unchanged |
| `save_game`, `load_save`, tick 10 | same stacks at the same tiles and progress (± 10 ticks of travel on the powered example), both `linked=True` |
| `UG: destroy first buried item`, tick 2 | one stack fewer, no error |
| `UG: deconstruct exit` | both ports gone; the buried steel loose beside the exit; A and B are separate rows |
| rebuild, seed, tick 450, `UG: kill entrance` | both ports gone; stacks past the tunnel's middle beside the exit cell, the others beside the entrance cell |

Also: steel in equals steel out over the whole session (minus the destroyed stack); error log empty.

- [ ] **Step 4: Commit**

```bash
git add Defs Source Textures tools Assemblies
git commit -m "feat: underground belt ports: one row through the tunnel, pair removal"
```

---

### Task 4: Drawing, hand pick-up, inspect and selection

**Files:**
- Modify: `Source/ConveyorBelts/Map/BeltTextures.cs`, `BeltRenderer.cs`, `Source/ConveyorBelts/Jobs/FloatMenuOptionProvider_TakeFromBelt.cs`, `JobDriver_TakeFromBelt.cs`, `Source/ConveyorBelts/Buildings/Building_Belt.cs`, `Building_UndergroundPort.cs`, `Source/ConveyorBelts/Debug/CB_DebugActions.cs` (draw-plan log), `CB_UndergroundScenarios.cs`, `Languages/English/Keyed/CB_Keys.xml`

**Interfaces:**
- Consumes: `BeltSim.IsVisible`, `Building_UndergroundPort.End / Partner / Buried / Linked`, `BeltSim.LineTiles`.
- Produces:
  - `BeltTextures.UndergroundEntrance`, `BeltTextures.UndergroundExit` (`Material[]`, loaded with `LoadSet`).
  - `BeltRenderer.TilePlan.Tunnel` (`TunnelEnd`). For an entrance only the tail set and the entrance cover are drawn; for an exit only the head set and the exit cover; the cover is drawn at the port altitude (above items). Items for which `IsVisible` is false are not drawn and not counted.
  - `Building_Belt`: `protected virtual void AppendBeltInspect(StringBuilder sb, MapComponent_Belts comp)` holds today's line / items text, with the tile count from `Sim.LineTiles`. The port's override lists only visible items and adds the tunnel line.
  - Keys: `CB_UndergroundInspect` = `Tunnel: {0} buried tiles · {1} stacks buried · {2}` ({2} is `CB_Running` / `CB_Stopped`); `CB_UndergroundNoPartner` = `No partner`.
  - `Building_UndergroundPort.DrawExtraSelectionOverlays()`: a line between the two ports and the partner's cell outlined.
  - The right-click menu skips items that are not visible; `JobDriver_TakeFromBelt.Take` ends with `Incompletable`, taking nothing, when the item is no longer visible.
- Debug actions: the existing `Test: log draw plan` also prints `tunnel=<None|Entrance|Exit>` and which halves it draws; `UG: build four directions` (one 2-buried pair heading each way); `UG: take hidden item` (orders the first colonist to pick up the newest stack on the first example's entrance, then logs whether the job ended and where the stack is, 300 ticks later).

- [ ] **Step 1: Extend the debug actions**, build, and run `Test: log draw plan` on `UG: build four directions`.
Expected before the change: both halves drawn for port tiles, no `tunnel=`.

- [ ] **Step 2: Implement** the items above; build with 0 errors; `dotnet test` 137 passed.

- [ ] **Step 3: Check in game**

| Check | Expected |
|---|---|
| `Test: log draw plan` on four directions | each entrance: `tunnel=Entrance`, tail half only; each exit: `tunnel=Exit`, head half only; quaternion index equals the row's direction |
| items drawn (windowed `Perf: report`) with three stacks buried | drawn item count excludes the buried stacks |
| `Test: list belt float menu options at first item cell` on the entrance with stacks buried | no options for buried stacks |
| `UG: take hidden item` | job ended, stack still on the belt (or past the exit), nothing in the colonist's inventory |
| port inspect string (in `UG: report`) | `Tunnel: 8 buried tiles · 3 stacks buried · running`; A's belt tile says "Line: 20 tiles" |

- [ ] **Step 4: Commit**

```bash
git add Source Languages Assemblies
git commit -m "feat: underground ports draw one belt half and a cover; buried items hidden and untouchable"
```

---

### Task 5: The placing tool and the pairing rules

**Files:**
- Create: `Source/ConveyorBelts/Placement/Designator_Underground.cs`
- Modify: `Source/ConveyorBelts/Placement/UndergroundRules.cs`, `BeltCellRules.cs`, `Designator_BeltPath.cs`, `Source/ConveyorBelts/ConveyorBeltsMod.cs` (`BeltDefFixups` must not remove `Designator_Underground`), `Defs/DesignationCategoryDefs/CB_Conveyors.xml`, `Languages/English/Keyed/CB_Keys.xml`, `Source/ConveyorBelts/Debug/CB_PlacementTests.cs`

**Interfaces:**
- Consumes: `TunnelGeom.Snap`, `UndergroundRules.PortThingAt / PartnerOf / Props`, `BeltGizmos.SpawnBelt`, `GenConstruct.PlaceBlueprintForBuild`.
- Produces:
  - `public static AcceptanceReport UndergroundRules.CanPlacePair(IntVec3 entrance, IntVec3 exit, Rot4 rot, int buried, Map map)`. Refusals, in this order, with these keys:
    - `CB_UG_TooShort` = `Needs at least one buried tile.` (`buried < 1`)
    - `CB_UG_TooLong` = `At most {0} buried tiles.` (`buried > maxBuried`)
    - `CB_UG_PortBlocked` = `A port needs a free cell.` (a port cell is out of bounds, holds a belt, a port or a plan for either, holds a belt blocker (`BeltCellRules.HasBlockerForBelt`), or `GenConstruct.CanPlaceBlueprintAt` refuses the port def there)
    - `CB_UG_RunsAlong` = `Runs along another tunnel.`: a port thing on the same axis lies on any cell from entrance to exit; or the nearest same-axis port thing within `maxBuried + 1` cells beyond either end has a partner (`PartnerOf`) on the far side of that end.
  - `public static (int Steel, int Stuff, float Work) UndergroundRules.PairPrice(int buried)` = `(20 + 4n, 10 + 4n, 600 + 150n)` from the def and `Props` values.
  - `public static bool BeltCellRules.HasUndergroundPlan(IntVec3 c, Map map)`; `Designator_BeltPath.Evaluate` returns `Refused` for such a cell.
  - `public class Designator_Underground : Designator_Build` (built on the entrance def, so the stuff picker works): `public IntVec3? pendingStart; internal IntVec3? debugMouseCell; public AcceptanceReport lastReport;` `public bool CompletePair(IntVec3 mouse)` snaps, checks, and on success places both blueprints with `StuffDef` and the snapped rotation (god mode: spawns both, entrance first) and clears `pendingStart`; on refusal it shows the reason as a reject message and keeps `pendingStart`. First click, right-click / Esc cancel and `DrawStyleCategory => null` as in `Designator_BeltPath`.
  - Ghost: before the first click the entrance icon under the mouse; after it both icons, a line between them, green or red by `CanPlacePair`; beside the mouse the buried count and `PairPrice` (steel, the chosen stone, work), or the refusal text.
  - `CB_Conveyors.xml` lists the tool after the belt tool. Its label is "underground belt".
- Debug action `UG: placement tests` (in `CB_PlacementTests.cs`, same PASS / FAIL logging as the existing placement tests), each case on a cleared strip through `CompletePair`:

| Case | Expected |
|---|---|
| 1, 8 and 16 buried | placed: two blueprints, same stuff, same rotation, entrance at the first click |
| 0 buried; 17 buried; same cell twice | refused with `CB_UG_TooShort` / `CB_UG_TooLong` / `CB_UG_TooShort` |
| mouse off the axis (3 across, 1 up) | placed along the row, exit on the row |
| a port cell on a belt tile; on a wall; on a belt blueprint | refused, `CB_UG_PortBlocked` |
| wall, belt row and rock above the buried tiles | placed |
| second tunnel crossing the first at a right angle | placed |
| second tunnel inside the first; containing it; overlapping one end; opposite direction on the same cells | refused, `CB_UG_RunsAlong` |
| second tunnel starting on the cell after the first one's exit | placed |
| `edge`: first click on the map's edge cell; second click 5 beyond the map edge | refused with a message, no exception |
| belt path dragged across a planned entrance, and across a built one at a right angle | those tiles `Refused`; the pair is still there |
| belt path along a built port's own direction | that tile `Skip` |
| god mode, 4 buried | two built ports, `linked=True` |

- [ ] **Step 1: Write `UG: placement tests`**, build.
Expected: errors for `Designator_Underground` / `CanPlacePair`.

- [ ] **Step 2: Implement**; build with 0 errors; `dotnet test` 137 passed.

- [ ] **Step 3: Run `UG: placement tests`** in the harness.
Expected: every case PASS, final line `[CB] UG placement: 23/23 passed`, error log empty. Then log the ghost for a pending start with `debugMouseCell` set 9 east: `buried=8 steel=52 stuff=42 work=1800`.

- [ ] **Step 4: Commit**

```bash
git add Source Defs Languages Assemblies
git commit -m "feat: underground belt tool: two clicks, straight-line snap, pairing rules"
```

---

### Task 6: Per-pair price, deconstruction time, a port never stands alone

**Files:**
- Create: `Source/ConveyorBelts/Patches/Patch_UndergroundCost.cs`, `Source/ConveyorBelts/Patches/Patch_UndergroundPair.cs`, `Source/ConveyorBelts/Buildings/StatPart_UndergroundWork.cs`
- Modify: `Source/ConveyorBelts/Placement/UndergroundRules.cs`, `Source/ConveyorBelts/Debug/CB_UndergroundScenarios.cs`

**Interfaces:**
- Consumes: `UndergroundRules.EndOf / PartnerOf / Props / RemovingPair`, `Building_UndergroundPort.PairWork`.
- Produces:
  - `public static int UndergroundRules.BuriedFor(Thing portThing)`: for an entrance in any form (blueprint, frame, building) the buried count to its partner in any form; 0 for an exit or when alone.
  - `public static List<ThingDefCountClass> UndergroundRules.WithTunnelShare(List<ThingDefCountClass> cost, ThingDef stuff, int buried)`: a **new** list (the game caches the one passed in) with `buried × steelPerTile` added to Steel and `buried × stuffPerTile` to `stuff`.
  - Harmony postfixes, each acting only when `EndOf(...)` is not None (targets verified in 1.7.5041):
    - `Blueprint_Build.TotalMaterialCost()` and `Frame.TotalMaterialCost()`: `WithTunnelShare(__result, stuff, BuriedFor(__instance))`.
    - `Blueprint_Build.WorkTotal` getter (protected) and `Frame.WorkToBuild` getter: `__result += BuriedFor(__instance) × workPerTile`.
    - `CostListCalculator.CostListAdjusted(Thing)`: the same share for a built entrance (the refund).
    - `JobDriver_Deconstruct.TotalNeededWork` getter (protected): for a port, `Mathf.Max(20f, PairWork)` (no 3000 cap).
  - `StatPart_UndergroundWork : StatPart`, added to `StatDefOf.WorkToBuild.parts` at startup: a request for a port def without a thing gives `portWork`; a request for a built port gives its `PairWork`; a frame or blueprint thing is left alone.
  - Pair removal for plans, in `Patch_UndergroundPair`: when a port blueprint (`Blueprint_Build.DeSpawn(DestroyMode)`) or frame (`Frame.Destroy(DestroyMode)`) goes with mode `Cancel`, `Deconstruct` or `KillFinalize` and `RemovingPair` is false, find its partner by position before it goes and destroy the partner with `DestroyMode.Cancel` afterwards, under `RemovingPair`. `Vanish` (blueprint to frame, frame to building) and `FailConstruction` do nothing.
- Debug action `UG: price tests` (PASS / FAIL logging), default stone for the stuff:

| Case | Expected |
|---|---|
| blueprints, 8 buried | entrance: Steel 42, blocks 37, work 1500; exit: Steel 10, blocks 5, work 300 |
| blueprints, 1 and 16 buried | entrance: 14 / 9 / 450 and 74 / 69 / 2700 |
| `mixed`: entrance blueprint turned into a frame, exit still a blueprint; then exit built, entrance a frame | entrance frame: Steel 42, blocks 37, `WorkToBuild` 1500 both times |
| `EntranceDef.GetStatValueAbstract(WorkToBuild, BlocksGranite)` | 300 |
| built pair, 8 buried | each port's `WorkToBuild` stat 1800; entrance `CostListAdjusted()`: Steel 42, blocks 37; exit: 10 and 5 |
| built pair, 16 buried | 3000 on each |
| cancel the entrance blueprint; cancel the exit blueprint (two fresh pairs) | the other half is gone too |
| entrance frame holding 20 steel, cancel the exit blueprint | frame gone, its 20 steel loose beside it |
| exit built, cancel the entrance blueprint | exit gone, 10 steel and 5 blocks loose beside it |
| `Frame.FailConstruction` on the entrance frame | exit plan still there, entrance is a blueprint again |
| built pair, 8 buried, exit destroyed with `Deconstruct` | both gone; beside the entrance about half of 42 steel and 37 blocks, beside the exit about half of 10 and 5 |

- [ ] **Step 1: Write `UG: price tests`**, build, run it.
Expected: FAIL on every priced case (entrance shows 10 / 5 and a stone-multiplied work), cancel cases FAIL.

- [ ] **Step 2: Implement**; build with 0 errors; `dotnet test` 137 passed.

- [ ] **Step 3: Run `UG: price tests` and `UG: placement tests`**
Expected: `[CB] UG price: 14/14 passed`, placement still 23/23, error log empty.

- [ ] **Step 4: Built by colonists.** On a quicktest map with steel and blocks in a stockpile, place a 3-buried pair without god mode between two short rows, let the colonists build it (tick until both ports are built), then `UG: seed 30 steel` style seeding on the row and a report.
Expected: 22 steel and 17 blocks delivered to the entrance, 10 and 5 to the exit; after building `linked=True` and items come out at the exit. Then designate the exit for deconstruction and tick: both ports gone, the job's work was 1050.

- [ ] **Step 5: Commit**

```bash
git add Source Assemblies
git commit -m "feat: underground pair price by length; cancel and deconstruct act on both ports"
```

---

### Task 7: Whole-feature verification and notes

**Files:**
- Modify: `docs/NOTES.md`, `docs/superpowers/specs/2026-12-28-underground-belts-design.md` (status line)

- [ ] **Step 1: Run the spec's in-game list end to end** on one fresh map and record each result: the A / tunnel / B example with one motor; totals in equal totals out; save and load mid-flow with items buried (dump lines identical before and after); `UG: placement tests`; `UG: price tests`; deconstruct from each end; kill one port; a tunnel under a wall, under a crossing belt, two tunnels crossing; `Perf: report` with the examples in view (frames drawn, 0 errors).
Expected: all as in Tasks 3 to 6; `dotnet test` 137 passed; error log empty.

- [ ] **Step 2: Update `docs/NOTES.md`**: "What it does" (the tool, the row and motor rule, what ports cannot do), the Buildings table (ports, per-tile price, 3× watts), the Textures table (the four files), Build and test (137 tests), a Verification block with the results of Step 1, "Not checked on screen" (covers and belt halves in four directions, items going under the cover, the selection line, the ghost and price read-out), Known limits (free cells only; entrance fed only by the belt behind it; no filters; buried items rot at the entrance's temperature; a belt pointing at a port from the side waits). Set the spec's status line to implemented.

- [ ] **Step 3: Commit**

```bash
git add docs
git commit -m "docs: v2.2 underground belts notes"
```
