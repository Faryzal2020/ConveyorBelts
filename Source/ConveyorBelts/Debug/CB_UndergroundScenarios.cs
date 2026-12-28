using System.Collections.Generic;
using System.Linq;
using System.Text;
using ConveyorBelts.Sim;
using LudeonTK;
using RimWorld;
using Verse;

namespace ConveyorBelts
{
    /// <summary>
    /// Test-only debug actions for underground belts: two example rows with a tunnel, built on a cleared area, and a
    /// report that logs where every stack is. Driven headless through RimTestHarness. Every line starts "[CB] UG".
    /// </summary>
    public static class CB_UndergroundScenarios
    {
        const string Cat = "Conveyor Belts";

        internal sealed class Example
        {
            public string Label;
            public IntVec3 Start;        // first belt tile of the row (it heads east)
            public IntVec3 Entrance, Exit;
            public IntVec3 MotorCell;
            public CellRect Area;
        }

        // Never saved: the examples of the last build, per game session.
        internal static readonly List<Example> examples = new List<Example>();
        internal static Map exMap;

        /// <summary>The current map. After a load the map object is new but the examples are where they were: follow it.</summary>
        internal static Map CurMap()
        {
            var map = Verse.Find.CurrentMap;
            if (exMap != null && exMap != map && examples.Count > 0 && Verse.Find.Maps.IndexOf(exMap) < 0) exMap = map;
            return map;
        }

        /// <summary>A W×H area on passable, unfogged terrain with nothing of the player's on it, cleared and unroofed.</summary>
        internal static IntVec3 ClearedArea(Map map, int W, int H)
        {
            IntVec3 o = IntVec3.Invalid;
            for (int r = 0; r < 110 && !o.IsValid; r++)
                foreach (var c in GenRadial.RadialCellsAround(map.Center, r, true))
                {
                    var rect = new CellRect(c.x, c.z, W, H);
                    if (rect.InBounds(map) && rect.Cells.All(x => x.GetTerrain(map).passability != Traversability.Impassable && !x.Fogged(map)
                                                                   && !x.GetThingList(map).Any(t => t.Faction == Faction.OfPlayer || !t.def.destroyable)))
                    { o = c; break; }
                }
            if (!o.IsValid) { Log.Warning($"[CB] UG no {W}x{H} area on passable terrain"); return o; }
            foreach (var x in new CellRect(o.x, o.z, W, H))
            {
                foreach (var t in x.GetThingList(map).Where(t => !(t is Pawn) && t.def.destroyable).ToList()) t.Destroy();
                if (!x.GetTerrain(map).affordances.Contains(TerrainAffordanceDefOf.Light)) map.terrainGrid.SetTerrain(x, TerrainDefOf.Soil);
                map.roofGrid.SetRoof(x, null);
            }
            return o;
        }

        internal static Building_UndergroundPort Port(Map map, TunnelEnd end, IntVec3 c, Rot4 rot)
        {
            var def = end == TunnelEnd.Entrance ? UndergroundRules.EntranceDef : UndergroundRules.ExitDef;
            var t = ThingMaker.MakeThing(def, GenStuff.DefaultStuffFor(def));
            t.SetFactionDirect(Faction.OfPlayer);
            return (Building_UndergroundPort)GenSpawn.Spawn(t, c, map, rot);
        }

        static void Belts(Map map, IntVec3 start, int len, Rot4 rot)
        {
            for (int i = 0; i < len; i++) BeltGizmos.SpawnBelt(BeltGizmos.BeltDef, start + rot.FacingCell * i, rot, map, null);
        }

        static Building_UndergroundPort PortAt(IntVec3 c) => exMap == null ? null : MapComponent_Belts.For(exMap)?.BeltAt(c) as Building_UndergroundPort;

        static Example Ex(string label) => CurMap() == exMap ? examples.FirstOrDefault(e => e.Label == label) : null;

