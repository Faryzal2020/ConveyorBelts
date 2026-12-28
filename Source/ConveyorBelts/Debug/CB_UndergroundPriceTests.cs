using System;
using System.Collections.Generic;
using System.Linq;
using ConveyorBelts.Sim;
using HarmonyLib;
using LudeonTK;
using RimWorld;
using Verse;
using Verse.AI;

namespace ConveyorBelts
{
    /// <summary>
    /// Test-only: the per-pair price (blueprint, frame, refund), the work figures, and "a port never stands alone",
    /// one case per strip of a cleared area, PASS / FAIL per case. Plus a pair for the colonists to build.
    /// </summary>
    public static class CB_UndergroundPriceTests
    {
        const string Cat = "Conveyor Belts";

        static int pass, total;

        static void Check(string name, bool ok, string detail = "")
        {
            total++;
            if (ok) pass++;
            Log.Message($"[CB] UG price {(ok ? "PASS" : "FAIL")} {name}{(detail.Length > 0 ? ": " + detail : "")}");
        }

        static int Count(List<ThingDefCountClass> cost, ThingDef def) => cost?.Where(c => c.thingDef == def).Sum(c => c.count) ?? 0;

        static float BlueprintWork(Blueprint_Build bp) => (float)AccessTools.Property(typeof(Blueprint_Build), "WorkTotal").GetValue(bp);

        /// <summary>What a deconstruction job on this building would need (JobDriver_Deconstruct.TotalNeededWork).</summary>
        static float DeconstructWork(Thing building)
        {
            var driver = new JobDriver_Deconstruct { job = JobMaker.MakeJob(JobDefOf.Deconstruct, building) };
            return (float)AccessTools.Property(typeof(JobDriver_Deconstruct), "TotalNeededWork").GetValue(driver);
        }

        static Thing Plan(IntVec3 c, Map map)
        {
            var t = UndergroundRules.PortThingAt(c, map, out _);
            return t != null && (t.def.IsBlueprint || t.def.IsFrame) ? t : null;
        }

        static Building_UndergroundPort Built(IntVec3 c, Map map) => MapComponent_Belts.For(map).BeltAt(c) as Building_UndergroundPort;

        static Pawn Worker(Map map) => map.mapPawns.FreeColonistsSpawned.First();

        static Frame ToFrame(IntVec3 c, Map map)
        {
            var bp = Plan(c, map) as Blueprint_Build;
            if (bp == null) return null;
            bp.TryReplaceWithSolidThing(Worker(map), out var created, out _);
            return created as Frame;
        }

        static void Build(IntVec3 c, Map map)
        {
            var frame = Plan(c, map) as Frame ?? ToFrame(c, map);
            frame?.CompleteConstruction(Worker(map));
        }

        static int Errors() => Log.Messages.Count(m => m.type == LogMessageType.Error);

        static int Loose(IntVec3 near, Map map, ThingDef def)
        {
            int n = 0;
            foreach (var c in GenRadial.RadialCellsAround(near, 1.9f, true))
                if (c.InBounds(map))
                    foreach (var t in c.GetThingList(map))
                        if (t.def == def) n += t.stackCount;
            return n;
        }

        static string Cost(Thing plan, ThingDef stuff, out int steel, out int blocks, out float work)
        {
            var list = (plan as IConstructible)?.TotalMaterialCost();
            steel = Count(list, ThingDefOf.Steel);
            blocks = Count(list, stuff);
            work = plan is Frame f ? f.WorkToBuild : plan is Blueprint_Build bp ? BlueprintWork(bp) : -1f;
            return $"{steel} steel / {blocks} blocks / {work:0} work";
        }

