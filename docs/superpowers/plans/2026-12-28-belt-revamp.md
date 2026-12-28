# Belt Revamp (v2) Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** One belt type driven by tiered motors, with input/output ports that are per-tile settings of the belt, a direction-based Config tab, and belts/ports drawn from animated texture sets.

**Architecture:** The game-free simulation (`Source/ConveyorBelts/Sim/`) loses belt tiers and sinks and gains motor tiers, a stop-at-centre gate, a centre insert, a front-filter callback and two "waiting" lists. `Building_Belt` owns three `BeltPort` settings; after every `Sim.Tick` the map component runs a port pass that hands gate/end items to machines through the existing pusher source/target code. Belts are no longer in the map mesh: `BeltRenderer` draws tail + head + port quads each frame.

**Tech Stack:** C# (net10.0), RimWorld 1.7 (`Assembly-CSharp.dll`, `UnityStubs.dll`), Harmony, xunit (sim tests only), Python 3 stdlib (placeholder textures), RimTestHarness (`../RimTestHarness/runner/runner.js`) for in-game checks.

**Spec:** `docs/superpowers/specs/2026-12-28-belt-revamp-design.md`

## Global Constraints

- `Sim/` compiles with no RimWorld/Unity reference (the test project includes `Sim/**/*.cs` only).
- Nothing called from inside `BeltSim.Tick()` (the `IBeltHost` callbacks) may change the sim. All port work runs after `Sim.Tick()`.
- defNames: `CB_Belt`, `CB_BeltMotor`, `CB_BeltMotor_Fast`, `CB_BeltMotor_Express`. No old-save migration.
- Tier specs (unchanged values, now per motor): 1.5 / 3 / 6 tiles/s, max stack 10 / 25 / 75, 5 / 10 / 20 W per tile. Motor base 20 W, standby 5 W, **25 W per open port**.
- Arm cycle = `round(0.5 / tilesPerTick)` ticks: 20 / 10 / 5.
- Port defaults: front = blacklist, empty (allows everything); left/right = whitelist, empty (allows nothing), mode auto.
- Textures: 256×256, authored heading north, folders `Textures/ConveyorBelts/Belt/{Tail_End,Tail_Mid,Head_End,Head_Mid}/0..3.png`, `Textures/ConveyorBelts/Port/0..7.png`, `Textures/ConveyorBelts/Belt/Icon.png`. The loader accepts any number of consecutively numbered frames.
- 6 segments per tile; belt animation step rate capped at 1 frame per screen frame; stopped lines show frame 0.
- UI text: short labels, no descriptions that repeat what a picture shows (v1.1 rule).
- Build: `cd Source/ConveyorBelts && dotnet build -c Release`; tests: `cd Source/ConveyorBelts.Tests && dotnet test`. No hot reload: restart the game after a build.

## Review Focus