        static void Drafted(Map map)
        {
            foreach (var pawn in map.mapPawns.FreeColonistsSpawned)
                if (pawn.drafter != null) pawn.drafter.Drafted = true;   // keep haulers away from the rows
        }

        static IntVec3 origin = IntVec3.Invalid;

        static bool EnsureArea(Map map)
        {
            if (exMap == map && origin.IsValid) return true;
            origin = ClearedArea(map, 30, 22);
            if (!origin.IsValid) return false;
            examples.Clear();
            exMap = map;
            Drafted(map);
            return true;
        }

        /// <summary>The design's example: A (5 tiles, motor), entrance, 8 buried under a wall and a crossing row, exit, B (5 tiles).</summary>
        [DebugAction(Cat, "UG: build A-tunnel-B", allowedGameStates = AllowedGameStates.PlayingOnMap)]
        static void BuildA()
        {
            var map = CurMap();
            if (!EnsureArea(map)) return;
            examples.RemoveAll(e => e.Label == "A");
            var s = new IntVec3(origin.x + 4, 0, origin.z + 4);
            CB_PortScenarios.Line(map, s, 5);                                   // powered basic motor behind the first tile
            var entrance = Port(map, TunnelEnd.Entrance, s + new IntVec3(5, 0, 0), Rot4.East);
            var exit = Port(map, TunnelEnd.Exit, s + new IntVec3(14, 0, 0), Rot4.East);
            Belts(map, s + new IntVec3(15, 0, 0), 5, Rot4.East);
            for (int dz = -2; dz <= 2; dz++) CB_PortScenarios.Building(map, "Wall", s + new IntVec3(9, 0, dz), Rot4.North);   // over buried tile 4
            Belts(map, s + new IntVec3(11, 0, -1), 3, Rot4.North);              // a row crossing over buried tile 6
            examples.Add(new Example
            {
                Label = "A", Start = s, Entrance = entrance.Position, Exit = exit.Position, MotorCell = s + IntVec3.West,
                Area = new CellRect(s.x - 2, s.z - 3, 25, 7),
            });
            Log.Message($"[CB] UG built A at {s}: entrance {entrance.Position}, exit {exit.Position}");
        }

        /// <summary>A second example, exit spawned first, 3 buried, the motor on the far side, a shelf in front of B's head.</summary>
        [DebugAction(Cat, "UG: build B-first pair", allowedGameStates = AllowedGameStates.PlayingOnMap)]
        static void BuildB()
        {
            var map = CurMap();
            if (!EnsureArea(map)) return;
            examples.RemoveAll(e => e.Label == "B");
            var s = new IntVec3(origin.x + 4, 0, origin.z + 12);
            Belts(map, s, 3, Rot4.East);
            var exit = Port(map, TunnelEnd.Exit, s + new IntVec3(7, 0, 0), Rot4.East);
            var entrance = Port(map, TunnelEnd.Entrance, s + new IntVec3(3, 0, 0), Rot4.East);
            Belts(map, s + new IntVec3(8, 0, 0), 4, Rot4.East);
            CB_PortScenarios.Shelf(map, s + new IntVec3(12, 0, 0));
            var motorCell = s + new IntVec3(9, 0, -1);
            CB_PortScenarios.ForcePower(CB_PortScenarios.Building(map, "CB_BeltMotor", motorCell, Rot4.North), true);
            examples.Add(new Example
            {
                Label = "B", Start = s, Entrance = entrance.Position, Exit = exit.Position, MotorCell = motorCell,
                Area = new CellRect(s.x - 2, s.z - 3, 18, 7),
            });
            Log.Message($"[CB] UG built B at {s}: entrance {entrance.Position}, exit {exit.Position}");
        }

        /// <summary>Puts a stack on a belt tile at a given progress (the tile must exist). Returns false if refused.</summary>
        internal static bool SeedAt(MapComponent_Belts comp, IntVec3 cell, float progress, ThingDef def, int count)
        {
            var t = ThingMaker.MakeThing(def);
            t.stackCount = count;
            long h = comp.Store.Add(t);
            if (h >= 0 && comp.Sim.RestoreItem(cell.ToCell(), new BeltItem { Handle = h, Count = count, Progress = progress, EnteredFrom = Dir.West }))
                return true;
            if (h >= 0) comp.Store.Take(h);
            t.Destroy();
            return false;
        }