        [DebugAction(Cat, "UG: price tests", allowedGameStates = AllowedGameStates.PlayingOnMap)]
        static void Run()
        {
            var map = Find.CurrentMap;
            var o = CB_UndergroundScenarios.ClearedArea(map, 26, 62);
            if (!o.IsValid) return;
            bool god = DebugSettings.godMode;
            DebugSettings.godMode = false;
            pass = total = 0;
            int row = 0;
            IntVec3 Row() => new IntVec3(o.x + 3, 0, o.z + 2 + 3 * row++);
            IntVec3 E(IntVec3 c, int dx) => c + new IntVec3(dx, 0, 0);
            var stuff = GenStuff.DefaultStuffFor(UndergroundRules.EntranceDef);
            bool Pair(IntVec3 c, int buried) => CB_UndergroundPlacementTests.Place(c, E(c, buried + 1), out _);
            void BuiltPair(IntVec3 c, int buried)
            {
                CB_UndergroundScenarios.Port(map, TunnelEnd.Entrance, c, Rot4.East);
                CB_UndergroundScenarios.Port(map, TunnelEnd.Exit, E(c, buried + 1), Rot4.East);
            }
            try
            {
                foreach (var (n, steel, blocks, work) in new[] { (8, 42, 37, 1500f), (1, 14, 9, 450f), (16, 74, 69, 2700f) })
                {
                    var c = Row();
                    Pair(c, n);
                    string a = Cost(Plan(c, map), stuff, out int s1, out int b1, out float w1);
                    string b = Cost(Plan(E(c, n + 1), map), stuff, out int s2, out int b2, out float w2);
                    Check($"blueprints, {n} buried", s1 == steel && b1 == blocks && w1 == work && s2 == 10 && b2 == 5 && w2 == 300f, $"entrance {a}; exit {b}");
                }
                {
                    var c = Row();
                    Pair(c, 8);
                    var frame = ToFrame(c, map);
                    string a = Cost(frame, stuff, out int s1, out int b1, out float w1);
                    Check("mixed: entrance frame, exit blueprint", s1 == 42 && b1 == 37 && w1 == 1500f, a);
                    Build(E(c, 9), map);
                    string b = Cost(frame, stuff, out s1, out b1, out w1);
                    Check("mixed: entrance frame, exit built", Built(E(c, 9), map) != null && s1 == 42 && b1 == 37 && w1 == 1500f, b);
                }
                {
                    float w = UndergroundRules.EntranceDef.GetStatValueAbstract(StatDefOf.WorkToBuild, ThingDefOf.BlocksGranite);
                    Check("port work ignores the stone", w == 300f, $"{w:0}");
                }
                foreach (var (n, work) in new[] { (8, 1800f), (16, 3000f) })
                {
                    var c = Row();
                    BuiltPair(c, n);
                    var a = Built(c, map);
                    var b = Built(E(c, n + 1), map);
                    float wa = a.GetStatValue(StatDefOf.WorkToBuild), wb = b.GetStatValue(StatDefOf.WorkToBuild);
                    float da = DeconstructWork(a), db = DeconstructWork(b);
                    var ca = a.CostListAdjusted();
                    var cb = b.CostListAdjusted();
                    int share = n * 4;
                    Check($"built pair, {n} buried", wa == work && wb == work && da == work && db == work
                        && Count(ca, ThingDefOf.Steel) == 10 + share && Count(ca, a.Stuff) == 5 + share && Count(cb, ThingDefOf.Steel) == 10 && Count(cb, b.Stuff) == 5,
                        $"work {wa:0}/{wb:0}, deconstruct {da:0}/{db:0}, refund list entrance {Count(ca, ThingDefOf.Steel)}/{Count(ca, a.Stuff)} exit {Count(cb, ThingDefOf.Steel)}/{Count(cb, b.Stuff)}");
                }
                {
                    var c = Row();
                    Pair(c, 4);
                    Plan(c, map).Destroy(DestroyMode.Cancel);
                    Check("cancel the entrance blueprint", Plan(c, map) == null && Plan(E(c, 5), map) == null);
                }
                {
                    var c = Row();
                    Pair(c, 4);
                    Plan(E(c, 5), map).Destroy(DestroyMode.Cancel);
                    Check("cancel the exit blueprint", Plan(c, map) == null && Plan(E(c, 5), map) == null);
                }
                {
                    var c = Row();
                    Pair(c, 4);
                    var frame = ToFrame(c, map);
                    var steel = ThingMaker.MakeThing(ThingDefOf.Steel);
                    steel.stackCount = 20;
                    frame.resourceContainer.TryAdd(steel);
                    Plan(E(c, 5), map).Destroy(DestroyMode.Cancel);
                    int loose = Loose(c, map, ThingDefOf.Steel);
                    Check("cancel the exit blueprint, entrance a frame holding 20 steel", Plan(c, map) == null && loose == 20, $"frame {(Plan(c, map) == null ? "gone" : "STILL THERE")}, {loose} steel loose");
                }
                {
                    var c = Row();
                    Pair(c, 4);
                    Build(E(c, 5), map);
                    bool built = Built(E(c, 5), map) != null;
                    Plan(c, map).Destroy(DestroyMode.Cancel);
                    int s = Loose(E(c, 5), map, ThingDefOf.Steel), b = Loose(E(c, 5), map, stuff);
                    Check("cancel the entrance blueprint, exit built", built && Built(E(c, 5), map) == null && s == 10 && b == 5, $"exit {(Built(E(c, 5), map) == null ? "gone" : "STILL THERE")}, {s} steel / {b} blocks loose");
                }
                {
                    var c = Row();
                    Pair(c, 4);
                    ToFrame(c, map).FailConstruction(Worker(map));
                    Check("a failed construction is not a removal", Plan(c, map) is Blueprint_Build && Plan(E(c, 5), map) != null,
                        $"entrance {Plan(c, map)?.GetType().Name ?? "none"}, exit {Plan(E(c, 5), map)?.GetType().Name ?? "none"}");
                }
                {
                    var c = Row();
                    BuiltPair(c, 8);
                    Built(E(c, 9), map).Destroy(DestroyMode.Deconstruct);
                    int s1 = Loose(c, map, ThingDefOf.Steel), b1 = Loose(c, map, stuff), s2 = Loose(E(c, 9), map, ThingDefOf.Steel), b2 = Loose(E(c, 9), map, stuff);
                    Check("deconstruct the exit of a built pair, 8 buried", Built(c, map) == null && Built(E(c, 9), map) == null
                        && s1 == 21 && (b1 == 18 || b1 == 19) && s2 == 5 && (b2 == 2 || b2 == 3),
                        $"beside the entrance {s1} steel / {b1} blocks, beside the exit {s2} / {b2}");
                }
                {
                    // A finished entrance whose exit is still only planned: it paid for the tunnel, and it never stands alone.
                    var c = Row();
                    Pair(c, 4);
                    Build(c, map);
                    bool built = Built(c, map) != null;
                    Built(c, map)?.Destroy(DestroyMode.Deconstruct);
                    int s = Loose(c, map, ThingDefOf.Steel), b = Loose(c, map, stuff);
                    Check("deconstruct a built entrance whose exit is a blueprint", built && Plan(E(c, 5), map) == null && s == 13 && (b == 10 || b == 11),
                        $"exit plan {(Plan(E(c, 5), map) == null ? "gone" : "STILL THERE")}, beside the entrance {s} steel / {b} blocks (of 26 / 21)");
                }
                {
                    var c = Row();
                    Pair(c, 4);
                    var frame = ToFrame(c, map);
                    var steel = ThingMaker.MakeThing(ThingDefOf.Steel);
                    steel.stackCount = 20;
                    frame.resourceContainer.TryAdd(steel);
                    Build(E(c, 5), map);
                    bool built = Built(E(c, 5), map) != null;
                    Built(E(c, 5), map)?.Destroy(DestroyMode.Deconstruct);
                    int s1 = Loose(c, map, ThingDefOf.Steel), s2 = Loose(E(c, 5), map, ThingDefOf.Steel);
                    Check("deconstruct a built exit whose entrance is a frame holding 20 steel", built && Plan(c, map) == null && s1 == 20 && s2 == 5,
                        $"entrance frame {(Plan(c, map) == null ? "gone" : "STILL THERE")}, {s1} steel beside it, {s2} beside the exit");
                }
                {
                    // Both halves selected and cancelled together: the game runs the command once per selected thing.
                    var c = Row();
                    Pair(c, 4);
                    var a = Plan(c, map);
                    var b = Plan(E(c, 5), map);
                    int before = Errors();
                    var cancel = Find.ReverseDesignatorDatabase.Get<Designator_Cancel>();
                    cancel.DesignateThing(a);
                    cancel.DesignateThing(b);
                    int errors = Errors() - before;
                    Check("cancel both blueprints together", a.Destroyed && b.Destroyed && errors == 0, $"{errors} error(s) logged");
                }
                {
                    var c = Row();
                    BuiltPair(c, 4);
                    var a = Built(c, map);
                    var b = Built(E(c, 5), map);
                    int before = Errors();
                    DebugSettings.godMode = true;
                    var decon = Find.ReverseDesignatorDatabase.Get<Designator_Deconstruct>();
                    decon.DesignateThing(a);
                    decon.DesignateThing(b);
                    DebugSettings.godMode = false;
                    int errors = Errors() - before;
                    Check("god-mode deconstruct both ports together", a.Destroyed && b.Destroyed && errors == 0, $"{errors} error(s) logged");
                }
            }
            catch (Exception ex) { Check("no exception", false, ex.ToString()); }
            finally { DebugSettings.godMode = god; }
            Log.Message($"[CB] UG price: {pass}/{total} passed");
        }