1. A belt is removed (or its line's motor loses power) while an item waits at its gate or an input cycle is pending: the item drops on the cell like any belt item, the pending input does nothing, no exception. (Tests: Task 2 `RemoveBelt_ReturnsGatedItems`; Task 6 scenario G.)
2. A stack larger than what the target or the line takes (75 steel on a shelf into a stack-10 line; a 10-stack into a shelf with room for 3): it is split, the rest stays where it was, counts add up. (Tests: Task 2 `InsertCenter_RefusedAboveMaxStack`; Task 6 scenarios A and C check totals.)
3. Save and load with items at a gate and ports mid-cycle: every item comes back on its cell, gated items are evaluated again, ports resume idle. (Tests: Task 2 `RestoredItemAtCenter_IsGatedAgain`; Task 10 save/load check.)
4. The machine a hand-set port points at is removed or replaced: the port keeps its mode and filter, shows "None", side outputs let items carry on, no errors. (Test: Task 6 scenario F.)
5. Rotating a belt that holds items and has ports set: items stay on the cell, left stays left, the sim flags follow; rotated head-on into another belt the item just waits. (Tests: Task 2 `SetBelt_KeepsItemsAndGate`; Task 8 rotate check.)

---

## File structure

| File | Responsibility |
|---|---|
| `Sim/BeltSim.cs` | belt cells (no tier), add/set/remove |
| `Sim/BeltSim.Motors.cs` | motors with tiers, driver election, line tier, watts |
| `Sim/BeltSim.Items.cs` | advance, belt-to-belt transfer, insert at entry |
| `Sim/BeltSim.Ports.cs` (new) | gate, centre insert, waiting lists, port count, front-filter flag |
| `Sim/PortRules.cs` (new) | pure decisions: which exit takes an item, auto mode |
| `Sim/BeltAnim.cs` (new) | pure frame maths for belt and arm animation |
| `Sim/PortTypes.cs` (new) | `PortMode`, `PortSide`, side→Dir |
| `Sim/IBeltHost.cs` | + `MayLeaveFront`; `Sim/IBeltSink.cs` deleted |
| `Ports/` (renamed from `Pusher/`) | `PullSources`, `PushTargets`, adapters (as v1.1), + `PortMachines.cs` (building-only recognition) |
| `Ports/BeltPort.cs` (new) | one direction's settings + arm state |
| `Buildings/Building_Belt.cs` | belt thing: ports, config, gizmos, inspect |
| `Buildings/Building_Belt.Ports.cs` (new) | gate/end/input handling, neighbour refresh |
| `Buildings/Building_BeltMotor.cs`, `MotorTierExtension.cs` | motor + tier |
| `Map/MapComponent_Belts.cs` | registry, port pass, host callbacks, animation phases |
| `Map/BeltTextures.cs` (new), `Map/BeltRenderer.cs` | frame materials; drawing |
| `Patches/Patch_BuildingNeighbours.cs` (new) | tells adjacent belts when a building appears/goes |
| `Placement/` | one designator, `BeltGizmos` (no tiers), `MotorGizmos` (new) |
| `UI/ITab_Port.cs`, `Section_PortCompass.cs` (new), `Section_ItemFilter.cs` | Config tab |
| `Debug/CB_DebugActions.cs` | seeds, dump, perf, port scenarios (rewritten); `CB_PlacementTests.cs` pruned; `CB_UpgradeTests.cs` deleted |
| `Defs/`, `Languages/`, `Textures/`, `tools/make_textures.py` | content |

Deleted: `Buildings/Building_InputPort.cs`, `Building_OutputPort.cs`, `Building_PusherPort.cs`, `BeltTierExtension.cs`, `UI/Section_HaulPriority.cs`, `Section_OutputModes.cs`, `Section_PusherLinks.cs`, old `Textures/ConveyorBelts/{Belt_*,InputPort_*,OutputPort_*,PusherPort_*}.png`.

---

### Task 1: Sim — one belt type, motor tiers, no sinks

**Files:** Modify `Sim/BeltSim.cs`, `Sim/BeltSim.Motors.cs`, `Sim/BeltSim.Items.cs`, `Sim/BeltSim.Lines.cs`; delete `Sim/IBeltSink.cs`; Test `ConveyorBelts.Tests/{ItemTests,LineTests,MotorTests}.cs`.

**Interfaces — Produces:**
- `void AddBelt(Cell c, Dir dir)`, `void SetBelt(Cell c, Dir dir)`, `bool TryGetBelt(Cell c, out Dir dir)` (tier parameters removed).
- `void AddMotor(Cell motor, Dir facing, int tier)`; a second `AddMotor` on the same cell updates facing and tier.
- `int LineTier(int lineId)` — the driver's tier, 0 when the line has no motor.
- `int MaxStackAt(Cell belt)` — `Tiers.Get(LineTier(line)).MaxStack` (0 for no belt).
- Driver election: among motors facing the line, a powered one beats an unpowered one; among equals the higher tier wins; ties keep the first registered.
- `IReadOnlyList<(Cell Cell, long Handle)> EndWaiting` — filled by each `Tick()`: front items at progress 1 on running lines whose front cell holds **no belt**.
- `const float PortWatts = 25f`; `void SetPortCount(Cell c, int n)`; `MotorStatus.Watts` when driving = `20 + tiles × Tiers.Get(motorTier).WattsPerTile + PortWatts × Σ portCount`.
- Removed: `AddSink`, `RemoveSink`, `IBeltSink`, `BeltCell.Tier`.

- [ ] **Step 1: Update the existing tests to the new signatures** (drop the tier argument; delete `Lines_MixedTiersAreOneLine`, `Sink_*`; `TestSink` uses become nothing — `SideMerge_IsRoundRobin` and `FastIntoBasic_KeepsHalfTileGap` drain the last belt by calling `TryRemoveItem` on its `EndWaiting` entries after each tick). Replace tier-per-belt tests with the ones below.

```csharp
// MotorTests
[Fact] public void LineRunsAtDriverTierSpeed() {
    var s = New(); s.AddBelt(new(0,0), Dir.East);
    s.AddMotor(new(0,1), Dir.South, Tiers.Express); s.SetMotorPowered(new(0,1), true);
    s.TryInsert(new(0,0), Dir.West, 1, 1); s.Tick();
    Assert.InRange(s.ItemsAt(new(0,0))[0].Progress, 0.0999f, 0.1001f);
    Assert.Equal(75, s.MaxStackAt(new(0,0)));
}
[Fact] public void HighestPoweredTierDrives_TiesGoToFirst() {
    var s = Row();                                   // 6 east belts at z=0
    var a = new Cell(2,1); var b = new Cell(3,-1); var c = new Cell(4,1);
    s.AddMotor(a, Dir.South, Tiers.Basic); s.AddMotor(b, Dir.North, Tiers.Fast); s.AddMotor(c, Dir.South, Tiers.Fast);
    s.SetMotorPowered(a, true);
    Assert.Equal(MotorState.Driving, s.GetMotorStatus(a).State);        // only powered one
    s.SetMotorPowered(b, true); s.SetMotorPowered(c, true);
    Assert.Equal(MotorState.Driving, s.GetMotorStatus(b).State);        // fast beats basic; b before c
    Assert.Equal(Tiers.Fast, s.LineTier(s.LineIdAt(new(0,0))));
    Assert.Equal(new MotorStatus(MotorState.Driving, 6, 20f + 6 * 10f), s.GetMotorStatus(b));
}
[Fact] public void OpenPortsAddWatts() {
    var s = Row(); s.AddMotor(new(2,1), Dir.South, Tiers.Basic); s.SetMotorPowered(new(2,1), true);
    s.SetPortCount(new(1,0), 2); s.SetPortCount(new(4,0), 1);
    Assert.Equal(20f + 6 * 5f + 3 * 25f, s.GetMotorStatus(new(2,1)).Watts);
}
[Fact] public void NoMotor_LineTierIsBasic() {
    var s = New(); s.RequireMotors = false; s.AddBelt(new(0,0), Dir.East);
    Assert.Equal(10, s.MaxStackAt(new(0,0)));
}
// ItemTests
[Fact] public void EndWaiting_ListsOpenEndsOnly() {
    var (s, _) = New();
    s.AddBelt(new(0,0), Dir.East); s.AddBelt(new(0,2), Dir.East); s.AddBelt(new(1,2), Dir.West);   // second is head-on
    s.TryInsert(new(0,0), Dir.West, 1, 1); s.TryInsert(new(0,2), Dir.West, 2, 1);
    Ticks(s, 45);
    Assert.Equal(new[] { (new Cell(0,0), 1L) }, s.EndWaiting.ToArray());
}
[Fact] public void LineSplit_FastLineIntoBasicLine() {   // replaces TierSplit_ExpressIntoBasic
    var (s, h) = New(true);
    s.AddBelt(new(0,0), Dir.East); s.AddBelt(new(1,0), Dir.North);
    s.AddMotor(new(0,1), Dir.South, Tiers.Express); s.SetMotorPowered(new(0,1), true);
    s.AddMotor(new(2,0), Dir.West, Tiers.Basic); s.SetMotorPowered(new(2,0), true);
    Assert.True(s.TryInsert(new(0,0), Dir.West, 5, 75));
    Ticks(s, 11);
    Assert.Equal(10, s.ItemsAt(new(1,0)).Single().Count);
    Assert.Equal(65, s.ItemsAt(new(0,0)).Single().Count);
}
```
Existing motor tests keep their expected watts by registering `Tiers.Basic` motors on rows of 6 belts (`20 + 6×5 = 50`, not 55).

- [ ] **Step 2:** Run `dotnet test`; expect compile errors (missing overloads).
- [ ] **Step 3:** Implement the interface above. Per-line tier is cached next to `lineDriver` in `EnsureDrivers`.
- [ ] **Step 4:** `dotnet test` → all pass.
- [ ] **Step 5:** Commit `refactor(sim): one belt type, motor tiers, open ends listed instead of sinks`.

### Task 2: Sim — centre gate, centre insert, front filter

**Files:** Create `Sim/BeltSim.Ports.cs`; modify `Sim/BeltItem.cs`, `Sim/BeltSim.cs`, `Sim/BeltSim.Items.cs`, `Sim/IBeltHost.cs`, `ConveyorBelts.Tests/Fakes.cs`; Test `ConveyorBelts.Tests/PortSimTests.cs` (new).

**Interfaces — Produces:**
- `BeltItem.Cleared` (bool): the item has passed (or bypasses) this tile's gate. Reset to false when an item enters a tile.
- `void SetGate(Cell c, bool on)`; `void ReleaseGate(Cell c, long handle)`.
- Gate rule in advance: on a tile with the gate on, an item with `!Cleared` and `Progress <= 0.5` never passes 0.5; when it reaches it, `Progress` is exactly `0.5f` and it is listed in `IReadOnlyList<(Cell Cell, long Handle)> GateWaiting` on every tick it sits there (running lines only).
- `bool CanInsertCenter(Cell c)` — belt exists, fewer than 2 items, every item at least 0.5 away from the centre (so only at ≈0 or ≈1).
- `bool TryInsertCenter(Cell c, Dir fromSide, long handle, int count)` — also refuses `count <= 0` or above `MaxStackAt(c)`; inserts at `Progress = 0.5f`, `Cleared = true`.
- `RestoreItem` sets `Cleared = item.Progress > 0.5f + Eps` when the caller left it false.
- `void SetFrontFiltered(Cell c, bool on)`; `IBeltHost.MayLeaveFront(Cell belt, long handle)` is asked only for belts flagged so, before a belt-to-belt transfer; false = the item stays at the end.
- `SetBelt` keeps `Gate`, `FrontFiltered`, port count and items.
- `FakeHost.Blocked` (`HashSet<long>`): handles `MayLeaveFront` refuses.

- [ ] **Step 1: Write the failing tests** (`PortSimTests`, helpers as in `ItemTests`):

```csharp
[Fact] public void Gate_StopsAtCenter_UntilReleased() {
    var (s, _) = New(); s.AddBelt(new(0,0), Dir.East); s.SetGate(new(0,0), true);
    s.TryInsert(new(0,0), Dir.West, 1, 1);
    Ticks(s, 60);
    Assert.Equal(0.5f, s.ItemsAt(new(0,0))[0].Progress);
    Assert.Equal(new[] { (new Cell(0,0), 1L) }, s.GateWaiting.ToArray());
    s.ReleaseGate(new(0,0), 1); Ticks(s, 20);
    Assert.Equal(1f, s.ItemsAt(new(0,0))[0].Progress);
    Assert.Empty(s.GateWaiting);
}
[Fact] public void Gate_HeldItemBlocksTheOneBehind() {
    var (s, _) = New(); s.AddBelt(new(0,0), Dir.East); s.SetGate(new(0,0), true);
    s.TryInsert(new(0,0), Dir.West, 1, 1); Ticks(s, 30); s.TryInsert(new(0,0), Dir.West, 2, 1); Ticks(s, 60);
    Assert.Equal(0.5f, s.ItemsAt(new(0,0))[0].Progress);
    Assert.Equal(0f, s.ItemsAt(new(0,0))[1].Progress);
}
[Fact] public void Gate_NextTileGatesAgain() {     // Cleared resets on entering a tile
    var (s, _) = New(); s.AddBelt(new(0,0), Dir.East); s.AddBelt(new(1,0), Dir.East);
    s.SetGate(new(0,0), true); s.SetGate(new(1,0), true);
    s.TryInsert(new(0,0), Dir.West, 1, 1); Ticks(s, 25); s.ReleaseGate(new(0,0), 1); Ticks(s, 80);
    Assert.Equal(0.5f, s.ItemsAt(new(1,0)).Single().Progress);
}
[Fact] public void Gate_Off_ItemsPass() {
    var (s, _) = New(); s.AddBelt(new(0,0), Dir.East); s.SetGate(new(0,0), true);
    s.TryInsert(new(0,0), Dir.West, 1, 1); Ticks(s, 30); s.SetGate(new(0,0), false); Ticks(s, 30);
    Assert.Equal(1f, s.ItemsAt(new(0,0))[0].Progress);
}
[Fact] public void StoppedLine_ReportsNoGateOrEndWaiting() {
    var (s, _) = New(true); s.AddBelt(new(0,0), Dir.East); s.SetGate(new(0,0), true);
    s.RestoreItem(new(0,0), new BeltItem { Handle = 1, Count = 1, Progress = 0.5f });
    s.Tick();
    Assert.Empty(s.GateWaiting); Assert.Empty(s.EndWaiting);
}
[Fact] public void InsertCenter_NeedsFreeCenter() {
    var (s, _) = New(); s.AddBelt(new(0,0), Dir.East);
    Assert.True(s.CanInsertCenter(new(0,0)));
    Assert.True(s.TryInsertCenter(new(0,0), Dir.North, 1, 1));
    Assert.Equal(0.5f, s.ItemsAt(new(0,0))[0].Progress);
    Assert.False(s.CanInsertCenter(new(0,0)));
    Ticks(s, 20);                                     // first item now at the end
    Assert.True(s.TryInsertCenter(new(0,0), Dir.North, 2, 1));
    Assert.False(s.TryInsertCenter(new(0,0), Dir.North, 3, 1));   // two items per tile
}
[Fact] public void InsertCenter_SkipsThisTilesGate() {
    var (s, _) = New(); s.AddBelt(new(0,0), Dir.East); s.SetGate(new(0,0), true);
    s.TryInsertCenter(new(0,0), Dir.North, 1, 1); Ticks(s, 30);
    Assert.Equal(1f, s.ItemsAt(new(0,0))[0].Progress);
}
[Fact] public void InsertCenter_RefusedAboveMaxStack() {
    var (s, _) = New(); s.AddBelt(new(0,0), Dir.East);
    Assert.False(s.TryInsertCenter(new(0,0), Dir.North, 1, 11));
    Assert.False(s.TryInsertCenter(new(0,0), Dir.North, 1, 0));
    Assert.False(s.TryInsertCenter(new(9,9), Dir.North, 1, 1));
}
[Fact] public void FrontFilter_BlocksHandOver_UntilAllowed() {
    var (s, h) = New(); s.AddBelt(new(0,0), Dir.East); s.AddBelt(new(1,0), Dir.East);
    s.SetFrontFiltered(new(0,0), true); h.Blocked.Add(1);
    s.TryInsert(new(0,0), Dir.West, 1, 1); Ticks(s, 80);
    Assert.Equal(1f, s.ItemsAt(new(0,0)).Single().Progress);
    Assert.Empty(s.EndWaiting);                       // a belt is in front: not an open end
    h.Blocked.Clear(); Ticks(s, 2);
    Assert.Single(s.ItemsAt(new(1,0)));
}
[Fact] public void RemoveBelt_ReturnsGatedItems() {
    var (s, _) = New(); s.AddBelt(new(0,0), Dir.East); s.SetGate(new(0,0), true);
    s.TryInsert(new(0,0), Dir.West, 1, 4); Ticks(s, 40);
    var dropped = new List<BeltItem>(); s.RemoveBelt(new(0,0), dropped);
    Assert.Equal(4, dropped.Single().Count);
    s.Tick(); Assert.Empty(s.GateWaiting);
}
[Fact] public void RestoredItemAtCenter_IsGatedAgain() {
    var (s, _) = New(); s.AddBelt(new(0,0), Dir.East); s.SetGate(new(0,0), true);
    s.RestoreItem(new(0,0), new BeltItem { Handle = 1, Count = 1, Progress = 0.5f });
    s.RestoreItem(new(0,0), new BeltItem { Handle = 2, Count = 1, Progress = 0f });
    s.Tick();
    Assert.Contains((new Cell(0,0), 1L), s.GateWaiting);
}
[Fact] public void SetBelt_KeepsItemsAndGate() {
    var (s, _) = New(); s.AddBelt(new(0,0), Dir.East); s.SetGate(new(0,0), true);
    s.TryInsert(new(0,0), Dir.West, 1, 1); Ticks(s, 40);
    s.SetBelt(new(0,0), Dir.South); Ticks(s, 5);
    Assert.Equal(0.5f, s.ItemsAt(new(0,0)).Single().Progress);
    Assert.Single(s.GateWaiting);
}
```
- [ ] **Step 2:** `dotnet test` → the new tests fail to compile.
- [ ] **Step 3:** Implement. The gate cap goes in `AdvanceTile` before the gap cap of the following item; `GateWaiting`/`EndWaiting` are cleared at the start of `Tick()`.
- [ ] **Step 4:** `dotnet test` → all pass.
- [ ] **Step 5:** Commit `feat(sim): centre gate, centre insert, front filter`.

### Task 3: Sim — port rules and animation maths

**Files:** Create `Sim/PortTypes.cs`, `Sim/PortRules.cs`, `Sim/BeltAnim.cs`; Test `ConveyorBelts.Tests/PortRulesTests.cs`, `BeltAnimTests.cs`.

**Interfaces — Produces:**
```csharp
public enum PortMode : byte { Disabled, Input, Output }
public enum PortSide : byte { Front = 0, Left = 1, Right = 2 }
public static Dir ToDir(this PortSide s, Dir beltDir);      // Front = beltDir, Left = beltDir.Left(), Right = beltDir.Right()

public enum GateDecision { Release, Wait, TakeLeft, TakeRight, TakeFront }
public readonly record struct ExitState(bool Open, bool Allows, bool HasRoom, bool ArmFree);
public static class PortRules {
    // frontPort: the head is a port (machine in front). front.Open is ignored.
    public static GateDecision Decide(ExitState left, ExitState right, bool frontPort, ExitState front, bool preferRight);
    public static PortMode AutoMode(bool takes, bool gives);   // takes → Output, else gives → Input, else Disabled
}
public static class BeltAnim {
    public const int SegmentsPerTile = 6;
    public static int CycleTicks(float tilesPerTick);                       // max(1, round(0.5 / tilesPerTick))
    public static float Advance(float phase, float tilesPerTick, int ticks, int frames, float maxStep = 1f);
    public static int Frame(float phase, int frames);
    public static int ArmFrame(int ticksSinceStart, int cycleTicks, int frames);   // 0 outside [0, cycleTicks)
}
```
`Decide` implements spec §4.4 exactly: (1) a side with Open∧Allows∧HasRoom takes it — `preferRight` picks between two, a busy arm falls to the other side if that one is free, otherwise Wait; (2) else frontPort∧front.Allows → TakeFront when HasRoom∧ArmFree, otherwise Wait; (3) else front.Allows → Release; (4) else Wait if some side is Open∧Allows, otherwise Release.

- [ ] **Step 1: Failing tests**

```csharp
static readonly ExitState Off = default, Ready = new(true, true, true, true), Full = new(true, true, false, true),
    Busy = new(true, true, true, false), Deny = new(true, false, false, true), FrontOk = new(false, true, true, true),
    FrontDeny = new(false, false, false, true);
[Theory]
[MemberData(nameof(Cases))]
public void Decide_FollowsSpec(ExitState l, ExitState r, bool fp, ExitState f, bool pr, GateDecision want)
    => Assert.Equal(want, PortRules.Decide(l, r, fp, f, pr));
// Cases:
// Ready, Off,   false, FrontOk,   false -> TakeLeft
// Ready, Ready, false, FrontOk,   false -> TakeLeft;   same with preferRight true -> TakeRight
// Busy,  Ready, false, FrontOk,   false -> TakeRight   (other side free)
// Busy,  Off,   false, FrontOk,   false -> Wait
// Full,  Off,   false, FrontOk,   false -> Release     (overflow passes on)
// Deny,  Off,   false, FrontOk,   false -> Release
// Off,   Off,   true,  FrontOk,   false -> TakeFront
// Off,   Off,   true,  new(false,true,false,true), false -> Wait   (machine full)
// Off,   Off,   true,  new(false,true,true,false), false -> Wait   (front arm busy)
// Full,  Off,   false, FrontDeny, false -> Wait        (front refuses, side allows)
// Deny,  Off,   false, FrontDeny, false -> Release     (no exit allows it)
// Ready, Off,   true,  FrontOk,   false -> TakeLeft    (sides before front)
// Off,   Off,   true,  FrontDeny, false -> Release
[Fact] public void AutoMode_Table() {
    Assert.Equal(PortMode.Output, PortRules.AutoMode(true, true));
    Assert.Equal(PortMode.Output, PortRules.AutoMode(true, false));
    Assert.Equal(PortMode.Input, PortRules.AutoMode(false, true));
    Assert.Equal(PortMode.Disabled, PortRules.AutoMode(false, false));
}
[Fact] public void Sides() {
    Assert.Equal(Dir.West, PortSide.Left.ToDir(Dir.North)); Assert.Equal(Dir.East, PortSide.Right.ToDir(Dir.North));
    Assert.Equal(Dir.North, PortSide.Left.ToDir(Dir.East)); Assert.Equal(Dir.East, PortSide.Front.ToDir(Dir.East));
}
// BeltAnimTests
[Fact] public void CycleTicks_PerTier() {
    Assert.Equal(20, BeltAnim.CycleTicks(1.5f / 60f)); Assert.Equal(10, BeltAnim.CycleTicks(3f / 60f)); Assert.Equal(5, BeltAnim.CycleTicks(6f / 60f));
}
[Fact] public void Advance_24StepsPerTile_Wraps_AndCaps() {
    float p = 0f; for (int i = 0; i < 40; i++) p = BeltAnim.Advance(p, 1.5f / 60f, 1, 4);   // one tile of travel
    Assert.InRange(p, -0.01f, 0.01f);                                                        // 24 steps = 6 loops of 4
    Assert.InRange(BeltAnim.Advance(0f, 6f / 60f, 3, 4), 0.999f, 1.001f);                    // 7.2 steps capped to 1
    Assert.Equal(0f, BeltAnim.Advance(0f, 1.5f / 60f, 0, 4));                                // paused
    Assert.Equal(3, BeltAnim.Frame(3.9f, 4)); Assert.Equal(0, BeltAnim.Frame(0f, 4));
}
[Fact] public void ArmFrame_PlaysOnce() {
    Assert.Equal(0, BeltAnim.ArmFrame(-1, 20, 8)); Assert.Equal(0, BeltAnim.ArmFrame(0, 20, 8));
    Assert.Equal(4, BeltAnim.ArmFrame(10, 20, 8)); Assert.Equal(7, BeltAnim.ArmFrame(19, 20, 8));
    Assert.Equal(0, BeltAnim.ArmFrame(20, 20, 8)); Assert.Equal(0, BeltAnim.ArmFrame(5, 20, 1));
}
```
- [ ] **Step 2-4:** fail → implement → `dotnet test` passes.
- [ ] **Step 5:** Commit `feat(sim): port exit rules and animation frame maths`.

### Task 4: Content — textures, defs, keys

**Files:** Modify `tools/make_textures.py`, `Defs/ThingDefs_Buildings/CB_Belts.xml`, `CB_Machines.xml`, `Defs/DesignationCategoryDefs/CB_Conveyors.xml`, `Languages/English/Keyed/CB_Keys.xml`, `About/About.xml` (description only if it names removed buildings); delete old textures; generate new ones.

- [ ] **Step 1:** Rewrite `tools/make_textures.py` to take a size per image and emit: the four belt sets (4 frames each: dark side rails, grey surface, slat lines every 256/6 px shifted by `frame/4` of a slat pitch toward the top; `*_End` variants close the half with a rounded roller, `*_Mid` run to the edge; tail sets paint only rows 128..255, head sets rows 0..127, the rest transparent), `Belt/Icon.png` (Tail_End + Head_End frame 0 composed, plus a white arrow), `Port/0..7.png` (a base plate on the top edge and an arm whose tip is at the centre in frame 0, at the top edge in frame 4 and back near the centre in frame 7; everything else transparent), `Motor_{dir}`, `Motor_Fast_{dir}`, `Motor_Express_{dir}` (64 px, grey body with a yellow / red / blue band), and the three UI icons (unchanged) plus `UI/Rotate.png` reuse of `RotateMotor`.
- [ ] **Step 2:** Run `python3 -I tools/make_textures.py`; `git rm` the old belt and port PNGs. Check: `file Textures/ConveyorBelts/Belt/Head_Mid/3.png` reports `256 x 256`, and there are 16 + 1 + 8 belt/port files.
- [ ] **Step 3:** Defs. `CB_Belt`: `thingClass ConveyorBelts.Building_Belt`, `Graphic_Single` on `ConveyorBelts/Belt/Icon`, `<drawerType>None</drawerType>`, `uiIconPath ConveyorBelts/Belt/Icon`, `inspectorTabs` `ConveyorBelts.ITab_Port`, everything else as today's `CB_BeltBase` (no `replaceTags`, no modExtension). Motors: abstract `CB_MotorBase` (today's motor def + `<replaceTags><li>CB_BeltMotor</li></replaceTags>`), three children with `ConveyorBelts.MotorTierExtension` tier 0/1/2, costs 10+1 / 20+2 / 30+4, labels "belt motor", "fast belt motor", "express belt motor", description one line each with speed and stack. Remove the three port defs. `CB_Conveyors.xml`: one `ConveyorBelts.Designator_BeltPath`.
- [ ] **Step 4:** Keys: remove tier, haul-priority, output-mode and pusher keys; keep filter keys; add `CB_TabConfig` "Config", `CB_Config` "Config", `CB_PortFront` "Front", `CB_PortLeft` "Left", `CB_PortRight` "Right", `CB_ModeDisabled` "Disabled", `CB_ModeInput` "Input", `CB_ModeOutput` "Output", `CB_PortSees` "→ {0}", `CB_Ground` "Ground", `CB_Belt` "Belt" (replaces `CB_PusherBelt`), `CB_FilterSummaryAll` "Filter: all", `CB_FilterSummaryNone` "Filter: none", `CB_FilterSummaryN` "Filter: {0} items", `CB_FilterSummaryAllBut` "Filter: all but {0}", `CB_FilterOf` "{0} filter", `CB_Whitelist` "Whitelist", `CB_Blacklist` "Blacklist", `CB_FilterBlocked` "Blocked ({0})", `CB_Rotate` "Rotate", `CB_BeltInspect` "Line: {0} tiles, {1} · Items: {2}".
- [ ] **Step 5:** Commit `feat: one belt def, three motors, placeholder animation sets`.

