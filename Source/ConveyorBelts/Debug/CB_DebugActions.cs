using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using ConveyorBelts.Sim;
using LudeonTK;
using RimWorld;
using Verse;
using Verse.AI;

namespace ConveyorBelts
{
    public static class CB_DebugActions
    {
        const string Cat = "Conveyor Belts";

        static List<Building_Belt> Belts(Map map)
            => map.listerThings.AllThings.OfType<Building_Belt>().OrderBy(b => b.thingIDNumber).ToList();

        [DebugAction(Cat, "Seed test items", allowedGameStates = AllowedGameStates.PlayingOnMap)]
        static void SeedTestItems()
        {
            var map = Find.CurrentMap;
            var comp = MapComponent_Belts.For(map);
            int added = 0;
            foreach (var b in Belts(map))
            {
                var cell = b.Position.ToCell();
                if (comp.Sim.ItemsAt(cell).Count > 0) continue;
                var t = ThingMaker.MakeThing(ThingDefOf.Steel);
                t.stackCount = 5;
                if (comp.TryPutOnBelt(b.Position, b.Rotation.Opposite, t)) added++;
                else t.Destroy();
            }
            Log.Message($"[CB] seeded {added} steel stacks");
        }

        [DebugAction(Cat, "Test: wealth report", allowedGameStates = AllowedGameStates.PlayingOnMap)]
        static void WealthReport()
        {
            var map = Find.CurrentMap;
            map.wealthWatcher.ForceRecount();
            Log.Message($"[CB] wealth items={map.wealthWatcher.WealthItems:F1} belts={MapComponent_Belts.For(map).HeldItemsWealth():F1}");
        }

        [DebugAction(Cat, "Seed raw meat on first belt", allowedGameStates = AllowedGameStates.PlayingOnMap)]
        static void SeedRawMeat()
        {
            var map = Find.CurrentMap;
            var comp = MapComponent_Belts.For(map);
            var first = Belts(map).FirstOrDefault();
            if (first == null) { Log.Warning("[CB] no belts"); return; }
            var def = DefDatabase<ThingDef>.GetNamedSilentFail("Meat_Cow")
                      ?? DefDatabase<ThingDef>.AllDefs.First(d => d.IsMeat);
            var t = ThingMaker.MakeThing(def);
            t.stackCount = 5;
            bool ok = comp.TryPutOnBelt(first.Position, first.Rotation.Opposite, t);
            if (!ok) t.Destroy();
            Log.Message($"[CB] seed {def.defName} x5 on {first.Position}: {(ok ? "ok" : "refused")}");
        }

        /// <summary>When set (debug action), the next load dumps the belt state right after restoring items (then it clears).</summary>
        internal static bool DumpOnLoad;

        [DebugAction(Cat, "Toggle dump on load", allowedGameStates = AllowedGameStates.PlayingOnMap)]
        static void ToggleDumpOnLoad()
        {
            DumpOnLoad = !DumpOnLoad;
            Log.Message($"[CB] dumpOnLoad={DumpOnLoad}");
        }

        [DebugAction(Cat, "Dump belt state", allowedGameStates = AllowedGameStates.PlayingOnMap)]
        static void DumpBeltState() => Dump(Find.CurrentMap);