        static IntVec3 colonyOrigin = IntVec3.Invalid;

        /// <summary>A 3-buried pair planned between two short rows, with steel and blocks beside it, for the colonists to build.</summary>
        [DebugAction(Cat, "UG: colonist build setup", allowedGameStates = AllowedGameStates.PlayingOnMap)]
        static void ColonistSetup()
        {
            var map = Find.CurrentMap;
            var o = colonyOrigin = CB_UndergroundScenarios.ClearedArea(map, 18, 9);
            if (!o.IsValid) return;
            bool god = DebugSettings.godMode;
            DebugSettings.godMode = false;
            var s = new IntVec3(o.x + 3, 0, o.z + 4);
            CB_PortScenarios.Line(map, s, 3);
            bool placed = CB_UndergroundPlacementTests.Place(s + new IntVec3(3, 0, 0), s + new IntVec3(7, 0, 0), out string why);
            for (int i = 8; i <= 10; i++) BeltGizmos.SpawnBelt(BeltGizmos.BeltDef, s + new IntVec3(i, 0, 0), Rot4.East, map, null);
            CB_PortScenarios.Put(map, s + new IntVec3(3, 0, -3), ThingDefOf.Steel, 60);
            CB_PortScenarios.Put(map, s + new IntVec3(5, 0, -3), ThingDefOf.BlocksGranite, 40);
            foreach (var pawn in map.mapPawns.FreeColonistsSpawned)
                if (pawn.drafter != null) pawn.drafter.Drafted = false;
            DebugSettings.godMode = god;
            Log.Message($"[CB] UG colonist build: pair {(placed ? "planned" : "REFUSED " + why)} at {s + new IntVec3(3, 0, 0)} .. {s + new IntVec3(7, 0, 0)}; 60 steel and 40 granite blocks beside it");
        }

