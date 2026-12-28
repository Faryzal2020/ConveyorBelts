using System;
using System.Collections.Generic;
using System.Linq;
using ConveyorBelts.Sim;
using LudeonTK;
using RimWorld;
using Verse;

namespace ConveyorBelts
{
    /// <summary>
    /// Test-only: drives Designator_Underground through its real entry points (DesignateSingleCell, CompletePair),
    /// one case per strip of a cleared area, and logs PASS / FAIL per case. The harness cannot click.
    /// </summary>
    public static class CB_UndergroundPlacementTests
    {
        const string Cat = "Conveyor Belts";

        static int pass, total;

        static void Check(string name, bool ok, string detail = "")
        {
            total++;
            if (ok) pass++;
            Log.Message($"[CB] UG place {(ok ? "PASS" : "FAIL")} {name}{(detail.Length > 0 ? ": " + detail : "")}");
        }

        internal static Designator_Underground Des()
            => DefDatabase<DesignationCategoryDef>.GetNamed("CB_Conveyors").AllResolvedDesignators.OfType<Designator_Underground>().First();

        static Designator_BeltPath BeltDes()
            => DefDatabase<DesignationCategoryDef>.GetNamed("CB_Conveyors").AllResolvedDesignators.OfType<Designator_BeltPath>().First();

        /// <summary>Both clicks, as the player makes them. Returns whether a pair was placed and the refusal text.</summary>
        internal static bool Place(IntVec3 first, IntVec3 second, out string reason)
        {
            var des = Des();
            Find.DesignatorManager.Select(des);
            try
            {
                des.DesignateSingleCell(first);
                bool placed = des.CompletePair(second);
                reason = placed ? "" : des.lastReport.Reason;
                return placed;
            }
            finally { Find.DesignatorManager.Deselect(); }
        }

        static Dictionary<Designator_BeltPath.TileAction, int> BeltPath(IntVec3 start, IntVec3 end)
        {
            var des = BeltDes();
            Find.DesignatorManager.Select(des);
            try
            {
                des.pendingStart = start;
                return des.CompletePath(end, zFirst: start.x == end.x);
            }
            finally { Find.DesignatorManager.Deselect(); }
        }

        static Thing PlanAt(IntVec3 c, Map map, TunnelEnd end)
        {
            var t = UndergroundRules.PortThingAt(c, map, out var e);
            return t != null && e == end && (t.def.IsBlueprint || t.def.IsFrame) ? t : null;
        }

        static bool PairPlanned(IntVec3 entrance, IntVec3 exit, Rot4 rot, Map map, out string detail)
        {
            var a = PlanAt(entrance, map, TunnelEnd.Entrance);
            var b = PlanAt(exit, map, TunnelEnd.Exit);
            detail = $"entrance plan {(a != null ? "yes" : "NO")} at {entrance}, exit plan {(b != null ? "yes" : "NO")} at {exit}";
            if (a == null || b == null) return false;
            var sa = (a as Blueprint_Build)?.stuffToUse;
            var sb = (b as Blueprint_Build)?.stuffToUse;
            detail += $", rot {a.Rotation.ToStringHuman()}/{b.Rotation.ToStringHuman()}, stuff {sa?.defName}/{sb?.defName}";
            return a.Rotation == rot && b.Rotation == rot && sa != null && sa == sb;
        }

        static void Refused(string name, IntVec3 first, IntVec3 second, string key, Map map)
        {
            bool placed;
            string reason;
            try { placed = Place(first, second, out reason); }
            catch (Exception ex) { Check(name, false, "EXCEPTION " + ex.Message); return; }
            string want = key.Translate(UndergroundRules.Props.maxBuried);
            bool nothing = UndergroundRules.PortThingAt(second, map, out _) == null || !second.InBounds(map) || key == "CB_UG_PortBlocked" || key == "CB_UG_RunsAlong";
            Check(name, !placed && reason == want && nothing, placed ? "PLACED" : $"refused \"{reason}\"");
        }