        internal static void Dump(Map map)
        {
            var comp = MapComponent_Belts.For(map);
            var belts = Belts(map);
            var lineIds = new HashSet<int>();
            foreach (var b in belts) lineIds.Add(comp.Sim.LineIdAt(b.Position.ToCell()));
            var items = comp.Sim.AllItems().ToList();
            string temp = belts.Count > 0 ? $" temp={GenTemperature.GetTemperatureForCell(belts[0].Position, map):0.0}C" : "";
            Log.Message($"[CB] belts={belts.Count} lines={lineIds.Count} items={items.Count} stored={comp.Store.Count} requireMotors={comp.Sim.RequireMotors} tick={Find.TickManager.TicksGame}{temp}");
            foreach (var (cell, item) in items.OrderBy(x => x.Cell.X).ThenBy(x => x.Cell.Z).ThenByDescending(x => x.Item.Progress))
            {
                var t = comp.Store.Get(item.Handle);
                string rot = "";
                var rc = t?.TryGetComp<CompRottable>();
                if (rc != null) rot = $" rot={rc.RotProgressPct * 100f:0.00}%";
                Log.Message($"[CB]   item ({cell.X},{cell.Z}) {t?.def.defName ?? "MISSING"} x{t?.stackCount ?? item.Count} (sim {item.Count}) p={item.Progress:0.000} from={item.EnteredFrom} id={item.Handle}{rot}");
            }
            // Belts whose ports are not in their untouched, closed state.
            foreach (var b in belts)
                if (b.OpenPortCount > 0 || !b.Port(PortSide.Front).AllowsEverything || !b.Port(PortSide.Left).Auto || !b.Port(PortSide.Right).Auto)
                    Log.Message($"[CB]   ports ({b.Position.x},{b.Position.z}) {b.Rotation.ToStringHuman()}: {CB_PortScenarios.PortText(b)}");
            // Rottable floor items near the belts (comparison baseline for the rot checks).
            if (belts.Count == 0) return;
            var area = CellRect.FromLimits(belts.Min(b => b.Position.x), belts.Min(b => b.Position.z),
                                           belts.Max(b => b.Position.x), belts.Max(b => b.Position.z)).ExpandedBy(2).ClipInsideMap(map);
            foreach (var c in area)
                foreach (var t in c.GetThingList(map))
                {
                    var rc = t.TryGetComp<CompRottable>();
                    if (rc != null && t.def.category == ThingCategory.Item)
                        Log.Message($"[CB]   floor ({c.x},{c.z}) {t.def.defName} x{t.stackCount} id={t.thingIDNumber} rot={rc.RotProgressPct * 100f:0.00}%");
                }
        }

        [DebugAction(Cat, "Seed 30 steel on first belt", allowedGameStates = AllowedGameStates.PlayingOnMap)]
        static void Seed30Steel()
        {
            var map = Find.CurrentMap;
            var first = Belts(map).FirstOrDefault();
            if (first == null) { Log.Warning("[CB] no belts"); return; }
            var t = ThingMaker.MakeThing(ThingDefOf.Steel);
            t.stackCount = 30;
            bool ok = MapComponent_Belts.For(map).TryPutOnBelt(first.Position, first.Rotation.Opposite, t);
            if (!ok) t.Destroy();
            Log.Message($"[CB] seed Steel x30 on {first.Position} ({first.def.defName}): {(ok ? "ok" : "refused")}");
        }

        [DebugAction(Cat, "Seed raw meat on floor beside first belt", allowedGameStates = AllowedGameStates.PlayingOnMap)]
        static void SeedFloorMeat()
        {
            var map = Find.CurrentMap;
            var first = Belts(map).FirstOrDefault();
            if (first == null) { Log.Warning("[CB] no belts"); return; }
            var def = DefDatabase<ThingDef>.GetNamedSilentFail("Meat_Cow") ?? DefDatabase<ThingDef>.AllDefs.First(d => d.IsMeat);
            var t = ThingMaker.MakeThing(def);
            t.stackCount = 5;
            var cell = first.Position + IntVec3.South;
            GenSpawn.Spawn(t, cell, map);
            Log.Message($"[CB] spawned {def.defName} x5 on floor at {cell}");
        }