### Task 5: Game — strip tiers and port buildings, belt owns port settings

**Files:** Delete the files listed under "Deleted" and `Debug/CB_UpgradeTests.cs`; `git mv Pusher Ports`; create `Ports/BeltPort.cs`, `Buildings/MotorTierExtension.cs`; modify `Buildings/Building_Belt.cs`, `Building_BeltMotor.cs`, `Map/MapComponent_Belts.cs`, `Placement/*.cs`, `ConveyorBeltsMod.cs`, `UI/PortGizmos.cs`, `Debug/CB_DebugActions.cs`, `Debug/CB_PlacementTests.cs`, `Ports/PullSources.cs`, `Ports/PushTargets.cs`.

**Interfaces — Produces:**
```csharp
public class BeltPort : IExposable {
    public PortMode Mode; public bool Auto = true; public bool Whitelist; public ThingFilter Filter;
    public BeltPort() ; public BeltPort(bool whitelist);        // sides: true, front: false
    public bool Allows(Thing t);                                // Filter.Allows(t) == Whitelist
    public bool AllowsEverything { get; }                       // !Whitelist && Filter.AllowedDefCount == 0
    public int CycleStart, CycleTicks, NextTry; public bool InputPending;   // runtime only, not saved
    public bool ArmBusy(int now); public void StartCycle(int now, int cycleTicks);
    public void CopyFrom(BeltPort other);                       // settings only; Auto = false
}
public partial class Building_Belt : Building, IPortTabOwner {
    public BeltPort Port(PortSide s);
    public Dir DirOf(PortSide s); public IntVec3 CellOf(PortSide s);
    public void SetDirection(Rot4 rot);      // Rotation + Sim.SetBelt + RefreshNeighbours; used by the designator and Rotate
}
// MapComponent_Belts
public Building_Belt BeltAt(IntVec3 c);                         // registry filled by SpawnSetup / DeSpawn
public IReadOnlyList<Building_Belt> AllBelts { get; }
public bool TryPutOnBeltCenter(IntVec3 belt, Rot4 fromSide, Thing t);   // like TryPutOnBelt, via Sim.TryInsertCenter
bool IBeltHost.MayLeaveFront(Cell c, long handle);             // BeltAt(c).Port(Front).Allows(Store.Get(handle)); true when either is missing
```
- `Building_BeltMotor.Tier` from `MotorTierExtension`; `RegisterMotor` passes it to `Sim.AddMotor`.
- `BeltGizmos.IsBeltDef(d)` = thingClass assignable to `Building_Belt`; all tier/replace/swap code (`TierDefs`, `ChangeTier`, `PlannedReplacement`, `RotatePlans`, `swappingOut`, `SwapOutOldBelts`, `DeconstructibleBy`) is removed; `Designator_BeltPath` is one concrete class on `CB_Belt` whose `TileAction` loses `Replace` and whose ghost is `Graphic_Single` on the icon.
- `PullSources.At` no longer returns the belt source (a belt on the source cell means "no source"); `PullSources.Describe` / `PushTargets.Describe` keep returning the `CB_Belt` label for a belt.
- `HeldItemsWealth` counts belt items only.
- `CB_DebugActions` keeps: seeds, dump, wealth report, temperature holds, deconstruct all, toggle motors, focus camera, float-menu and steel totals, perf layout (the void sink becomes a `HashSet<IntVec3> PerfVoidEnds` on the map component, consumed in Task 6), motor actions. Everything about input/output/pusher ports goes.
- Saved per belt: `ports` (three `BeltPort`, `Scribe_Deep`), null-safe on load.