        [DebugAction(Cat, "UG: seed 30 steel", allowedGameStates = AllowedGameStates.PlayingOnMap)]
        static void Seed()
        {
            var map = CurMap();
            if (exMap != map) { Log.Warning("[CB] UG no examples on this map"); return; }
            var comp = MapComponent_Belts.For(map);
            foreach (var e in examples)
            {
                // Three stacks of 10 at the start of the row: two tiles, half a tile apart.
                bool ok = SeedAt(comp, e.Start + IntVec3.East, 0.5f, ThingDefOf.Steel, 10)
                          & SeedAt(comp, e.Start, 0.5f, ThingDefOf.Steel, 10)
                          & SeedAt(comp, e.Start, 0f, ThingDefOf.Steel, 10);
                Log.Message($"[CB] UG seed {e.Label}: 3 x Steel x10 {(ok ? "ok" : "REFUSED")}");
            }
        }

        [DebugAction(Cat, "UG: report", allowedGameStates = AllowedGameStates.PlayingOnMap)]
        static void Report()
        {
            var map = CurMap();
            if (exMap != map || examples.Count == 0) { Log.Warning("[CB] UG no examples on this map"); return; }
            var comp = MapComponent_Belts.For(map);
            var sim = comp.Sim;
            Log.Message($"[CB] UG report, tick {Verse.Find.TickManager.TicksGame}");
            foreach (var e in examples)
            {
                var entrance = PortAt(e.Entrance);
                var exit = PortAt(e.Exit);
                int line = sim.LineIdAt(e.Start.ToCell());
                var motor = e.MotorCell.GetFirstThing<Building_BeltMotor>(map);
                Log.Message($"[CB] UG {e.Label}: entrance={(entrance != null ? "built" : "none")} exit={(exit != null ? "built" : "none")} "
                    + $"linked={(entrance?.Linked ?? false) && (exit?.Linked ?? false)} buried={entrance?.Buried ?? 0} "
                    + $"tiles={sim.LineTiles(line)} sameRow={sim.LineIdAt(e.Start.ToCell()) == sim.LineIdAt((e.Exit + IntVec3.East).ToCell())} "
                    + $"running={sim.IsLineRunning(line)} motor: {motor?.GetInspectString().Replace("\n", " | ") ?? "none"}");
                var items = new List<string>();
                int beltSteel = 0, looseSteel = 0;
                foreach (var cell in e.Area)
                {
                    if (!cell.InBounds(map)) continue;
                    bool storage = cell.GetSlotGroup(map)?.parent is Thing;
                    foreach (var t in cell.GetThingList(map))
                        if (t.def.category == ThingCategory.Item)
                        {
                            items.Add($"{t.def.defName} x{t.stackCount} {(storage ? "shelf" : "ground")}@({cell.x - e.Start.x},{cell.z - e.Start.z})");
                            if (t.def == ThingDefOf.Steel) looseSteel += t.stackCount;
                        }
                    foreach (var it in sim.ItemsAt(cell.ToCell()))
                    {
                        var t = comp.Store.Get(it.Handle);
                        items.Add($"{t?.def.defName ?? "MISSING"} x{it.Count} tile{cell.x - e.Start.x} p={it.Progress:0.00}{(sim.IsVisible(cell.ToCell(), it) ? "" : " buried")}");
                        if (t?.def == ThingDefOf.Steel) beltSteel += it.Count;
                    }
                }
                Log.Message($"[CB] UG {e.Label} items: {(items.Count == 0 ? "nothing" : string.Join(", ", items))}");
                Log.Message($"[CB] UG {e.Label} steel: belts={beltSteel} loose={looseSteel} total={beltSteel + looseSteel}");
                foreach (var p in new[] { entrance, exit })
                    if (p != null) Log.Message($"[CB] UG {e.Label} {p.End}: {p.GetInspectString().Replace("\n", " | ")}");
                var first = (comp.BeltAt(e.Start) as Building_Belt)?.GetInspectString().Replace("\n", " | ");
                var pawn = map.mapPawns.FreeColonistsSpawned.FirstOrDefault();
                int options = pawn == null ? -1 : FloatMenuOptionProvider_TakeFromBelt.BuildOptions(pawn, map, e.Entrance).Count();
                Log.Message($"[CB] UG {e.Label} first tile: {first}; pick-up options at the entrance: {options}");
            }
        }