        [DebugAction(Cat, "Test: enclose belts in roofed room", allowedGameStates = AllowedGameStates.PlayingOnMap)]
        static void EncloseBelts()
        {
            var map = Find.CurrentMap;
            var belts = Belts(map);
            if (belts.Count == 0) return;
            var rect = CellRect.FromLimits(belts.Min(b => b.Position.x), belts.Min(b => b.Position.z),
                                           belts.Max(b => b.Position.x), belts.Max(b => b.Position.z)).ExpandedBy(2);
            foreach (var c in rect)
            {
                if (rect.IsOnEdge(c))
                {
                    var wall = ThingMaker.MakeThing(ThingDefOf.Wall, ThingDefOf.Steel);
                    wall.SetFaction(Faction.OfPlayer);
                    GenSpawn.Spawn(wall, c, map);
                }
                else map.roofGrid.SetRoof(c, RoofDefOf.RoofConstructed);
            }
            var room = belts[0].Position.GetRoom(map);
            Log.Message($"[CB] enclosed {rect}; room cells={room?.CellCount} outdoorTemp={room?.UsesOutdoorTemperature}");
        }

        static void Hold(float? t) { MapComponent_Belts.For(Find.CurrentMap).HeldTemp = t; Log.Message($"[CB] held room temperature = {(t.HasValue ? t.Value + "C" : "released")}"); }

        [DebugAction(Cat, "Test: hold belt room at -10C", allowedGameStates = AllowedGameStates.PlayingOnMap)]
        static void HoldCold() => Hold(-10f);

        [DebugAction(Cat, "Test: hold belt room at 25C", allowedGameStates = AllowedGameStates.PlayingOnMap)]
        static void HoldWarm() => Hold(25f);

        [DebugAction(Cat, "Test: release room temperature", allowedGameStates = AllowedGameStates.PlayingOnMap)]
        static void HoldRelease() => Hold(null);

        /// <summary>Test-only: pins the temperature of the first belt's (indoor) room. No-op unless a hold action ran.</summary>
        internal static void ApplyHeldTemperature(Map map)
        {
            var held = MapComponent_Belts.For(map)?.HeldTemp;
            if (!held.HasValue) return;
            var first = Belts(map).FirstOrDefault();
            var room = first?.Position.GetRoom(map);
            if (room != null && !room.UsesOutdoorTemperature) room.Temperature = held.Value;
        }

        [DebugAction(Cat, "Deconstruct all belts", allowedGameStates = AllowedGameStates.PlayingOnMap)]
        static void DeconstructAllBelts()
        {
            var belts = Belts(Find.CurrentMap);
            foreach (var b in belts) if (!b.Destroyed) b.Destroy(DestroyMode.Deconstruct);
            Log.Message($"[CB] deconstructed {belts.Count} belts");
        }

        [DebugAction(Cat, "Toggle require motors", allowedGameStates = AllowedGameStates.PlayingOnMap)]
        static void ToggleRequireMotors()
        {
            var comp = MapComponent_Belts.For(Find.CurrentMap);
            comp.Sim.RequireMotors = !comp.Sim.RequireMotors;
            Log.Message($"[CB] requireMotors={comp.Sim.RequireMotors}");
        }

        static void ForcePower(Thing t, bool on)
        {
            var pw = t?.TryGetComp<CompPowerTrader>();
            if (pw != null) pw.PowerOn = on;
        }

        [DebugAction(Cat, "Focus camera on belts", allowedGameStates = AllowedGameStates.PlayingOnMap)]
        static void FocusCamera()
        {
            var belts = Belts(Find.CurrentMap);
            if (belts.Count == 0) return;
            var sum = UnityEngine.Vector3.zero;
            foreach (var b in belts) sum += b.Position.ToVector3Shifted();
            Find.CameraDriver.SetRootPosAndSize(sum / belts.Count, 6f);
        }