- [ ] **Step 1:** Make the deletions and renames; fix every compile error with the interface above (ports do nothing yet).
- [ ] **Step 2:** `cd Source/ConveyorBelts && dotnet build -c Release` → 0 errors. `cd ../ConveyorBelts.Tests && dotnet test` → pass.
- [ ] **Step 3:** Headless smoke: `cd ../../../RimTestHarness/runner && node runner.js launch --mods=ludeon.rimworld,brrainz.harmony,<this mod's packageId from About.xml>,rimtestharness.harness`, then `node runner.js debug_action 'path=Conveyor Belts\Perf: build short-line layout'`, `node runner.js tick 300`, `node runner.js debug_action 'path=Conveyor Belts\Dump belt state'`, read the log for `[CB]` lines: belts and items present, no error-level lines. `node runner.js quit`.
- [ ] **Step 4:** Commit `refactor: remove belt tiers and port buildings; belts carry port settings`.

### Task 6: Game — ports move items

**Files:** Create `Ports/PortMachines.cs`, `Buildings/Building_Belt.Ports.cs`, `Patches/Patch_BuildingNeighbours.cs`; modify `Map/MapComponent_Belts.cs`, `Buildings/Building_Belt.cs`, `Debug/CB_DebugActions.cs`.

**Interfaces — Consumes:** Task 1-3 sim API, `PushTargets.Room/Give/Describe`, `PullSources.At/Describe`, `MapComponent_Belts.TakeFromBelt(cell, handle, count)`, `ReturnToBelt`, `TryPutOnBeltCenter`.