        [DebugAction(Cat, "UG: placement tests", allowedGameStates = AllowedGameStates.PlayingOnMap)]
        static void Run()
        {
            var map = Find.CurrentMap;
            var o = CB_UndergroundScenarios.ClearedArea(map, 28, 77);
            if (!o.IsValid) return;
            bool god = DebugSettings.godMode;
            DebugSettings.godMode = false;
            pass = total = 0;
            int row = 0;
            IntVec3 Row() => new IntVec3(o.x + 3, 0, o.z + 2 + 3 * row++);
            IntVec3 E(IntVec3 c, int dx, int dz = 0) => c + new IntVec3(dx, 0, dz);
            string d;
            try
            {
                foreach (int n in new[] { 1, 8, 16 })
                {
                    var c = Row();
                    bool placed = Place(c, E(c, n + 1), out _);
                    Check($"{n} buried", placed & PairPlanned(c, E(c, n + 1), Rot4.East, map, out d), d);
                }
                { var c = Row(); Refused("0 buried", c, E(c, 1), "CB_UG_TooShort", map); }
                { var c = Row(); Refused("17 buried", c, E(c, 18), "CB_UG_TooLong", map); }
                { var c = Row(); Refused("same cell twice", c, c, "CB_UG_TooShort", map); }
                {
                    var c = Row();
                    bool placed = Place(c, E(c, 3, 1), out _);
                    Check("mouse off the axis", placed & PairPlanned(c, E(c, 3), Rot4.East, map, out d), d);
                }
                {
                    var c = Row();
                    BeltGizmos.SpawnBelt(BeltGizmos.BeltDef, E(c, 4), Rot4.North, map, null);
                    Refused("port on a belt tile", c, E(c, 4), "CB_UG_PortBlocked", map);
                }
                {
                    var c = Row();
                    CB_PortScenarios.Building(map, "Wall", E(c, 4), Rot4.North);
                    Refused("port on a wall", c, E(c, 4), "CB_UG_PortBlocked", map);
                }
                {
                    var c = Row();
                    BeltGizmos.PlaceBeltBlueprint(BeltGizmos.BeltDef, E(c, 4), Rot4.North, map, null);
                    Refused("port on a belt blueprint", c, E(c, 4), "CB_UG_PortBlocked", map);
                }
                {
                    var c = Row();
                    CB_PortScenarios.Building(map, "Wall", E(c, 2), Rot4.North);
                    BeltGizmos.SpawnBelt(BeltGizmos.BeltDef, E(c, 3), Rot4.North, map, null);
                    GenSpawn.Spawn(ThingMaker.MakeThing(ThingDefOf.Granite), E(c, 4), map);
                    bool placed = Place(c, E(c, 6), out _);
                    Check("wall, belt and rock above the buried tiles", placed & PairPlanned(c, E(c, 6), Rot4.East, map, out d), d);
                }
                {
                    var c = Row();
                    Place(c, E(c, 6), out _);
                    bool placed = Place(E(c, 3, -1), E(c, 3, 1), out _);
                    Check("crossing at a right angle", placed & PairPlanned(E(c, 3, -1), E(c, 3, 1), Rot4.North, map, out d), d);
                }
                { var c = Row(); Place(c, E(c, 8), out _); Refused("inside another tunnel", E(c, 2), E(c, 5), "CB_UG_RunsAlong", map); }
                { var c = Row(); Place(E(c, 3), E(c, 6), out _); Refused("containing another tunnel", c, E(c, 9), "CB_UG_RunsAlong", map); }
                { var c = Row(); Place(E(c, 3), E(c, 8), out _); Refused("overlapping one end", c, E(c, 5), "CB_UG_RunsAlong", map); }
                { var c = Row(); Place(c, E(c, 6), out _); Refused("opposite direction on the same cells", E(c, 5), E(c, 1), "CB_UG_RunsAlong", map); }
                {
                    var c = Row();
                    Place(c, E(c, 4), out _);
                    bool placed = Place(E(c, 5), E(c, 8), out _);
                    Check("starting right after another exit", placed & PairPlanned(E(c, 5), E(c, 8), Rot4.East, map, out d)
                        & UndergroundRules.PartnerOf(PlanAt(c, map, TunnelEnd.Entrance), out int b1) == PlanAt(E(c, 4), map, TunnelEnd.Exit) & b1 == 3, d);
                }
                {
                    var edge = new IntVec3(0, 0, o.z + 5);
                    Refused("edge: first click on the map edge", edge, E(edge, 5), "CB_UG_PortBlocked", map);
                    var near = new IntVec3(map.Size.x - 3, 0, o.z + 5);
                    Refused("edge: exit beyond the map", near, new IntVec3(map.Size.x + 4, 0, o.z + 5), "CB_UG_PortBlocked", map);
                    // The same with an entrance cell that is certainly free, so the refusal can only come from the exit.
                    var free = Row();
                    string report;
                    try
                    {
                        bool freeOk = UndergroundRules.CanPlacePair(free, E(free, 6), Rot4.East, 5, map).Accepted;
                        var r = UndergroundRules.CanPlacePair(free, new IntVec3(map.Size.x + 2, 0, free.z), Rot4.East, 5, map);
                        report = $"free pair ok={freeOk}; off-map exit: {(r.Accepted ? "ACCEPTED" : r.Reason)}";
                        Check("edge: off-map exit refused by the exit cell", freeOk && !r.Accepted && r.Reason == "CB_UG_PortBlocked".Translate(), report);
                    }
                    catch (Exception ex) { Check("edge: off-map exit refused by the exit cell", false, "EXCEPTION " + ex.Message); }
                }
                {
                    var c = Row();
                    Place(E(c, 3), E(c, 6), out _);
                    var counts = BeltPath(E(c, 3, -1), E(c, 3, 1));
                    counts.TryGetValue(Designator_BeltPath.TileAction.Refused, out int refused);
                    Check("belt path across a planned entrance", refused == 1 && PairPlanned(E(c, 3), E(c, 6), Rot4.East, map, out d), $"refused={refused}");
                }
                {
                    var c = Row();
                    var port = CB_UndergroundScenarios.Port(map, TunnelEnd.Entrance, E(c, 3), Rot4.East);
                    CB_UndergroundScenarios.Port(map, TunnelEnd.Exit, E(c, 6), Rot4.East);
                    var counts = BeltPath(E(c, 3, -1), E(c, 3, 1));
                    counts.TryGetValue(Designator_BeltPath.TileAction.Refused, out int refused);
                    Check("belt path across a built entrance", refused == 1 && port.Spawned && port.Rotation == Rot4.East && port.Linked, $"refused={refused}");
                }
                {
                    var c = Row();
                    var port = CB_UndergroundScenarios.Port(map, TunnelEnd.Entrance, E(c, 3), Rot4.East);
                    CB_UndergroundScenarios.Port(map, TunnelEnd.Exit, E(c, 6), Rot4.East);
                    var counts = BeltPath(E(c, 1), E(c, 3));
                    counts.TryGetValue(Designator_BeltPath.TileAction.Skip, out int skip);
                    counts.TryGetValue(Designator_BeltPath.TileAction.Build, out int build);
                    Check("belt path along a built port", skip == 1 && build == 2 && port.Linked, $"skip={skip} build={build}");
                }
                {
                    var c = Row();
                    DebugSettings.godMode = true;
                    bool placed = Place(c, E(c, 5), out _);
                    DebugSettings.godMode = false;
                    var comp = MapComponent_Belts.For(map);
                    var a = comp.BeltAt(c) as Building_UndergroundPort;
                    var b = comp.BeltAt(E(c, 5)) as Building_UndergroundPort;
                    Check("god mode, 4 buried", placed && a != null && b != null && a.Linked && a.Buried == 4 && a.Stuff == b.Stuff,
                        $"built {(a != null)}/{(b != null)} linked={a?.Linked} buried={a?.Buried}");
                }
                {
                    // What the ghost and the price read-out would show for a pending start and the mouse 9 cells east.
                    var c = Row();
                    var des = Des();
                    Find.DesignatorManager.Select(des);
                    des.pendingStart = c;
                    var p = des.PairFor(E(c, 9));
                    var price = UndergroundRules.PairPrice(p.Buried);
                    Find.DesignatorManager.Deselect();
                    Log.Message($"[CB] UG ghost: ok={p.Report.Accepted} buried={p.Buried} steel={price.Steel} stuff={price.Stuff} work={price.Work:0}");
                }
            }
            finally { DebugSettings.godMode = god; }
            Log.Message($"[CB] UG placement: {pass}/{total} passed");
        }
    }
}