        [DebugAction(Cat, "Test: list belt float menu options at first item cell", allowedGameStates = AllowedGameStates.PlayingOnMap)]
        static void TestListFloatMenu()
        {
            var map = Find.CurrentMap;
            var comp = MapComponent_Belts.For(map);
            var pawn = map.mapPawns.FreeColonistsSpawned.FirstOrDefault();
            var first = comp.Sim.AllItems().OrderBy(x => x.Cell.X).ThenBy(x => x.Cell.Z).Cast<(Cell Cell, BeltItem Item)?>().FirstOrDefault();
            if (pawn == null || first == null) { Log.Warning("[CB] float menu test: need a colonist and a belt item"); return; }
            var cell = first.Value.Cell.ToIntVec3();
            Log.Message($"[CB] float menu test: pawn={pawn.LabelShort} cell={cell}");
            foreach (var o in FloatMenuOptionProvider_TakeFromBelt.BuildOptions(pawn, map, cell))
                Log.Message($"[CB]   direct option: {o.Label} (disabled={o.Disabled})");
            var real = FloatMenuMakerMap.GetOptions(new List<Pawn> { pawn }, cell.ToVector3Shifted(), out _);
            foreach (var o in real)
                if (o.Label.Contains("stockpile") || o.Label.StartsWith("Pick up") || o.Label.StartsWith("Cannot"))
                    Log.Message($"[CB]   vanilla pipeline option: {o.Label}");
        }

        [DebugAction(Cat, "Test: steel totals (belts, ground, pawn inventories)", allowedGameStates = AllowedGameStates.PlayingOnMap)]
        static void TestSteelTotals()
        {
            var map = Find.CurrentMap;
            var comp = MapComponent_Belts.For(map);
            int belt = 0, ground = 0, inv = 0;
            foreach (var (_, item) in comp.Sim.AllItems()) { var t = comp.Store.Get(item.Handle); if (t?.def == ThingDefOf.Steel) belt += t.stackCount; }
            foreach (var t in map.listerThings.ThingsOfDef(ThingDefOf.Steel)) ground += t.stackCount;
            foreach (var p in map.mapPawns.FreeColonistsSpawned)
            {
                int n = p.inventory.innerContainer.TotalStackCountOfDef(ThingDefOf.Steel);
                if (n > 0) Log.Message($"[CB]   {p.LabelShort} (id {p.thingIDNumber}) carries {n} steel in inventory");
                inv += n;
            }
            Log.Message($"[CB] steel totals: belt={belt} ground={ground} inventory={inv}");
        }

        [DebugAction(Cat, "Test: seed 75 steel on first belt", allowedGameStates = AllowedGameStates.PlayingOnMap)]
        static void Seed75Steel()
        {
            var map = Find.CurrentMap;
            var first = Belts(map).FirstOrDefault();
            if (first == null) { Log.Warning("[CB] no belts"); return; }
            var t = ThingMaker.MakeThing(ThingDefOf.Steel);
            t.stackCount = 75;
            bool ok = MapComponent_Belts.For(map).TryPutOnBelt(first.Position, first.Rotation.Opposite, t);
            if (!ok) t.Destroy();
            Log.Message($"[CB] seed Steel x75 on {first.Position} ({first.def.defName}) id={t.thingIDNumber}: {(ok ? "ok" : "refused")}");
        }

        [DebugAction(Cat, "Test: destroy all shelves", allowedGameStates = AllowedGameStates.PlayingOnMap)]
        static void DestroyShelves()
        {
            var shelves = Find.CurrentMap.listerThings.AllThings.Where(t => t.def.defName == "Shelf").ToList();
            foreach (var t in shelves) t.Destroy();
            Log.Message($"[CB] destroyed {shelves.Count} shelves");
        }