**Produces:**
```csharp
public static class PortMachines {          // building-only recognition (spec §4.1 "narrower")
    public static bool Takes(IntVec3 cell, Map map);   // a Building (not Frame, not belt) that is storage, fuel user, barrel, or IHaulDestination+IThingHolder
    public static bool Gives(IntVec3 cell, Map map);   // a Building (not Frame, not belt) that is storage, has a container, or has a product adapter
}
// Building_Belt (partial)
public bool FrontPortActive { get; }        // cached: no belt on the front cell and PortMachines.Takes(front)
public void RefreshNeighbours();            // auto sides via PortRules.AutoMode; FrontPortActive; PushSimFlags
public void SetMode(PortSide side, PortMode mode);     // player action: Auto = false
public void Notify_PortEdited(PortSide side);          // filter or whitelist changed: Auto = false (sides), PushSimFlags
public int OpenPortCount { get; }
public string Sees(PortSide side);          // label for the Config tab, null for nothing
internal void HandleGate(long handle); internal void HandleEnd(long handle); internal void TickInputs(int now);
// MapComponent_Belts
internal void SetHasInputs(Building_Belt b, bool any);   // membership of the per-tick input list
internal readonly HashSet<IntVec3> PerfVoidEnds;         // debug: an end item on these cells is destroyed
```
Behaviour (spec §3, §4.3, §4.4):
- `PushSimFlags`: `SetGate(any side Output || FrontPortActive)`, `SetFrontFiltered(!Front.AllowsEverything)`, `SetPortCount(OpenPortCount)`, `SetHasInputs`.
- Port pass in `MapComponentTick` right after `Sim.Tick()`: copy `GateWaiting` and `EndWaiting`, call `HandleGate` / `HandleEnd` on the belt of each; then `TickInputs` for every belt in the input list.
- `HandleGate`: build the three `ExitState`s (room via `PushTargets.Room` only for exits that are open and allow the thing), `PortRules.Decide`, then `ReleaseGate` / nothing / push. A push takes `min(count, room, stackLimit)` with `TakeFromBelt(cell, handle, n)`, `PushTargets.Give`, returns any leftover with `ReturnToBelt` (falling back to `TryPutOnBeltCenter`, then `PortGizmos.DropBuffer`), starts that port's cycle, and flips the side preference.
- `HandleEnd`: nothing if the front filter refuses the thing; with `FrontPortActive` push as above (waits while the arm is busy or the machine is full); otherwise place on the front cell: only if the cell is in bounds and walkable, `n = min(count, room on that cell)` where room = space in stacks it merges with + free item slots × stack limit, `ThingPlaceMode.Direct`. A cell in `PerfVoidEnds` destroys the item instead.
- `TickInputs` per Input side: if `InputPending` and the cycle is over → do the move (first `PullSources.At(sourceCell, map, side.Opposite, includeForbidden: true)` candidate the port allows; `n = min(Available, stackLimit, Sim.MaxStackAt)`; whole-batch products only if they fit; `Take`, `TryPutOnBeltCenter`, on refusal `PutBack` else `DropBuffer`). Else if idle and `now >= NextTry`: when the line runs, `CanInsertCenter` and such a candidate exists → `StartCycle`, `InputPending = true`; otherwise `NextTry = now + 30`. A belt on the source cell means no source.
- `Patch_BuildingNeighbours`: Harmony postfix on `Verse.Building.SpawnSetup` and prefix+postfix on `Verse.Building.DeSpawn` (prefix captures map and `OccupiedRect`); for every cell edge-adjacent to the rect that holds a belt, call `RefreshNeighbours()`. After a load, all belts refresh once on the first tick.