        [DebugAction(Cat, "UG: colonist build report", allowedGameStates = AllowedGameStates.PlayingOnMap)]
        static void ColonistReport()
        {
            var map = Find.CurrentMap;
            if (!colonyOrigin.IsValid) { Log.Warning("[CB] UG no colonist build set up"); return; }
            var s = new IntVec3(colonyOrigin.x + 3, 0, colonyOrigin.z + 4);
            string State(IntVec3 c)
            {
                var t = UndergroundRules.PortThingAt(c, map, out _);
                if (t == null) return "none";
                if (t is Frame f) return $"frame({f.resourceContainer.Sum(x => x.stackCount)} delivered, work left {f.WorkLeft:0})";
                return t.def.IsBlueprint ? "blueprint" : "built";
            }
            int steel = 0, blocks = 0;
            foreach (var c in new CellRect(colonyOrigin.x, colonyOrigin.z, 18, 9))
                foreach (var t in c.GetThingList(map))
                {
                    if (t.def == ThingDefOf.Steel) steel += t.stackCount;
                    if (t.def == ThingDefOf.BlocksGranite) blocks += t.stackCount;
                }
            var entrance = Built(s + new IntVec3(3, 0, 0), map);
            var comp = MapComponent_Belts.For(map);
            int onBelts = comp.Sim.AllItems().Count();
            Log.Message($"[CB] UG colonist build, tick {Find.TickManager.TicksGame}: entrance {State(s + new IntVec3(3, 0, 0))}, exit {State(s + new IntVec3(7, 0, 0))}, "
                + $"linked={entrance?.Linked ?? false}, loose in the area: {steel} steel / {blocks} blocks, belt items on the map: {onBelts}"
                + (entrance != null ? $", deconstruct work {DeconstructWork(entrance):0}" : ""));
        }

