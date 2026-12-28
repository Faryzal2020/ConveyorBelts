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
    /// Test-only debug actions: small belt lines that exercise the ports (design §8), built on a cleared area near the
    /// map centre, and a report that logs where every stack ended up. Driven headless through RimTestHarness.
    /// </summary>
    public static class CB_PortScenarios
    {
        const string Cat = "Conveyor Belts";

        sealed class Row
        {
            public string Label;
            public IntVec3 Start;                 // first belt tile
            public List<Building_Belt> Belts;
            public CellRect Area;
        }

        // Never saved: the rows of the last build, per game session.
        static readonly List<Row> rows = new List<Row>();
        static Map rowsMap;

        internal static void ForcePower(Thing t, bool on)
        {
            var pw = t?.TryGetComp<CompPowerTrader>();
            if (pw != null) pw.PowerOn = on;
        }

        internal static Thing Building(Map map, string defName, IntVec3 cell, Rot4 rot)
        {
            var def = DefDatabase<ThingDef>.GetNamed(defName);
            var t = ThingMaker.MakeThing(def, def.MadeFromStuff ? GenStuff.DefaultStuffFor(def) : null);
            t.SetFactionDirect(Faction.OfPlayer);
            return GenSpawn.Spawn(t, cell, map, rot);
        }

        static string ShelfDef => DefDatabase<ThingDef>.GetNamedSilentFail("ShelfSmall") != null ? "ShelfSmall" : "Shelf";

        internal static Thing Shelf(Map map, IntVec3 cell) => Building(map, ShelfDef, cell, Rot4.North);

        internal static void Put(Map map, IntVec3 cell, ThingDef def, int n)
        {
            var t = ThingMaker.MakeThing(def);
            t.stackCount = n;
            if (!GenPlace.TryPlaceThing(t, cell, map, ThingPlaceMode.Direct))
                Log.Warning($"[CB] scenario: could not place {def.defName} x{n} at {cell}");
        }

        /// <summary>len east-heading belts from start, with a powered motor of the given def behind the first tile.</summary>
        internal static List<Building_Belt> Line(Map map, IntVec3 start, int len, string motorDef = "CB_BeltMotor", bool motorBeside = false)
        {
            var list = new List<Building_Belt>();
            for (int i = 0; i < len; i++)
                list.Add((Building_Belt)BeltGizmos.SpawnBelt(BeltGizmos.BeltDef, start + new IntVec3(i, 0, 0), Rot4.East, map, null));
            // The motor sits behind the first tile, or (when that cell is needed) on the right of the last one.
            if (motorBeside) ForcePower(Building(map, motorDef, start + new IntVec3(len - 1, 0, -1), Rot4.North), true);
            else ForcePower(Building(map, motorDef, start + IntVec3.West, Rot4.East), true);
            return list;
        }

        /// <summary>Spawns the building so that it covers exactly the wanted cells (tries every rotation and centre).</summary>
        static Thing Covering(Map map, string defName, CellRect want)
        {
            var def = DefDatabase<ThingDef>.GetNamed(defName);
            foreach (var rot in new[] { Rot4.North, Rot4.East, Rot4.South, Rot4.West })
                foreach (var c in want.ExpandedBy(1))
                    if (GenAdj.OccupiedRect(c, rot, def.size) == want) return Building(map, defName, c, rot);
            Log.Warning($"[CB] scenario: {defName} cannot cover {want}");
            return null;
        }

        /// <summary>Sets a port's filter as the Config tab would: whitelist or blacklist, listing defs.</summary>
        static void Filter(Building_Belt b, PortSide side, bool whitelist, params ThingDef[] defs)
        {
            var p = b.Port(side);
            p.Whitelist = whitelist;
            foreach (var d in defs) p.Filter.SetAllow(d, true);
            b.Notify_PortEdited(side);
        }

        static void InputAll(Building_Belt b, PortSide side)
        {
            b.SetMode(side, PortMode.Input);
            Filter(b, side, whitelist: false);
        }

        static Row RowOf(string letter) => rows.FirstOrDefault(r => r.Label.StartsWith(letter));

        [DebugAction(Cat, "Test: build port scenarios", allowedGameStates = AllowedGameStates.PlayingOnMap)]
        static void Build()
        {
            var map = CurMap();
            const int W = 24, H = 70;
            IntVec3 o = IntVec3.Invalid;
            for (int r = 0; r < 110 && !o.IsValid; r++)
                foreach (var c in GenRadial.RadialCellsAround(map.Center, r, true))
                {
                    var rect = new CellRect(c.x, c.z, W, H);
                    if (rect.InBounds(map) && rect.Cells.All(x => x.GetTerrain(map).passability != Traversability.Impassable && !x.Fogged(map)
                                                                   && !x.GetThingList(map).Any(t => t.Faction == Faction.OfPlayer || !t.def.destroyable)))
                    { o = c; break; }
                }
            if (!o.IsValid) { Log.Warning($"[CB] no {W}x{H} area on passable terrain"); return; }
            foreach (var x in new CellRect(o.x, o.z, W, H))
            {
                foreach (var t in x.GetThingList(map).Where(t => !(t is Pawn) && t.def.destroyable).ToList()) t.Destroy();
                if (!x.GetTerrain(map).affordances.Contains(TerrainAffordanceDefOf.Light)) map.terrainGrid.SetTerrain(x, TerrainDefOf.Soil);
                map.roofGrid.SetRoof(x, null);
            }
            foreach (var pawn in map.mapPawns.FreeColonistsSpawned)
                if (pawn.drafter != null) pawn.drafter.Drafted = true;   // keep haulers away from the rows
            rows.Clear();
            rowsMap = map;

            var steel = ThingDefOf.Steel; var wood = ThingDefOf.WoodLog;
            int n = 0;
            Row New(string label, int len, string motor = "CB_BeltMotor", bool motorBeside = false)
            {
                var start = new IntVec3(o.x + 4, 0, o.z + 3 + n++ * 5);
                var row = new Row { Label = label, Start = start, Belts = Line(map, start, len, motor, motorBeside), Area = new CellRect(start.x - 2, start.z - 2, len + 5, 5) };
                rows.Add(row);
                return row;
            }
            IntVec3 Up(Row r, int i) => r.Start + new IntVec3(i, 0, 1);      // the cell on the left of tile i (belts head east)
            IntVec3 Down(Row r, int i) => r.Start + new IntVec3(i, 0, -1);   // on its right
            IntVec3 End(Row r) => r.Start + new IntVec3(r.Belts.Count, 0, 0);

            // A: shelf -> side input -> belt -> front port -> shelf.
            var a = New("A shelf>input>belt>front port>shelf", 6);
            Shelf(map, Up(a, 1)); Put(map, Up(a, 1), steel, 75);
            a.Belts[1].SetMode(PortSide.Left, PortMode.Input); Filter(a.Belts[1], PortSide.Left, true, steel);
            Shelf(map, End(a));

            // B: the same, nothing set: the side opens by itself as an output that allows nothing.
            var b = New("B untouched side beside a shelf", 6);
            Shelf(map, Up(b, 1)); Put(map, Up(b, 1), steel, 75);
            Shelf(map, End(b));

            // C: sorter. Wood leaves at tile 3 until that shelf is full, then passes on with the steel.
            var c2 = New("C sorter with overflow", 6);
            Shelf(map, Up(c2, 0)); Put(map, Up(c2, 0), steel, 30); Put(map, Up(c2, 0), wood, 75); Put(map, Up(c2, 0), wood, 40);
            InputAll(c2.Belts[0], PortSide.Left);
            Shelf(map, Up(c2, 3)); Put(map, Up(c2, 3), ThingDefOf.Silver, 1); Put(map, Up(c2, 3), ThingDefOf.Cloth, 1);
            c2.Belts[3].SetMode(PortSide.Left, PortMode.Output); Filter(c2.Belts[3], PortSide.Left, true, wood);
            Shelf(map, End(c2));

            // D: splitter. Front of tile 3 takes only steel; its right side takes everything but steel and has little room.
            var d = New("D splitter that waits", 6);
            Shelf(map, Up(d, 0)); Put(map, Up(d, 0), steel, 30); Put(map, Up(d, 0), wood, 75); Put(map, Up(d, 0), wood, 40);
            InputAll(d.Belts[0], PortSide.Left);
            Filter(d.Belts[3], PortSide.Front, true, steel);
            Shelf(map, Down(d, 3)); Put(map, Down(d, 3), ThingDefOf.Silver, 1); Put(map, Down(d, 3), ThingDefOf.Cloth, 1);
            d.Belts[3].SetMode(PortSide.Right, PortMode.Output); Filter(d.Belts[3], PortSide.Right, false, steel);

            // E: open end onto a cell that holds something else: the item waits.
            var e = New("E open end, cell taken", 3);
            Shelf(map, Up(e, 0)); Put(map, Up(e, 0), steel, 20);
            InputAll(e.Belts[0], PortSide.Left);
            Put(map, End(e), wood, 5);

            // F: a hand-set output whose shelf goes away.
            var f = New("F output loses its shelf", 5);
            Shelf(map, Up(f, 0)); Put(map, Up(f, 0), steel, 40);
            InputAll(f.Belts[0], PortSide.Left);
            Shelf(map, Up(f, 2));
            f.Belts[2].SetMode(PortSide.Left, PortMode.Output); Filter(f.Belts[2], PortSide.Left, true, steel);

            // G: the belt of an input is destroyed while it works.
            var g = New("G input belt destroyed", 4);
            Shelf(map, Up(g, 1)); Put(map, Up(g, 1), steel, 20);
            InputAll(g.Belts[1], PortSide.Left);

            // H: a fuel user beside the belt: opens as an output by itself; refuelled once wood is allowed.
            var h = New("H fuel user", 3);
            Shelf(map, Up(h, 0)); Put(map, Up(h, 0), wood, 20);
            InputAll(h.Belts[0], PortSide.Left);
            var torch = Building(map, "TorchLamp", Up(h, 1), Rot4.North);
            var fuel = torch.TryGetComp<CompRefuelable>();
            fuel?.ConsumeFuel(fuel.Fuel);

            // I: a fast line and an express line, shelf to shelf.
            var i1 = New("I fast motor", 6, "CB_BeltMotor_Fast");
            Shelf(map, Up(i1, 0)); Put(map, Up(i1, 0), steel, 75);
            InputAll(i1.Belts[0], PortSide.Left);
            Shelf(map, End(i1));

            // K: storage behind the tail: the tail is a port that allows nothing until set.
            var kRow = New("K shelf behind the tail", 4, motorBeside: true);
            Shelf(map, kRow.Start + IntVec3.West); Put(map, kRow.Start + IntVec3.West, steel, 30);

            // L: a container behind the tail: a producer whose rule lets nothing out until the filter is set.
            var lRow = New("L container behind the tail", 4, motorBeside: true);
            var pod = Building(map, "TransportPod", lRow.Start + IntVec3.West, Rot4.North);
            var podSteel = ThingMaker.MakeThing(steel); podSteel.stackCount = 20;
            if (pod.TryGetComp<CompTransporter>()?.innerContainer.TryAdd(podSteel) != true) Log.Warning("[CB] scenario L: could not load the pod");

            // N: a belt passing wide buildings: a 2-cell shelf on its left (tiles 1-2), a 2x2 generator on its right (tiles 3-4).
            var nRow = New("N wide buildings", 6);
            Shelf(map, Up(nRow, 0)); Put(map, Up(nRow, 0), wood, 40); Put(map, Up(nRow, 0), steel, 10);
            InputAll(nRow.Belts[0], PortSide.Left);
            Covering(map, "Shelf", CellRect.FromLimits(Up(nRow, 1), Up(nRow, 2)));
            var gen = Covering(map, "WoodFiredGenerator", CellRect.FromLimits(nRow.Start + new IntVec3(3, 0, -2), nRow.Start + new IntVec3(4, 0, -1)));
            var genFuel = gen?.TryGetComp<CompRefuelable>();
            if (genFuel != null)
            {
                // Part full: it runs (it powers the motors near it) and still has room for wood.
                genFuel.ConsumeFuel(genFuel.Fuel);
                genFuel.Refuel(genFuel.Props.fuelCapacity * 0.3f);
            }

            // J: one two-tile line per direction, each with a shelf on its left (so the port's side can be checked by eye).
            var jBase = new IntVec3(o.x + 4, 0, o.z + 3 + n++ * 5);
            var jBelts = new List<Building_Belt>();
            for (int k = 0; k < 4; k++)
            {
                var rot = new Rot4(k);
                var first = jBase + new IntVec3(k * 5, 0, 0);
                jBelts.Add((Building_Belt)BeltGizmos.SpawnBelt(BeltGizmos.BeltDef, first, rot, map, null));
                jBelts.Add((Building_Belt)BeltGizmos.SpawnBelt(BeltGizmos.BeltDef, first + rot.FacingCell, rot, map, null));
                ForcePower(Building(map, "CB_BeltMotor", first - rot.FacingCell, rot), true);
                Shelf(map, first + rot.Rotated(RotationDirection.Counterclockwise).FacingCell);
            }
            rows.Add(new Row { Label = "J four directions", Start = jBase, Belts = jBelts, Area = new CellRect(jBase.x - 2, jBase.z - 2, 20, 5) });

            Log.Message($"[CB] port scenarios built at ({o.x},{o.z}), shelves are {ShelfDef}; rows: " +
                        string.Join("; ", rows.Select(r => $"{r.Label} @({r.Start.x},{r.Start.z})")));
        }

        static Map CurMap() => Verse.Find.CurrentMap;

        internal static string PortText(Building_Belt b)
        {
            string Side(PortSide s)
            {
                var p = b.Port(s);
                return $"{p.Mode}{(p.Auto ? "(auto)" : "")}/{(p.Whitelist ? "wl" : "bl")}{p.Filter.AllowedDefCount}>{b.Sees(s) ?? "None"}";
            }
            var fp = b.Port(PortSide.Front);
            var bp = b.Port(PortSide.Back);
            string tail = b.TailPortActive ? $" B=tail{(bp.Auto ? "(auto)" : "")}/{(bp.Whitelist ? "wl" : "bl")}{bp.Filter.AllowedDefCount}>{b.Sees(PortSide.Back) ?? "None"}" : "";
            return $"L={Side(PortSide.Left)} R={Side(PortSide.Right)}{tail} F={(b.FrontPortActive ? "port" : "open")}/{(fp.Whitelist ? "wl" : "bl")}{fp.Filter.AllowedDefCount}>{b.Sees(PortSide.Front) ?? "None"}";
        }

        [DebugAction(Cat, "Test: port scenario report", allowedGameStates = AllowedGameStates.PlayingOnMap)]
        static void Report()
        {
            var map = CurMap();
            if (rowsMap != map || rows.Count == 0) { Log.Warning("[CB] no port scenarios on this map"); return; }
            var comp = MapComponent_Belts.For(map);
            Log.Message($"[CB] port scenario report, tick {Verse.Find.TickManager.TicksGame}");
            foreach (var r in rows)
            {
                var sb = new StringBuilder($"[CB] row {r.Label}: ");
                var items = new List<string>();
                foreach (var cell in r.Area)
                {
                    if (!cell.InBounds(map)) continue;
                    bool storage = cell.GetSlotGroup(map)?.parent is Thing;
                    foreach (var t in cell.GetThingList(map))
                    {
                        if (t.def.category == ThingCategory.Item)
                            items.Add($"{t.def.defName} x{t.stackCount} {(storage ? "shelf" : "ground")}@({cell.x - r.Start.x},{cell.z - r.Start.z})");
                        var fuel = t.TryGetComp<CompRefuelable>();
                        if (fuel != null) items.Add($"{t.def.defName} fuel {fuel.Fuel:0.#}@({cell.x - r.Start.x},{cell.z - r.Start.z})");
                    }
                    foreach (var it in comp.Sim.ItemsAt(cell.ToCell()))
                    {
                        var t = comp.Store.Get(it.Handle);
                        items.Add($"{t?.def.defName ?? "MISSING"} x{it.Count} belt@({cell.x - r.Start.x}) p={it.Progress:0.00}");
                    }
                }
                sb.Append(items.Count == 0 ? "nothing" : string.Join(", ", items));
                Log.Message(sb.ToString());
                foreach (var b in r.Belts)
                    if (b.Spawned && (b.OpenPortCount > 0 || !b.Port(PortSide.Front).AllowsEverything))
                        Log.Message($"[CB]    tile {b.Position.x - r.Start.x}: {PortText(b)}");
                var line = comp.Sim.LineIdAt(r.Start.ToCell());
                var motor = (r.Start + IntVec3.West).GetFirstThing<Building_BeltMotor>(map);
                Log.Message($"[CB]    line {comp.Sim.LineCells(line).Count} tiles, running={comp.Sim.IsLineRunning(line)}, motor: {motor?.GetInspectString().Replace("\n", " | ") ?? "none"}");
            }
        }

        [DebugAction(Cat, "Test: scenario E clear end cell", allowedGameStates = AllowedGameStates.PlayingOnMap)]
        static void ClearE()
        {
            var r = RowOf("E");
            if (r == null) return;
            var end = r.Start + new IntVec3(r.Belts.Count, 0, 0);
            foreach (var t in end.GetThingList(rowsMap).Where(t => t.def.category == ThingCategory.Item).ToList()) t.Destroy();
            Log.Message($"[CB] scenario E: cleared {end}");
        }

        [DebugAction(Cat, "Test: scenario F destroy shelf", allowedGameStates = AllowedGameStates.PlayingOnMap)]
        static void DestroyF()
        {
            var r = RowOf("F");
            if (r == null) return;
            var cell = r.Start + new IntVec3(2, 0, 1);
            var shelf = cell.GetFirstBuilding(rowsMap);
            shelf?.Destroy();
            Log.Message($"[CB] scenario F: destroyed {shelf?.def.defName ?? "nothing"} at {cell}; tile 2: {PortText(r.Belts[2])}");
        }

        [DebugAction(Cat, "Test: scenario G destroy input belt", allowedGameStates = AllowedGameStates.PlayingOnMap)]
        static void DestroyG()
        {
            var r = RowOf("G");
            if (r == null || !r.Belts[1].Spawned) return;
            var p = r.Belts[1].Port(PortSide.Left);
            Log.Message($"[CB] scenario G: destroying tile 1 (input pending={p.InputPending}, items on it={MapComponent_Belts.For(rowsMap).Sim.ItemsAt(r.Belts[1].Position.ToCell()).Count})");
            r.Belts[1].Destroy();
        }

        [DebugAction(Cat, "Test: scenario H allow wood", allowedGameStates = AllowedGameStates.PlayingOnMap)]
        static void AllowH()
        {
            var r = RowOf("H");
            if (r == null) return;
            Log.Message($"[CB] scenario H before: tile 1: {PortText(r.Belts[1])}");
            Filter(r.Belts[1], PortSide.Left, true, ThingDefOf.WoodLog);
            Log.Message($"[CB] scenario H after: tile 1: {PortText(r.Belts[1])}");
        }

        /// <summary>
        /// What BeltRenderer draws for every scenario tile right now (headless runs draw nothing, so this is how the
        /// choice of sets, frames and port sides is checked): set halves, belt frame, and per port its map side and arm frame.
        /// </summary>
        [DebugAction(Cat, "Test: log draw plan", allowedGameStates = AllowedGameStates.PlayingOnMap)]
        static void DrawPlan()
        {
            var map = CurMap();
            if (rowsMap != map || rows.Count == 0) { Log.Warning("[CB] no port scenarios on this map"); return; }
            var comp = MapComponent_Belts.For(map);
            comp.AdvanceBeltPhases();   // what MapComponentDraw does once per frame
            int now = Verse.Find.TickManager.TicksGame;
            Log.Message($"[CB] draw plan, tick {now}; sets: tail end/mid {BeltTextures.TailEnd.Length}/{BeltTextures.TailMid.Length} frames, head end/mid {BeltTextures.HeadEnd.Length}/{BeltTextures.HeadMid.Length}, port out/in/tail {BeltTextures.PortOutput.Length}/{BeltTextures.PortInput.Length}/{BeltTextures.PortTail.Length}");
            foreach (var r in rows)
            {
                var sb = new StringBuilder($"[CB] plan {r.Label.Substring(0, 1)}:");
                foreach (var b in r.Belts)
                {
                    if (!b.Spawned) continue;
                    var p = BeltRenderer.PlanFor(comp, b, now);
                    sb.Append($" ({b.Position.x - r.Start.x},{b.Position.z - r.Start.z}){p.Dir.ToString()[0]} T{(p.TailMid ? "mid" : "end")}+H{(p.HeadMid ? "mid" : "end")} f{p.Frame}");
                    for (var side = PortSide.Front; side <= PortSide.Right; side++)
                        if ((p.Ports & (1 << (int)side)) != 0)
                            sb.Append($" {side}port({((p.Inputs & (1 << (int)side)) != 0 ? "in" : "out")})>{side.ToDir(p.Dir)} arm{p.ArmFrame(side)}");
                    if (p.TailPort) sb.Append($" tail>{PortSide.Back.ToDir(p.Dir)}");
                    sb.Append(';');
                }
                Log.Message(sb.ToString());
            }
        }

        /// <summary>
        /// The Config tab's operations in the order a player would click them, on the last tile of row E (it holds
        /// waiting items): side mode, a filter item, the blacklist switch, Rotate, then copy to row B's tile 3.
        /// </summary>
        [DebugAction(Cat, "Test: config ops", allowedGameStates = AllowedGameStates.PlayingOnMap)]
        static void ConfigOps()
        {
            var e = RowOf("E"); var b2 = RowOf("B");
            if (e == null || b2 == null) { Log.Warning("[CB] no port scenarios on this map"); return; }
            var belt = e.Belts[e.Belts.Count - 1];
            var sim = MapComponent_Belts.For(rowsMap).Sim;
            string State() => $"{belt.Port(PortSide.Left).Mode} auto={belt.Port(PortSide.Left).Auto} {belt.FilterSummary(PortSide.Left)} | rot={belt.Rotation.ToStringHuman()} items={sim.ItemsAt(belt.Position.ToCell()).Count}";
            Log.Message($"[CB] config ops start: {State()}");
            belt.SetMode(PortSide.Left, PortMode.Output);
            Log.Message($"[CB] config ops after SetMode Output: {State()}");
            belt.SelectedSide = PortSide.Left;
            belt.FilterSection.SetItem(ThingDefOf.Steel, true);
            Log.Message($"[CB] config ops after allowing steel: {State()}");
            belt.FilterSection.SetWhitelist(false);
            Log.Message($"[CB] config ops after blacklist: {State()}");
            belt.RotateClockwise();
            Log.Message($"[CB] config ops after Rotate: {State()} tile: {PortText(belt)}");
            var target = b2.Belts[3];
            target.Config = belt.Config;
            Log.Message($"[CB] config ops pasted on row B tile 3: {PortText(target)}");
            belt.SetDirection(Rot4.East);
        }

        [DebugAction(Cat, "Test: select row A tile 1 and open Config tab", allowedGameStates = AllowedGameStates.PlayingOnMap)]
        static void OpenConfigTab()
        {
            var a = RowOf("A");
            if (a == null) return;
            Verse.Find.Selector.ClearSelection();
            Verse.Find.Selector.Select(a.Belts[1], playSound: false, forceDesignatorDeselect: false);
            PortGizmos.OpenPortTab();
            Log.Message($"[CB] selected {a.Belts[1]} gizmos: {string.Join(", ", a.Belts[1].GetGizmos().OfType<Command>().Select(g => g.Label))}");
        }

        static Building_BeltMotor MotorOf(Row r) => (r.Start + IntVec3.West).GetFirstThing<Building_BeltMotor>(rowsMap);

        [DebugAction(Cat, "Test: upgrade row A motor to express", allowedGameStates = AllowedGameStates.PlayingOnMap)]
        static void UpgradeA()
        {
            var a = RowOf("A");
            var m = a == null ? null : MotorOf(a);
            if (m == null) return;
            var sim = MapComponent_Belts.For(rowsMap).Sim;
            Log.Message($"[CB] motor A before: {m.def.defName} gizmos [{string.Join(", ", MotorGizmos.For(m).OfType<Command>().Select(g => g.Label))}] stack {sim.MaxStackAt(a.Start.ToCell())}");
            bool god = DebugSettings.godMode;
            DebugSettings.godMode = true;
            bool ok = MotorGizmos.ChangeTier(m, DefDatabase<ThingDef>.GetNamed("CB_BeltMotor_Express"));
            DebugSettings.godMode = god;
            var now = MotorOf(a);
            ForcePower(now, true);
            Log.Message($"[CB] motor A after (placed={ok}): {now?.def.defName} stack {sim.MaxStackAt(a.Start.ToCell())} tier {sim.LineTier(sim.LineIdAt(a.Start.ToCell()))}");
        }

        [DebugAction(Cat, "Test: plan upgrade of row B motor", allowedGameStates = AllowedGameStates.PlayingOnMap)]
        static void PlanUpgradeB()
        {
            var b = RowOf("B");
            var m = b == null ? null : MotorOf(b);
            if (m == null) return;
            bool god = DebugSettings.godMode;
            DebugSettings.godMode = false;
            var fast = DefDatabase<ThingDef>.GetNamed("CB_BeltMotor_Fast");
            bool ok = MotorGizmos.ChangeTier(m, fast);
            bool again = MotorGizmos.ChangeTier(m, fast);
            DebugSettings.godMode = god;
            var plans = m.Position.GetThingList(rowsMap).Where(t => t.def.IsBlueprint || t.def.IsFrame).Select(t => t.def.defName);
            Log.Message($"[CB] motor B plan: placed={ok} second click placed={again} on cell: [{string.Join(", ", plans)}] motor still {m.def.defName} spawned={m.Spawned}");
        }

        /// <summary>After "plan upgrade of row B motor": frees the colonists and puts the materials beside the motor, so pawns do the swap.</summary>
        [DebugAction(Cat, "Test: let pawns build row B motor", allowedGameStates = AllowedGameStates.PlayingOnMap)]
        static void PawnsBuildB()
        {
            var b = RowOf("B");
            if (b == null) return;
            var cell = b.Start + new IntVec3(-2, 0, 0);
            Put(rowsMap, cell, ThingDefOf.Steel, 40);
            Put(rowsMap, cell + IntVec3.South, ThingDefOf.ComponentIndustrial, 5);
            foreach (var pawn in rowsMap.mapPawns.FreeColonistsSpawned)
            {
                if (pawn.drafter != null) pawn.drafter.Drafted = false;
                if (pawn.workSettings != null && pawn.workSettings.EverWork && !pawn.WorkTypeIsDisabled(WorkTypeDefOf.Construction))
                    pawn.workSettings.SetPriority(WorkTypeDefOf.Construction, 1);
            }
            Log.Message($"[CB] row B: materials at {cell}, {rowsMap.mapPawns.FreeColonistsSpawnedCount} colonists freed");
        }

        [DebugAction(Cat, "Test: row B motor status", allowedGameStates = AllowedGameStates.PlayingOnMap)]
        static void MotorStatusB()
        {
            var b = RowOf("B");
            if (b == null) return;
            var cell = b.Start + IntVec3.West;
            var sim = MapComponent_Belts.For(rowsMap).Sim;
            Log.Message($"[CB] row B motor cell: [{string.Join(", ", cell.GetThingList(rowsMap).Select(t => t.def.defName))}] line tier {sim.LineTier(sim.LineIdAt(b.Start.ToCell()))} running={sim.IsLineRunning(sim.LineIdAt(b.Start.ToCell()))}");
        }

        /// <summary>How much steel is left on row A's and row I's source shelves (input throughput check).</summary>
        [DebugAction(Cat, "Test: source shelves left", allowedGameStates = AllowedGameStates.PlayingOnMap)]
        static void SourceLeft()
        {
            foreach (var (letter, tile) in new[] { ("A", 1), ("I", 0) })
            {
                var r = RowOf(letter);
                if (r == null) continue;
                var cell = r.Start + new IntVec3(tile, 0, 1);
                int n = cell.GetThingList(rowsMap).Where(t => t.def == ThingDefOf.Steel).Sum(t => t.stackCount);
                Log.Message($"[CB] tick {Verse.Find.TickManager.TicksGame}: row {letter} source shelf steel left {n}");
            }
        }

        [DebugAction(Cat, "Test: log machine roles", allowedGameStates = AllowedGameStates.PlayingOnMap)]
        static void LogRoles()
        {
            Log.Message($"[CB] machine role rules: {MachineRoles.RuleCount}");
            foreach (var d in DefDatabase<MachineRoleDef>.AllDefsListForReading)
                foreach (var name in (d.thingClasses ?? new List<string>()).Concat(d.compClasses ?? new List<string>()))
                    if (GenTypes.GetTypeInAnyAssembly(name) == null) Log.Message($"[CB]   rule {d.defName}: type {name} not found");
            foreach (var name in new[] { "Shelf", "ShelfSmall", "TorchLamp", "WoodFiredGenerator", "Turret_MiniTurret", "Turret_Mortar", "TableMachining",
                                         "FueledStove", "FermentingBarrel", "Grave", "TransportPod", "CryptosleepCasket", "DeepDrill", "Wall", "CB_BeltMotor" })
            {
                var def = DefDatabase<ThingDef>.GetNamedSilentFail(name);
                if (def == null) { Log.Message($"[CB]   role {name}: no such def"); continue; }
                var rule = MachineRoles.RuleFor(def, out bool has);
                Log.Message($"[CB]   role {name}: {(has ? $"{rule.Role} out {rule.Outputs} in {rule.Inputs} allowAll={rule.AllowAll}" : "no rule")}");
            }
        }

        [DebugAction(Cat, "Test: scenario K allow steel", allowedGameStates = AllowedGameStates.PlayingOnMap)]
        static void AllowK()
        {
            var r = RowOf("K");
            if (r == null) return;
            Log.Message($"[CB] scenario K before: tile 0: {PortText(r.Belts[0])}");
            Filter(r.Belts[0], PortSide.Back, true, ThingDefOf.Steel);
            Log.Message($"[CB] scenario K after: tile 0: {PortText(r.Belts[0])}");
        }

        [DebugAction(Cat, "Test: scenario L allow steel", allowedGameStates = AllowedGameStates.PlayingOnMap)]
        static void AllowL()
        {
            var r = RowOf("L");
            if (r == null) return;
            Filter(r.Belts[0], PortSide.Back, true, ThingDefOf.Steel);
            Log.Message($"[CB] scenario L after: tile 0: {PortText(r.Belts[0])}");
        }

        [DebugAction(Cat, "Test: scenario K destroy shelf", allowedGameStates = AllowedGameStates.PlayingOnMap)]
        static void DestroyK()
        {
            var r = RowOf("K");
            if (r == null) return;
            (r.Start + IntVec3.West).GetFirstBuilding(rowsMap)?.Destroy();
            var bp = r.Belts[0].Port(PortSide.Back);
            Log.Message($"[CB] scenario K shelf destroyed: tail port active={r.Belts[0].TailPortActive} back filter {(bp.Whitelist ? "wl" : "bl")}{bp.Filter.AllowedDefCount} auto={bp.Auto} open ports={r.Belts[0].OpenPortCount}");
        }

        [DebugAction(Cat, "Test: scenario N remove tile 3", allowedGameStates = AllowedGameStates.PlayingOnMap)]
        static void RemoveN3()
        {
            var r = RowOf("N");
            if (r == null || !r.Belts[3].Spawned) return;
            r.Belts[3].Destroy();
            Log.Message($"[CB] scenario N tile 3 removed: tile 4: {PortText(r.Belts[4])}");
        }

        [DebugAction(Cat, "Test: scenario N set tile 2 left to Input", allowedGameStates = AllowedGameStates.PlayingOnMap)]
        static void SetN2()
        {
            var r = RowOf("N");
            if (r == null) return;
            r.Belts[2].SetMode(PortSide.Left, PortMode.Input);
            r.Belts[1].RefreshNeighbours(); r.Belts[2].RefreshNeighbours();
            Log.Message($"[CB] scenario N tile 2 hand-set: tile 1: {PortText(r.Belts[1])} | tile 2: {PortText(r.Belts[2])}");
        }

        /// <summary>Steel and wood everywhere on the map (spawned stacks, belt items, pawn inventories and carried things).</summary>
        [DebugAction(Cat, "Test: steel and wood totals", allowedGameStates = AllowedGameStates.PlayingOnMap)]
        static void Totals()
        {
            var map = CurMap();
            var comp = MapComponent_Belts.For(map);
            foreach (var def in new[] { ThingDefOf.Steel, ThingDefOf.WoodLog })
            {
                int belt = 0, spawned = 0, pawns = 0;
                foreach (var (_, item) in comp.Sim.AllItems()) { var t = comp.Store.Get(item.Handle); if (t?.def == def) belt += t.stackCount; }
                foreach (var t in map.listerThings.ThingsOfDef(def)) spawned += t.stackCount;
                foreach (var p in map.mapPawns.AllPawnsSpawned)
                {
                    if (p.inventory != null) pawns += p.inventory.innerContainer.TotalStackCountOfDef(def);
                    if (p.carryTracker?.CarriedThing?.def == def) pawns += p.carryTracker.CarriedThing.stackCount;
                }
                Log.Message($"[CB] total {def.defName}: belts={belt} spawned={spawned} pawns={pawns} sum={belt + spawned + pawns}");
            }
        }
    }
}