- [ ] **Step 1:** Add debug action `Test: build port scenarios` that builds, in god-mode style at the map centre (clearing the area as the perf action does), these rows, each a 6-tile east line with a powered basic motor, and logs each row's origin; and `Test: port scenario report` that logs per row every relevant stack (shelf contents, belt items, ground items) and each belt's port modes:
  - **A** shelf (75 steel) beside tile 1, left side set Input + filter steel; shelf in front of the head → expect all 75 steel end in the front shelf, in stacks moved 10 at a time.
  - **B** as A but the side port untouched → expect auto Output, nothing moves.
  - **C** sorter: seed steel and wood alternately at tile 0; shelf beside tile 3 with side Output whitelist wood and room for one stack only; open end → wood fills the shelf, then wood and all steel drop at the end.
  - **D** splitter: front filter of tile 3 = whitelist steel, right side Output blacklist-empty to a shelf → steel drops at the end, wood goes to the shelf; shelf full → wood waits at tile 3's centre and the line backs up.
  - **E** open end onto a cell that already holds a full steel stack → the item waits at the end; destroying the stack lets it drop.
  - **F** a hand-set Output port whose shelf is then destroyed (second action `Test: destroy scenario F shelf`) → mode stays Output, `Sees` null, items carry on.
  - **G** belt at an Input port destroyed while its cycle is pending (action `Test: destroy scenario G belt`) → no error, nothing lost.
  - **H** fuel user (wood-fired generator) beside a belt → auto Output; after allowing wood it is refuelled.