        [DebugAction(Cat, "Test: disable Hauling on first colonist", allowedGameStates = AllowedGameStates.PlayingOnMap)]
        static void DisableHauling()
        {
            var pawn = Find.CurrentMap.mapPawns.FreeColonistsSpawned.First();
            pawn.WorkTypeIsDisabled(WorkTypeDefOf.Hauling);   // builds the caches
            var f = typeof(Pawn).GetField("cachedDisabledWorkTypes", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
            var list = (List<WorkTypeDef>)f.GetValue(pawn);
            if (!list.Contains(WorkTypeDefOf.Hauling)) list.Add(WorkTypeDefOf.Hauling);
            Log.Message($"[CB] {pawn.LabelShort} (id {pawn.thingIDNumber}) hauling disabled={pawn.WorkTypeIsDisabled(WorkTypeDefOf.Hauling)}");
        }

        [DebugAction(Cat, "Test: log colonist carry capacity", allowedGameStates = AllowedGameStates.PlayingOnMap)]
        static void LogCapacity()
        {
            foreach (var p in Find.CurrentMap.mapPawns.FreeColonistsSpawned)
                Log.Message($"[CB] {p.LabelShort} (id {p.thingIDNumber}) capacity={MassUtility.Capacity(p):0.0}kg used={MassUtility.GearAndInventoryMass(p):0.0}kg steel-fit={MassUtility.CountToPickUpUntilOverEncumbered(p, ThingMaker.MakeThing(ThingDefOf.Steel))}");
        }

        // ---- Performance test layouts (Task 14, final review I2) ----

        [DebugAction(Cat, "Perf: build test layout", allowedGameStates = AllowedGameStates.PlayingOnMap)]
        static void PerfBuild() => PerfBuildLayout(cols: 1, rows: 20, len: 100);

        /// <summary>286 lines x 7 tiles (13 columns x 22 rows of line segments): the many-short-lines worst case.</summary>
        [DebugAction(Cat, "Perf: build short-line layout", allowedGameStates = AllowedGameStates.PlayingOnMap)]
        static void PerfBuildShort() => PerfBuildLayout(cols: 13, rows: 22, len: 7);

        /// <summary>
        /// cols x rows straight east-facing lines of len tiles, each with a powered basic motor behind its first tile and a
        /// void cell one past its end (items dropped there are destroyed); segments in a row are len + 2 cells apart (motor, belts, sink cell).
        /// </summary>
        static void PerfBuildLayout(int cols, int rows, int len)
        {
            var map = Find.CurrentMap;
            var comp = MapComponent_Belts.For(map);
            var belt = DefDatabase<ThingDef>.GetNamed("CB_Belt");
            var motor = DefDatabase<ThingDef>.GetNamed("CB_BeltMotor");
            int pitch = len + 2, width = cols * pitch;
            int ox = map.Center.x - width / 2 + 1, oz = map.Center.z - rows / 2;   // ox = first segment's first belt
            // clear the area (plants, rock, buildings, items, filth) so every cell can take a belt; pawns stay
            for (int x = ox - 1; x < ox - 1 + width; x++)
                for (int z = oz; z < oz + rows; z++)
                {
                    var c = new IntVec3(x, 0, z);
                    foreach (var t in c.GetThingList(map).ToList())
                        if (!(t is Pawn) && !t.Destroyed && t.def.destroyable) t.Destroy();
                    if (!c.GetTerrain(map).affordances.Contains(TerrainAffordanceDefOf.Light))
                        map.terrainGrid.SetTerrain(c, TerrainDefOf.Soil);
                    map.roofGrid.SetRoof(c, null);
                }
            int items = 0;
            comp.PerfLineStarts.Clear();
            comp.PerfVoidEnds.Clear();
            comp.PerfRefillOn = true;
            for (int col = 0; col < cols; col++)
                for (int row = 0; row < rows; row++)
                {
                    int x0 = ox + col * pitch, z = oz + row;
                    for (int i = 0; i < len; i++) Spawn(belt, new IntVec3(x0 + i, 0, z), map);
                    Spawn(motor, new IntVec3(x0 - 1, 0, z), map);
                    comp.PerfVoidEnds.Add(new IntVec3(x0 + len, 0, z));
                    comp.PerfLineStarts.Add(new IntVec3(x0, 0, z));
                    // 2 items per tile at the minimum gap: progress 0.75 (front) and 0.25
                    for (int i = 0; i < len; i++)
                        foreach (float p in new[] { 0.75f, 0.25f })
                        {
                            var steel = ThingMaker.MakeThing(ThingDefOf.Steel);
                            steel.stackCount = 1;
                            long h = comp.Store.Add(steel);
                            if (h < 0 || !comp.Sim.RestoreItem(new Cell(x0 + i, z),
                                    new BeltItem { Handle = h, Count = 1, Progress = p, EnteredFrom = Dir.West }))
                            { Log.Warning("[CB perf] could not place item"); continue; }
                            items++;
                        }
                }
            comp.ResetPerf();
            Log.Message($"[CB perf] built {cols * rows} lines x {len} basic belts = {comp.Sim.BeltCount} tiles, {items} items on belts, area ({ox - 1},{oz})..({ox - 2 + width},{oz + rows - 1}); motors powered via CompPowerTrader.PowerOn=true; a void sink (destroys arriving items) one cell past each line end; each tick every line's first belt is topped up with 1 steel when it has room, so the load stays at ~2 items per tile");
        }

        /// <summary>Called at the start of every MapComponentTick (outside Sim.Tick): tops up each perf line's first belt.</summary>
        internal static void PerfRefill(MapComponent_Belts comp)
        {
            if (!comp.PerfRefillOn) return;
            foreach (var c in comp.PerfLineStarts)
            {
                if (!comp.Sim.CanInsert(c.ToCell(), Dir.West)) continue;
                var steel = ThingMaker.MakeThing(ThingDefOf.Steel);
                steel.stackCount = 1;
                if (!comp.TryPutOnBelt(c, Rot4.West, steel)) steel.Destroy();
            }
        }

        [DebugAction(Cat, "Perf: stop refill", allowedGameStates = AllowedGameStates.PlayingOnMap)]
        static void PerfStopRefill() { MapComponent_Belts.For(Find.CurrentMap).PerfRefillOn = false; Log.Message("[CB perf] refill stopped"); }

        static Thing Spawn(ThingDef def, IntVec3 cell, Map map)
        {
            var t = ThingMaker.MakeThing(def);
            t.SetFactionDirect(Faction.OfPlayer);
            GenSpawn.Spawn(t, cell, map, Rot4.East);
            var power = t.TryGetComp<CompPowerTrader>();
            if (power != null) power.PowerOn = true;
            return t;
        }

        [DebugAction(Cat, "Perf: report", allowedGameStates = AllowedGameStates.PlayingOnMap)]
        static void PerfReport()
        {
            var comp = MapComponent_Belts.For(Find.CurrentMap);
            double ms = 1000.0 / Stopwatch.Frequency;
            int n = comp.PerfTickSamples, f = comp.PerfDrawSamples;
            double tick = n > 0 ? comp.PerfSimTicks * ms / n : 0, whole = n > 0 ? comp.PerfCompTicks * ms / n : 0;
            double motorsMs = n > 0 ? comp.PerfMotorTicks * ms / n : 0;
            double portsMs = n > 0 ? comp.PerfPortTicks * ms / n : 0;
            double inView = f > 0 ? (double)comp.PerfDrawnItems / f : 0;
            double draw = f > 0 ? comp.PerfDrawTicks * ms / f : 0, frame = f > 0 ? comp.PerfFrameSeconds * 1000.0 / f : 0;
            Log.Message($"[CB perf] tick avg {tick:0.000} ms, draw avg {draw:0.000} ms ({inView:0} items in view) over {n} ticks/{f} frames "
                + $"(Sim.Tick max {comp.PerfSimMax * ms:0.00} ms; whole MapComponentTick {whole:0.000} ms; motor Thing ticks {motorsMs:0.000} ms/tick; port pass {portsMs:0.000} ms/tick; frame avg {frame:0.00} ms = {(frame > 0 ? 1000.0 / frame : 0):0} fps; belts {comp.Sim.BeltCount}, items {comp.Store.Count})");
            comp.ResetPerf();
        }

        /// <summary>Centres the camera on all belts and zooms out until they all fit (for draw measurements).</summary>
        [DebugAction(Cat, "Perf: zoom camera to whole layout", allowedGameStates = AllowedGameStates.PlayingOnMap)]
        static void PerfZoomOut()
        {
            var belts = Belts(Find.CurrentMap);
            if (belts.Count == 0) return;
            int x0 = belts.Min(b => b.Position.x), x1 = belts.Max(b => b.Position.x);
            int z0 = belts.Min(b => b.Position.z), z1 = belts.Max(b => b.Position.z);
            var centre = new UnityEngine.Vector3((x0 + x1 + 1) / 2f, 0f, (z0 + z1 + 1) / 2f);
            float aspect = (float)UI.screenWidth / UI.screenHeight;
            float size = UnityEngine.Mathf.Max((z1 - z0 + 3) / 2f, (x1 - x0 + 3) / 2f / aspect);
            Find.CameraDriver.SetRootPosAndSize(centre, size);
            Log.Message($"[CB perf] camera centre ({centre.x:0.0},{centre.z:0.0}) size {size:0.0} -> view {Find.CameraDriver.CurrentViewRect}");
        }

        [DebugAction(Cat, "Perf: reset counters", allowedGameStates = AllowedGameStates.PlayingOnMap)]
        static void PerfReset() => MapComponent_Belts.For(Find.CurrentMap).ResetPerf();

        [DebugAction(Cat, "Test: destroy all motors", allowedGameStates = AllowedGameStates.PlayingOnMap)]
        static void DestroyMotors()
        {
            var ms = Find.CurrentMap.listerThings.AllThings.OfType<Building_BeltMotor>().ToList();
            foreach (var m in ms) m.Destroy();
            Log.Message($"[CB] destroyed {ms.Count} motors");
        }

        [DebugAction(Cat, "Test: destroy the belt under each motor's facing", allowedGameStates = AllowedGameStates.PlayingOnMap)]
        static void DestroyBeltAtMotors()
        {
            var map = Find.CurrentMap;
            int n = 0;
            foreach (var m in map.listerThings.AllThings.OfType<Building_BeltMotor>().ToList())
            {
                var b = (m.Position + m.Rotation.FacingCell).GetFirstThing<Building_Belt>(map);
                if (b != null) { b.Destroy(DestroyMode.Deconstruct); n++; }
            }
            Log.Message($"[CB] destroyed {n} belts in front of motors");
        }

        /// <summary>For each line head, puts the floor items on the cell behind it onto the belt (as an input would).</summary>
        [DebugAction(Cat, "Test: put items behind line heads onto belts", allowedGameStates = AllowedGameStates.PlayingOnMap)]
        static void PutItemsBehindHeads()
        {
            var map = Find.CurrentMap;
            var comp = MapComponent_Belts.For(map);
            foreach (var b in Belts(map))
            {
                var rear = b.Position - b.Rotation.FacingCell;
                if (rear.GetFirstThing<Building_Belt>(map) != null) continue;
                foreach (var t in rear.GetThingList(map).Where(t => t.def.category == ThingCategory.Item).ToList())
                    Log.Message($"[CB] put {t} from {rear} onto {b.Position}: {(comp.TryPutOnBelt(b.Position, b.Rotation.Opposite, t) ? "ok" : "refused")}");
            }
        }

        [DebugAction(Cat, "Test: log motors", allowedGameStates = AllowedGameStates.PlayingOnMap)]
        static void LogMotors()
        {
            foreach (var m in Find.CurrentMap.listerThings.AllThings.OfType<Building_BeltMotor>())
            {
                var rotate = m.GetGizmos().OfType<Command_Action>().FirstOrDefault(g => g.defaultLabel == "CB_RotateMotor".Translate());
                string gz = rotate == null ? "no rotate gizmo" : rotate.Disabled ? $"rotate disabled: {rotate.disabledReason}" : "rotate enabled";
                Log.Message($"[CB] motor {m.Position} rot={m.Rotation}: {m.GetInspectString().Replace("\n", " | ")} | {gz}");
            }
        }
    }
}