        /// <summary>One stack of 10 steel at the start of the colonist-built row.</summary>
        [DebugAction(Cat, "UG: colonist seed", allowedGameStates = AllowedGameStates.PlayingOnMap)]
        static void ColonistSeed()
        {
            var map = Find.CurrentMap;
            if (!colonyOrigin.IsValid) { Log.Warning("[CB] UG no colonist build set up"); return; }
            var s = new IntVec3(colonyOrigin.x + 3, 0, colonyOrigin.z + 4);
            bool ok = CB_UndergroundScenarios.SeedAt(MapComponent_Belts.For(map), s, 0f, ThingDefOf.Steel, 10);
            Log.Message($"[CB] UG colonist seed: Steel x10 on {s}: {(ok ? "ok" : "REFUSED")}");
        }

        /// <summary>Where the seeded stack is: on which belt tile, or loose after the row's end.</summary>
        [DebugAction(Cat, "UG: colonist flow report", allowedGameStates = AllowedGameStates.PlayingOnMap)]
        static void ColonistFlow()
        {
            var map = Find.CurrentMap;
            if (!colonyOrigin.IsValid) { Log.Warning("[CB] UG no colonist build set up"); return; }
            var s = new IntVec3(colonyOrigin.x + 3, 0, colonyOrigin.z + 4);
            var comp = MapComponent_Belts.For(map);
            var parts = new List<string>();
            for (int i = 0; i <= 11; i++)
            {
                var c = s + new IntVec3(i, 0, 0);
                foreach (var it in comp.Sim.ItemsAt(c.ToCell()))
                    parts.Add($"x{it.Count} tile{i} p={it.Progress:0.00}{(comp.Sim.IsVisible(c.ToCell(), it) ? "" : " buried")}");
                foreach (var t in c.GetThingList(map))
                    if (t.def == ThingDefOf.Steel) parts.Add($"Steel x{t.stackCount} ground@{i}");
            }
            Log.Message($"[CB] UG colonist flow, tick {Find.TickManager.TicksGame}: {(parts.Count == 0 ? "nothing" : string.Join(", ", parts))}");
        }

        [DebugAction(Cat, "UG: colonist deconstruct exit", allowedGameStates = AllowedGameStates.PlayingOnMap)]
        static void ColonistDeconstruct()
        {
            var map = Find.CurrentMap;
            if (!colonyOrigin.IsValid) { Log.Warning("[CB] UG no colonist build set up"); return; }
            var exit = Built(new IntVec3(colonyOrigin.x + 10, 0, colonyOrigin.z + 4), map);
            if (exit == null) { Log.Warning("[CB] UG the exit is not built"); return; }
            map.designationManager.AddDesignation(new Designation(exit, DesignationDefOf.Deconstruct));
            Log.Message($"[CB] UG colonist build: exit designated for deconstruction");
        }
    }
}
