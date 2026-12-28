# Machine Roles, Default Ports, Tail Port (v2.1) Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Buildings get a role (producer / consumer / both / storage) from XML rules; belts open the right kind and number of ports per building by default; the tail becomes a static input port behind producers and storage; input, output and tail ports draw from separate sets.

**Architecture:** Rule matching and the default-port maths are pure functions in `Sim/` (unit-tested). `MachineRoleDef` + `MachineRoles` resolve a building's rule per ThingDef and combine it with v2's ability checks (`PortMachines.Takes/Gives`). `Building_Belt.RefreshNeighbours` computes each auto side from its run along the building. The tail is a fourth `BeltPort` (`PortSide.Back`) ticked with the inputs.

**Tech Stack:** as v2 (C# net10.0, RimWorld 1.7, Harmony, xunit, RimTestHarness).

**Spec:** `docs/superpowers/specs/2026-12-28-machine-roles-design.md`

## Global Constraints
- `Sim/` stays free of game references; nothing inside `BeltSim.Tick()` changes the sim.
- Role defaults: Consumer 1 output / 0 inputs; Producer 0 / 1; Both 1 / 1; Storage 1 / 0; None 0 / 0. `-1` in a rule means "the role's default".
- Rule order: def-name match > comp match > class match; then higher `priority`; then earlier rule.
- Workbenches: role Both, `autoOutputs` 0, `autoInputs` 0.
- A port opens by itself only where `PortMachines.Takes` / `Gives` say the mod can move items.
- Auto filter: facing a pure Producer or Consumer = empty blacklist (everything); facing Storage or Both = empty whitelist (nothing). Only while the port is still auto.
- Texture folders: `Port/Output/0..7`, `Port/Input/0..7`, `Port/Tail/0`. 256×256, north-authored.
- Saved belts from v2 load: a missing back port becomes a fresh one.

## Review Focus
1. A run changes length (a belt added or removed at either end of a row beside a building): every tile of the run re-decides, so there is never a second output or a missing input. (Test: Task 2 scenario N, add/remove a tile.)
2. The player has set one tile of a run by hand: the other tiles' auto choice ignores it and never overwrites it. (Test: Task 2 scenario N, hand-set then refresh.)
3. A v2 save (no back port, sides auto-opened on every touching tile) loads without errors and re-decides auto sides. (Test: Task 5 save/load.)
4. A rule names a def or class that does not exist (the other mod is absent): ignored silently, no error at startup. (Test: Task 1 `Pick_IgnoresUnknownNames`; Task 2 startup log.)
5. The tail port's machine goes away or a belt is placed behind the tail: the port closes, its filter is kept, nothing is pulled. (Test: Task 3 scenario K destroy.)

---

### Task 1: Sim — roles, rule matching, default-port maths
**Files:** Create `Sim/MachineRole.cs`; modify `Sim/PortTypes.cs`, `Sim/PortRules.cs`; Test `ConveyorBelts.Tests/MachineRoleTests.cs`.

**Produces:**
```csharp
public enum MachineRole : byte { None, Producer, Consumer, Both, Storage }
public sealed record MachineRule(string[] DefNames, string[] Classes, string[] Comps, MachineRole Role, int Outputs = -1, int Inputs = -1, int Priority = 0);
public readonly record struct RoleInfo(MachineRole Role, int Outputs, int Inputs);     // counts resolved (never -1)
public static class MachineRules {
    public static RoleInfo Defaults(MachineRole role);
    // classNames: the building's class, its base classes and interfaces (full names); compNames likewise for its comps.
    public static RoleInfo Pick(IReadOnlyList<MachineRule> rules, string defName, ICollection<string> classNames, ICollection<string> compNames);
    // What the rule's role amounts to given what the mod can move.
    public static RoleInfo Effective(RoleInfo rule, bool hasRule, bool takes, bool gives);
}
// PortTypes.cs
public enum PortSide : byte { Front = 0, Left = 1, Right = 2, Back = 3 }      // Back.ToDir(d) = d.Opposite()
// PortRules.cs
public static PortMode AutoSideMode(RoleInfo info, int index, int count);     // index 0 = most upstream tile of the run
public static bool AutoAllowsAll(MachineRole role);                           // Producer or Consumer
```
`Effective`: Consumer needs takes; Producer needs gives; Both degrades to the one ability it has (with that role's default counts unless the rule set them); Storage needs takes or gives; no rule: takes&gives → Both, takes → Consumer, gives → Producer. A side that cannot do its job gets 0 for that count. `AutoSideMode`: outputs on indices `< Outputs`, inputs on indices `>= count - Inputs`, output wins overlaps, else Disabled.

- [ ] **Step 1: failing tests**
```csharp
static readonly MachineRule[] Rules = {
    new(null, new[] { "Game.Building_Turret" }, null, MachineRole.Consumer),
    new(null, new[] { "Game.Building_WorkTable" }, null, MachineRole.Both, 0, 0),
    new(null, null, new[] { "Game.CompRefuelable" }, MachineRole.Consumer),
    new(new[] { "Mod_Drill" }, null, null, MachineRole.Producer, 0, 2),
    new(null, new[] { "Game.Building_Turret" }, null, MachineRole.None, Priority: 5),
};
[Fact] public void Pick_DefNameBeatsCompBeatsClass() {
    Assert.Equal(new RoleInfo(MachineRole.Producer, 0, 2), MachineRules.Pick(Rules, "Mod_Drill", new[] { "Game.Building_WorkTable" }, new[] { "Game.CompRefuelable" }));
    Assert.Equal(new RoleInfo(MachineRole.Consumer, 1, 0), MachineRules.Pick(Rules, "Stove", new[] { "Game.Building_WorkTable" }, new[] { "Game.CompRefuelable" }));
    Assert.Equal(new RoleInfo(MachineRole.Both, 0, 0), MachineRules.Pick(Rules, "Bench", new[] { "Game.Building_WorkTable", "Game.Building" }, new string[0]));
}
[Fact] public void Pick_HigherPriorityWinsWithinAKind() =>
    Assert.Equal(MachineRole.None, MachineRules.Pick(Rules, "Turret", new[] { "Game.Building_Turret" }, new string[0]).Role);
[Fact] public void Pick_IgnoresUnknownNames_AndReturnsNoneWithoutAMatch() =>
    Assert.Equal(default, MachineRules.Pick(Rules, "Wall", new[] { "Game.Building" }, new[] { "Other.Comp" }));
[Fact] public void Defaults_PerRole() {
    Assert.Equal(new RoleInfo(MachineRole.Consumer, 1, 0), MachineRules.Defaults(MachineRole.Consumer));
    Assert.Equal(new RoleInfo(MachineRole.Producer, 0, 1), MachineRules.Defaults(MachineRole.Producer));
    Assert.Equal(new RoleInfo(MachineRole.Both, 1, 1), MachineRules.Defaults(MachineRole.Both));
    Assert.Equal(new RoleInfo(MachineRole.Storage, 1, 0), MachineRules.Defaults(MachineRole.Storage));
}
[Fact] public void Effective_NeedsTheAbility() {
    var both = MachineRules.Defaults(MachineRole.Both);
    Assert.Equal(both, MachineRules.Effective(both, true, true, true));
    Assert.Equal(new RoleInfo(MachineRole.Consumer, 1, 0), MachineRules.Effective(both, true, true, false));
    Assert.Equal(new RoleInfo(MachineRole.Producer, 0, 1), MachineRules.Effective(both, true, false, true));
    Assert.Equal(default, MachineRules.Effective(MachineRules.Defaults(MachineRole.Consumer), true, false, true));
    Assert.Equal(default, MachineRules.Effective(new RoleInfo(MachineRole.Both, 0, 0), true, false, false));
    Assert.Equal(new RoleInfo(MachineRole.Both, 0, 0), MachineRules.Effective(new RoleInfo(MachineRole.Both, 0, 0), true, true, true));   // bench-like rule keeps its zero counts
    Assert.Equal(new RoleInfo(MachineRole.Consumer, 1, 0), MachineRules.Effective(default, false, true, false));    // no rule: by ability
    Assert.Equal(new RoleInfo(MachineRole.Both, 1, 1), MachineRules.Effective(default, false, true, true));
    Assert.Equal(new RoleInfo(MachineRole.Storage, 1, 0), MachineRules.Effective(MachineRules.Defaults(MachineRole.Storage), true, true, true));
}
[Theory]
[InlineData(MachineRole.Consumer, 0, 4, PortMode.Output)] [InlineData(MachineRole.Consumer, 1, 4, PortMode.Disabled)]
[InlineData(MachineRole.Producer, 3, 4, PortMode.Input)]  [InlineData(MachineRole.Producer, 0, 4, PortMode.Disabled)]
[InlineData(MachineRole.Both, 0, 4, PortMode.Output)]     [InlineData(MachineRole.Both, 3, 4, PortMode.Input)]
[InlineData(MachineRole.Both, 1, 4, PortMode.Disabled)]   [InlineData(MachineRole.Both, 0, 1, PortMode.Output)]
[InlineData(MachineRole.Storage, 0, 2, PortMode.Output)]  [InlineData(MachineRole.Storage, 1, 2, PortMode.Disabled)]
[InlineData(MachineRole.Producer, 0, 1, PortMode.Input)]  [InlineData(MachineRole.None, 0, 1, PortMode.Disabled)]
public void AutoSideMode_ByRoleAndPlace(MachineRole role, int index, int count, PortMode want)
    => Assert.Equal(want, PortRules.AutoSideMode(MachineRules.Defaults(role), index, count));
[Fact] public void AutoSideMode_CustomCounts() {
    var two = new RoleInfo(MachineRole.Both, 2, 2);
    Assert.Equal(new[] { PortMode.Output, PortMode.Output, PortMode.Disabled, PortMode.Input, PortMode.Input },
        Enumerable.Range(0, 5).Select(i => PortRules.AutoSideMode(two, i, 5)).ToArray());
    Assert.Equal(new[] { PortMode.Output, PortMode.Output, PortMode.Input }, Enumerable.Range(0, 3).Select(i => PortRules.AutoSideMode(two, i, 3)).ToArray());
}
[Fact] public void AutoAllowsAll_OnlyForPureRoles() {
    Assert.True(PortRules.AutoAllowsAll(MachineRole.Producer)); Assert.True(PortRules.AutoAllowsAll(MachineRole.Consumer));
    Assert.False(PortRules.AutoAllowsAll(MachineRole.Both)); Assert.False(PortRules.AutoAllowsAll(MachineRole.Storage));
}
[Fact] public void BackSide() => Assert.Equal(Dir.West, PortSide.Back.ToDir(Dir.East));
```
- [ ] **Step 2-4:** `dotnet test` fails → implement → passes. The old `PortRules.AutoMode(takes, gives)` and its test are removed.
- [ ] **Step 5:** Commit `feat(sim): machine roles, rule matching, default ports per run`.

### Task 2: Role defs and default ports per building
**Files:** Create `Ports/MachineRoleDef.cs`, `Ports/MachineRoles.cs`, `Defs/MachineRoleDefs/CB_MachineRoles.xml`; modify `Buildings/Building_Belt.cs`, `Building_Belt.Ports.cs`, `Ports/PortMachines.cs`, `Debug/CB_PortScenarios.cs`.

**Produces:**
```csharp
public class MachineRoleDef : Def { public List<string> defNames, thingClasses, compClasses; public MachineRole role; public int autoOutputs = -1, autoInputs = -1, priority; }
public static class MachineRoles {
    public static RoleInfo RuleFor(ThingDef def, out bool hasRule);                    // cached per def
    public static RoleInfo At(IntVec3 cell, Map map, out Thing machine);               // Effective(...) of the first building there with takes/gives; default + null when none
}
```
- Built-in rules as in spec §1 (class and comp names as full type names of this game build; verify each resolves at startup and log the ones that do not at dev-mode level only).
- `RefreshNeighbours`: per auto side, `info = MachineRoles.At(sideCell)`; the run = consecutive belts of the same rotation, walking down- and upstream, whose same side faces the same `machine`; `Mode = PortRules.AutoSideMode(info, index, count)`; while auto, `Whitelist = !PortRules.AutoAllowsAll(info.Role)`.
- A belt that is spawned, removed or turned refreshes the belts of its row up to 16 tiles each way (same rotation, contiguous), as well as its four neighbours, so runs re-decide.
- Debug: `Test: log machine roles` (rule and effective role for Shelf, ShelfSmall, TorchLamp, WoodFiredGenerator, Turret_MiniTurret, Turret_Mortar, TableMachining, FueledStove, FermentingBarrel, Grave, TransportPod, DeepDrill; rule count). Scenario rows: **N** a 6-tile line with a 2-cell `Shelf` along tiles 1-2 on the left and a `WoodFiredGenerator` (2×2) along tiles 3-4 on the right; actions `Test: scenario N remove tile 1` / `Test: scenario N set tile 2 left to Input`.

- [ ] **Step 1:** Implement (the pure parts are already tested in Task 1).
- [ ] **Step 2:** Build; headless: `Test: log machine roles` shows the spec table's roles; row N: tile 1 left = Output(auto) and tile 2 left = Disabled(auto); tile 3 right = Output(auto) with "bl0" (allows everything) and tile 4 right = Disabled(auto); after removing tile 1, tile 2 left becomes Output(auto); after hand-setting, a refresh keeps it. Existing rows A-J unchanged except H: the torch port now allows everything, so the torch is refuelled without touching the filter. 0 errors.
- [ ] **Step 3:** Commit `feat: machine roles from XML rules; default ports per building`.

### Task 3: Tail port
**Files:** Modify `Ports/BeltPort.cs` (nothing new expected), `Buildings/Building_Belt.cs`, `Building_Belt.Ports.cs`, `UI/Section_PortCompass.cs`, `Languages/English/Keyed/CB_Keys.xml`, `Debug/CB_PortScenarios.cs`.

**Produces:** `Port(PortSide.Back)`; `public bool TailPortActive { get; }` (cached in `RefreshNeighbours`: no belt on the back cell, `MachineRoles.At(back)` is Producer, Storage or Both, and `PortMachines.Gives(back)`); `BeltConfig.Back`; saved as `portBack`; `OpenPortCount` includes it; the belt is in the input list while it is active.
- Tail tick: when `now >= NextTry`, the line runs and `Sim.CanInsert(cell, backDir)`: first `PullSources.At(backCell, map, beltDir, includeForbidden: true)` candidate the back port allows, `min(Available, stackLimit, MaxStackAt)` (whole batches only if they fit), `Take`, `TryPutOnBelt(Position, Rotation.Opposite, part)`, on refusal `PutBack` / `DropBuffer`. Retry via `PortRules.NextInputTry` (Blocked when the entry is not free, Idle otherwise).
- While auto: `Whitelist = !AutoAllowsAll(role)`; editing the filter ends auto.
- Config tab: a "Back" block (`CB_PortBack`) centred under the belt picture with the sees-line and filter button, drawn and counted in `Height` only while `TailPortActive`.
- Scenario rows: **K** shelf (30 steel) behind a 4-tile line (expect: nothing moves; after `Test: scenario K allow steel` all 30 arrive at the open end); **L** a `TransportPod` holding 20 steel behind a 4-tile line (expect: flows at once); action `Test: scenario K destroy shelf` (expect: `TailPortActive` false, filter kept).

- [ ] **Step 1:** Implement. **Step 2:** Build; headless checks as above; 0 errors. **Step 3:** Commit `feat: tail port behind producers and storage`.

### Task 4: Port texture sets
**Files:** Modify `tools/make_textures.py`, `Map/BeltTextures.cs`, `Map/BeltRenderer.cs`, `Debug/CB_PortScenarios.cs`; `git mv Textures/ConveyorBelts/Port/*.png` into `Port/Output/`.

**Produces:** `BeltTextures.PortOutput`, `PortInput`, `PortTail` (`LoadSet`); `TilePlan.TailPort`; the renderer draws inputs from `PortInput`, outputs and the front port from `PortOutput`, the tail port as `PortTail[0]` with the belt's own rotation. Placeholders: output orange (as now), input blue, tail = a blue plate on the bottom edge, no arm.
- [ ] **Step 1:** Implement; run the generator; check `Port/Input/7.png`, `Port/Output/7.png`, `Port/Tail/0.png` are 256×256 and `Port/0.png` is gone. **Step 2:** Build; headless `Test: log draw plan` names the set per port (`in`, `out`, `tail`). **Step 3:** Commit `feat: separate input, output and tail port sets`.

### Task 5: Verification and docs
- [ ] **Step 1:** Headless: all scenario rows, save/load (dump identical before and after), totals, `Perf: report` on the 2,000-tile layout.
- [ ] **Step 2:** Update `docs/NOTES.md` (roles table, XML example, tail port, texture folders, results, what was not seen on screen); spec status → implemented. Commit `docs: v2.1 notes`.