- [ ] **Step 2:** Implement the interface above.
- [ ] **Step 3:** Build; `dotnet test` passes.
- [ ] **Step 4:** Headless run: launch as in Task 5, `debug_action` the scenario builder, `tick 3000`, report; drive F and G; `tick 600`; report. Compare with the expectations above; the log has no error-level lines. Record the numbers for `docs/NOTES.md`.
- [ ] **Step 5:** Commit `feat: belt ports pull from and push into machines`.

### Task 7: Drawing

**Files:** Create `Map/BeltTextures.cs`; modify `Map/BeltRenderer.cs`, `Map/MapComponent_Belts.cs`, `Placement/Designator_BeltPath.cs` (ghost).

**Interfaces — Produces:**
```csharp
[StaticConstructorOnStartup] public static class BeltTextures {
    public static readonly Material[] TailEnd, TailMid, HeadEnd, HeadMid, Port;   // one material per frame, ShaderDatabase.Transparent
    public static Material[] LoadSet(string folder);   // "ConveyorBelts/Belt/Tail_End" → frames 0,1,2… until one is missing; at least one (BaseContent.BadMat) so indexing never fails
}
// MapComponent_Belts
public int BeltFrame(int tier, int frames);   // from a per-tier phase advanced once per drawn frame with BeltAnim.Advance(ticks since last draw)
```
`BeltRenderer.Draw(comp)`: for every belt in view and not fogged: tail quad (`Tail_Mid` if the cell behind holds a belt with the same direction, else `Tail_End`), head quad likewise in front, both `MeshPool.plane10` rotated `Rotation.AsAngle` about Y at the belt's altitude (head `+0.002`); frame = `BeltFrame(LineTier, n)` when the line runs, else 0. Then one port quad per open port (sides with `Mode != Disabled`, front when `FrontPortActive`) at `AltitudeLayer.ItemImportant`, angle = belt angle (front), −90° (left), +90° (right), frame = `BeltAnim.ArmFrame(now − CycleStart, CycleTicks, n)`. Then the items as today.