        [DebugAction(Cat, "UG: toggle motor power", allowedGameStates = AllowedGameStates.PlayingOnMap)]
        static void TogglePower()
        {
            var e = Ex("A");
            var motor = e?.MotorCell.GetFirstThing<Building_BeltMotor>(exMap);
            var pw = motor?.TryGetComp<CompPowerTrader>();
            if (pw == null) { Log.Warning("[CB] UG no motor on example A"); return; }
            pw.PowerOn = !pw.PowerOn;
            Log.Message($"[CB] UG motor power A: {(pw.PowerOn ? "on" : "off")}");
        }

        static void Remove(bool exitEnd, DestroyMode mode)
        {
            var e = Ex("A");
            var port = e == null ? null : PortAt(exitEnd ? e.Exit : e.Entrance);
            if (port == null) { Log.Warning("[CB] UG example A has no such port"); return; }
            if (mode == DestroyMode.KillFinalize) port.Kill(); else port.Destroy(mode);
            Log.Message($"[CB] UG {(mode == DestroyMode.KillFinalize ? "killed" : "deconstructed")} A's {(exitEnd ? "exit" : "entrance")}: "
                + $"entrance {(PortAt(e.Entrance) != null ? "still there" : "gone")}, exit {(PortAt(e.Exit) != null ? "still there" : "gone")}");
        }

        [DebugAction(Cat, "UG: deconstruct exit", allowedGameStates = AllowedGameStates.PlayingOnMap)]
        static void DeconstructExit() => Remove(true, DestroyMode.Deconstruct);

        [DebugAction(Cat, "UG: deconstruct entrance", allowedGameStates = AllowedGameStates.PlayingOnMap)]
        static void DeconstructEntrance() => Remove(false, DestroyMode.Deconstruct);

        [DebugAction(Cat, "UG: kill entrance", allowedGameStates = AllowedGameStates.PlayingOnMap)]
        static void KillEntrance() => Remove(false, DestroyMode.KillFinalize);

        /// <summary>Puts example A's two ports back (after a removal test), entrance first.</summary>
        [DebugAction(Cat, "UG: rebuild A ports", allowedGameStates = AllowedGameStates.PlayingOnMap)]
        static void RebuildPorts()
        {
            var e = Ex("A");
            if (e == null) { Log.Warning("[CB] UG no example A"); return; }
            foreach (var c in e.Area)
                foreach (var t in c.GetThingList(exMap).Where(t => t.def.category == ThingCategory.Item).ToList()) t.Destroy();
            if (PortAt(e.Entrance) == null) Port(exMap, TunnelEnd.Entrance, e.Entrance, Rot4.East);
            if (PortAt(e.Exit) == null) Port(exMap, TunnelEnd.Exit, e.Exit, Rot4.East);
            Log.Message($"[CB] UG rebuilt A's ports: linked={PortAt(e.Entrance)?.Linked}");
        }

        /// <summary>One pair with 2 buried tiles heading each way, on its own cleared patch.</summary>
        [DebugAction(Cat, "UG: build four directions", allowedGameStates = AllowedGameStates.PlayingOnMap)]
        static void BuildFour()
        {
            var map = CurMap();
            var o = ClearedArea(map, 14, 9);
            if (!o.IsValid) return;
            Port(map, TunnelEnd.Entrance, o + new IntVec3(2, 0, 2), Rot4.East); Port(map, TunnelEnd.Exit, o + new IntVec3(5, 0, 2), Rot4.East);
            Port(map, TunnelEnd.Entrance, o + new IntVec3(5, 0, 4), Rot4.West); Port(map, TunnelEnd.Exit, o + new IntVec3(2, 0, 4), Rot4.West);
            Port(map, TunnelEnd.Entrance, o + new IntVec3(8, 0, 2), Rot4.North); Port(map, TunnelEnd.Exit, o + new IntVec3(8, 0, 5), Rot4.North);
            Port(map, TunnelEnd.Entrance, o + new IntVec3(10, 0, 5), Rot4.South); Port(map, TunnelEnd.Exit, o + new IntVec3(10, 0, 2), Rot4.South);
            Log.Message($"[CB] UG built four directions at {o}");
        }

        /// <summary>What the renderer draws for every underground port on the map, and how many belt items it would skip.</summary>
        [DebugAction(Cat, "UG: log draw plan", allowedGameStates = AllowedGameStates.PlayingOnMap)]
        static void DrawPlan()
        {
            var map = CurMap();
            var comp = MapComponent_Belts.For(map);
            comp.AdvanceBeltPhases();
            int now = Verse.Find.TickManager.TicksGame;
            Log.Message($"[CB] UG draw plan, tick {now}; cover sets: entrance {BeltTextures.UndergroundEntrance.Length}, exit {BeltTextures.UndergroundExit.Length} frames");
            foreach (var b in comp.AllBelts.OfType<Building_UndergroundPort>().OrderBy(b => b.Position.x).ThenBy(b => b.Position.z))
            {
                var p = BeltRenderer.PlanFor(comp, b, now);
                string tail = p.Tunnel == TunnelEnd.Exit ? "none" : p.TailMid ? "mid" : "end";
                string head = p.Tunnel == TunnelEnd.Entrance ? "none" : p.HeadMid ? "mid" : "end";
                Log.Message($"[CB] UG plan {b.Position} {p.Dir} quat={(int)p.Dir} tunnel={p.Tunnel} tail={tail} head={head} "
                    + $"cover={(p.Tunnel == TunnelEnd.None ? "none" : p.Tunnel.ToString())} frontPort={(p.Ports & 1) != 0} linked={b.Linked}");
            }
            int visible = 0, hidden = 0;
            foreach (var (cell, item) in comp.Sim.AllItems())
                if (comp.Sim.IsVisible(cell, item)) visible++; else hidden++;
            Log.Message($"[CB] UG items the renderer draws: {visible}, skips: {hidden}");
        }

        static Pawn takePawn;
        static long takeHandle = -1;

        /// <summary>
        /// Puts a stack at the start of example A's entrance and orders the first colonist to pick it up. It goes under
        /// the cover long before the colonist arrives; run "UG: take hidden item result" some 300 ticks later.
        /// </summary>
        [DebugAction(Cat, "UG: take hidden item", allowedGameStates = AllowedGameStates.PlayingOnMap)]
        static void TakeHidden()
        {
            var e = Ex("A");
            var comp = MapComponent_Belts.For(exMap);
            takePawn = exMap?.mapPawns.FreeColonistsSpawned.FirstOrDefault();
            if (e == null || takePawn == null) { Log.Warning("[CB] UG need example A and a colonist"); return; }
            if (!SeedAt(comp, e.Entrance, 0f, ThingDefOf.Steel, 10)) { Log.Warning("[CB] UG could not seed the entrance"); return; }
            var items = comp.Sim.ItemsAt(e.Entrance.ToCell());
            takeHandle = items[items.Count - 1].Handle;
            if (takePawn.drafter != null) takePawn.drafter.Drafted = false;
            var job = JobMaker.MakeJob(CB_JobDefOf.CB_PickUpFromBelt, e.Entrance);
            job.count = (int)takeHandle;
            bool taken = takePawn.jobs.TryTakeOrderedJob(job, Verse.AI.JobTag.Misc);
            Log.Message($"[CB] UG take hidden: {takePawn.LabelShort} at {takePawn.Position} ordered to pick up handle {takeHandle} at {e.Entrance}: {(taken ? "job taken" : "REFUSED")}");
        }