- [ ] **Step 1:** Implement.
- [ ] **Step 2:** Build. Windowed check: `node runner.js launch --windowed=1280x720 …`, build the port scenarios, `debug_action 'path=Conveyor Belts\Focus camera on belts'`, take screenshots at two ticks (`screenshot` command) and look at them: belts show rails and slats, mid/end halves join, slats differ between the two shots on running lines, ports sit on the correct sides on east-, north-, west- and south-heading belts (add a four-direction row to the scenario builder for this).
- [ ] **Step 3:** Perf: `Perf: build test layout`, `Perf: zoom camera to whole layout`, tick, `Perf: report`; draw avg should stay near the v1 budget (≤ 2 ms + items). If far above, switch tile drawing to iterate only cells in the view rect and record the numbers.
- [ ] **Step 4:** Commit `feat: animated belt and port drawing`.

### Task 8: Config tab

**Files:** Create `UI/Section_PortCompass.cs`; modify `UI/ITab_Port.cs` (label key `CB_TabConfig`), `UI/Section_ItemFilter.cs`, `UI/PortGizmos.cs`, `Placement/BeltGizmos.cs`, `Buildings/Building_Belt.cs`.

**Interfaces — Produces:**
```csharp
public struct BeltConfig { public BeltPort Front, Left, Right; }     // copies
// Building_Belt
public BeltConfig Config { get; set; }          // set: CopyFrom on all three, RefreshNeighbours
public PortSide SelectedSide { get; set; }      // UI state, not saved
public void RotateClockwise();                  // SetDirection(Rotation.Rotated(Clockwise))
public string FilterSummary(PortSide side);     // CB_FilterSummaryAll / None / N / AllBut
// Section_ItemFilter: optional mode header
public Section_ItemFilter(Func<ThingFilter> filter, Func<ThingFilter> fixedFilter,
    Func<string> title = null, Func<bool> whitelist = null, Action<bool> setWhitelist = null, Action edited = null);
```
- `Section_PortCompass(Building_Belt)`: the layout of spec §5 — Rotate button top right; Front block on top (sees-line, filter button); belt icon in the middle; Left and Right blocks (sees-line, mode button opening a `FloatMenu` of the three modes, filter button). The filter button of the selected side is drawn highlighted; clicking one sets `SelectedSide`.
- `Section_ItemFilter`: with the optional arguments, the header label is `title()`, two radio buttons `CB_Whitelist` / `CB_Blacklist` sit before All / None, the right pane header reads `CB_FilterBlocked` in blacklist mode, and `edited()` is called after every operation that bumps `edits` and after a mode switch. The belt passes the selected side's filter, `CB_FilterOf` with the side's name, and `Notify_PortEdited(SelectedSide)`.
- Belt gizmos: Select line, `CB_Config` (opens the tab), Copy / Paste via `PortGizmos.CopyPaste<BeltConfig>`.

- [ ] **Step 1:** Implement; add debug actions `Test: config ops on first belt` (sets left Output through `SetMode`, edits its filter through the section's `SetItem`, switches to blacklist, logs `Mode/Auto/Whitelist/FilterSummary` after each step, then `RotateClockwise` and logs rotation, item count on the cell and the modes again) and `Select first belt and open Config tab`.
- [ ] **Step 2:** Build; headless: run the ops action, expect in order `Output auto=False`, `Filter: 1 items`, `Filter: all but 1`, rotation changed, same item count, same modes.
- [ ] **Step 3:** Windowed: open the tab action, screenshot; the compass and the filter editor are laid out without overlap at 1280×720.
- [ ] **Step 4:** Commit `feat: belt Config tab with per-direction ports and filters`.

### Task 9: Motor upgrade

**Files:** Create `Placement/MotorGizmos.cs`; modify `Buildings/Building_BeltMotor.cs`, `Debug/CB_DebugActions.cs`.

**Interfaces — Produces:** `MotorGizmos.For(Building_BeltMotor)` yields `CB_Upgrade` / `CB_Downgrade` commands, one per other motor def, icon = that def's `uiIcon`; `MotorGizmos.ChangeTier(Building_BeltMotor m, ThingDef def) → bool`: god mode destroys the motor and spawns `def` at the same cell and rotation; otherwise places a blueprint of `def` there if `GenConstruct.CanPlaceBlueprintAt` accepts it (the shared `replaceTags` make it a replacement).

- [ ] **Step 1:** Debug action `Test: upgrade first motor to express` (god mode on, calls `ChangeTier`, logs the motor def and `MaxStackAt` of the faced belt) and `Test: plan upgrade of first motor` (god mode off, logs whether a blueprint of the express motor is on the cell).
- [ ] **Step 2:** Implement; build.
- [ ] **Step 3:** Headless: on a seeded line, run the first action → log shows `CB_BeltMotor_Express`, stack 75, and after 60 ticks items advanced 6 tiles/s; run the second on another motor → blueprint present.
- [ ] **Step 4:** Commit `feat: upgrade and downgrade motors`.

### Task 10: Whole-flow verification and docs

**Files:** Modify `docs/NOTES.md`, `README.md` (unchanged unless wrong), `PLAN.md` (pointer line to the v2 spec), spec status line.

- [ ] **Step 1:** Headless regression run: port scenarios A-H again; save mid-flow (`save` command), load, `Dump belt state` → same items on the same cells, `restored n/n`, items keep moving; `Test: wealth report` before/after load equal; motor standby takeover (two motors, power one off); `Perf: report` for both layouts.
- [ ] **Step 2:** Rewrite `docs/NOTES.md` "What it does", "Buildings", "Verification", "Known limits" and "Manual checks still needed" for v2 with the measured numbers; set the spec's status to implemented.
- [ ] **Step 3:** `dotnet test`, final build, commit `docs: v2 notes and verification`.