        [DebugAction(Cat, "UG: take hidden item result", allowedGameStates = AllowedGameStates.PlayingOnMap)]
        static void TakeHiddenResult()
        {
            var comp = MapComponent_Belts.For(exMap);
            if (takePawn == null || comp == null) { Log.Warning("[CB] UG no take test running"); return; }
            int carried = takePawn.inventory.innerContainer.Where(t => t.def == ThingDefOf.Steel).Sum(t => t.stackCount);
            bool onBelt = comp.Store.Get(takeHandle) != null;
            Log.Message($"[CB] UG take hidden result: job={takePawn.CurJobDef?.defName ?? "none"} pawn at {takePawn.Position} steel carried={carried} stack still on a belt={onBelt}");
        }

        /// <summary>Selects example A's entrance and looks at it, so a windowed run draws the selection line every frame.</summary>
        [DebugAction(Cat, "UG: select entrance", allowedGameStates = AllowedGameStates.PlayingOnMap)]
        static void SelectEntrance()
        {
            var e = Ex("A");
            var port = e == null ? null : PortAt(e.Entrance);
            if (port == null) { Log.Warning("[CB] UG example A has no entrance"); return; }
            Verse.Find.DesignatorManager.Deselect();
            Verse.Find.Selector.ClearSelection();
            Verse.Find.Selector.Select(port, playSound: false, forceDesignatorDeselect: false);
            Verse.Find.CameraDriver.JumpToCurrentMapLoc(e.Start + new IntVec3(10, 0, 0));
            Log.Message($"[CB] UG selected {port} (selected={Verse.Find.Selector.IsSelected(port)}), gizmos: {string.Join(", ", port.GetGizmos().OfType<Command>().Select(g => g.defaultLabel))}");
        }

        /// <summary>Selects the underground tool with a pending start and a stand-in mouse cell, so a windowed run draws the ghost.</summary>
        [DebugAction(Cat, "UG: preview ghost", allowedGameStates = AllowedGameStates.PlayingOnMap)]
        static void PreviewGhost()
        {
            var e = Ex("A");
            if (e == null) { Log.Warning("[CB] UG no example A"); return; }
            var des = CB_UndergroundPlacementTests.Des();
            Verse.Find.Selector.ClearSelection();
            Verse.Find.DesignatorManager.Select(des);
            des.pendingStart = e.Start + new IntVec3(0, 0, 3);
            des.debugMouseCell = e.Start + new IntVec3(9, 0, 3);
            var p = des.PairFor(des.debugMouseCell.Value);
            Log.Message($"[CB] UG ghost preview: tool \"{des.Label}\" selected, pending {des.pendingStart}, buried={p.Buried}, ok={p.Report.Accepted}");
        }

        /// <summary>Destroys the thing of the first buried stack (as if it rotted away); the map component must purge it.</summary>
        [DebugAction(Cat, "UG: destroy first buried item", allowedGameStates = AllowedGameStates.PlayingOnMap)]
        static void DestroyBuried()
        {
            var e = Ex("A");
            if (e == null) { Log.Warning("[CB] UG no example A"); return; }
            var comp = MapComponent_Belts.For(exMap);
            var cell = e.Entrance.ToCell();
            foreach (var it in comp.Sim.ItemsAt(cell))
                if (!comp.Sim.IsVisible(cell, it))
                {
                    var t = comp.Store.Get(it.Handle);
                    Log.Message($"[CB] UG destroying buried {t} at p={it.Progress:0.00}");
                    t?.Destroy();
                    return;
                }
            Log.Warning("[CB] UG nothing buried");
        }
    }
}
