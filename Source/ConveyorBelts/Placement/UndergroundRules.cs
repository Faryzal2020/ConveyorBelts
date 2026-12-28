using System.Collections.Generic;
using ConveyorBelts.Sim;
using RimWorld;
using Verse;

namespace ConveyorBelts
{
    /// <summary>
    /// What makes two underground ports a pair. A pair is never stored: it is found by position. Tunnels may not run
    /// along each other, so the first port on its axis ahead of an entrance (behind an exit) is its partner or nothing is.
    /// "Port thing" means a built port or a blueprint or frame of one.
    /// </summary>
    public static class UndergroundRules
    {
        static ThingDef entranceDef, exitDef;
        static UndergroundExtension props;

        public static ThingDef EntranceDef => entranceDef ??= DefDatabase<ThingDef>.GetNamed("CB_UndergroundEntrance");
        public static ThingDef ExitDef => exitDef ??= DefDatabase<ThingDef>.GetNamed("CB_UndergroundExit");

        /// <summary>The pair's numbers (from the entrance def).</summary>
        public static UndergroundExtension Props => props ??= EntranceDef.GetModExtension<UndergroundExtension>() ?? new UndergroundExtension();

        /// <summary>True while one half of a pair is taking the other with it: stops the removal from recursing.</summary>
        public static bool RemovingPair;

        /// <summary>Which end this buildable is; None for anything that is not an underground port def.</summary>
        public static TunnelEnd EndOf(BuildableDef def)
            => (def as ThingDef)?.GetModExtension<UndergroundExtension>()?.end ?? TunnelEnd.None;

        /// <summary>Which end this thing is or will be (a built port, or a blueprint or frame of one).</summary>
        public static TunnelEnd EndOfThing(Thing t) => t == null ? TunnelEnd.None : EndOf(GenConstruct.BuiltDefOf(t.def));

        /// <summary>The port thing on the cell, or null.</summary>
        public static Thing PortThingAt(IntVec3 c, Map map, out TunnelEnd end)
        {
            end = TunnelEnd.None;
            if (map == null || !c.InBounds(map)) return null;
            var list = c.GetThingList(map);
            for (int i = 0; i < list.Count; i++)
            {
                end = EndOfThing(list[i]);
                if (end != TunnelEnd.None) return list[i];
            }
            return null;
        }

        /// <summary>
        /// The partner of a port of kind end at cell, facing rot: walking forward from an entrance (backward from an
        /// exit), the first port thing on this axis decides. It is the partner when it is the other kind, faces the
        /// same way and at least one cell lies between; otherwise there is none.
        /// </summary>
        public static Thing PartnerOf(IntVec3 cell, Rot4 rot, TunnelEnd end, Map map, out int buried)
        {
            buried = 0;
            if (end == TunnelEnd.None || map == null) return null;
            var step = end == TunnelEnd.Entrance ? rot.FacingCell : -rot.FacingCell;
            var want = end == TunnelEnd.Entrance ? TunnelEnd.Exit : TunnelEnd.Entrance;
            int max = Props.maxBuried + 1;
            var c = cell;
            for (int k = 1; k <= max; k++)
            {
                c += step;
                if (!c.InBounds(map)) return null;
                var t = PortThingAt(c, map, out var e);
                if (t == null || t.Rotation.IsHorizontal != rot.IsHorizontal) continue;
                if (e != want || t.Rotation != rot || k < 2) return null;
                buried = k - 1;
                return t;
            }
            return null;
        }

        /// <summary>
        /// May a pair be placed here? Refusals in order: too short, too long, a port cell that is not free, running
        /// along another tunnel. Anything may be above the buried cells.
        /// </summary>
        public static AcceptanceReport CanPlacePair(IntVec3 entrance, IntVec3 exit, Rot4 rot, int buried, Map map)
        {
            if (buried < 1) return new AcceptanceReport("CB_UG_TooShort".Translate());
            if (buried > Props.maxBuried) return new AcceptanceReport("CB_UG_TooLong".Translate(Props.maxBuried));
            if (!PortCellFree(EntranceDef, entrance, rot, map) || !PortCellFree(ExitDef, exit, rot, map))
                return new AcceptanceReport("CB_UG_PortBlocked".Translate());
            if (RunsAlong(entrance, exit, rot, buried, map)) return new AcceptanceReport("CB_UG_RunsAlong".Translate());
            return AcceptanceReport.WasAccepted;
        }

        /// <summary>A port goes where a belt tile could go, and never onto a belt, a port or a plan for either.</summary>
        static bool PortCellFree(ThingDef def, IntVec3 c, Rot4 rot, Map map)
            => c.InBounds(map) && !BeltCellRules.HasBeltOrPlan(c, map) && !BeltCellRules.HasBlockerForBelt(c, map)
               && GenConstruct.CanPlaceBlueprintAt(def, c, rot, map, godMode: false, ignoreEdgeArea: DebugSettings.godMode).Accepted;

        /// <summary>
        /// Tunnels may cross at right angles but never share a cell along the same axis (either direction): that is
        /// what lets a partner be found by position.
        /// </summary>
        static bool RunsAlong(IntVec3 entrance, IntVec3 exit, Rot4 rot, int buried, Map map)
        {
            var step = rot.FacingCell;
            // A port on this axis anywhere on the new tunnel's cells: another tunnel starts or ends inside it.
            var c = entrance;
            for (int i = 0; i <= buried + 1; i++, c += step)
            {
                var t = PortThingAt(c, map, out _);
                if (t != null && t.Rotation.IsHorizontal == rot.IsHorizontal) return true;
            }
            // Or another tunnel on this axis reaches over one of the new ends.
            return Covers(entrance, -step, rot, map) || Covers(exit, step, rot, map);
        }

        /// <summary>Walking outward from an end: does the first port on this axis belong to a tunnel that comes back over the end?</summary>
        static bool Covers(IntVec3 end, IntVec3 outward, Rot4 rot, Map map)
        {
            var c = end;
            for (int k = 1; k <= Props.maxBuried + 1; k++)
            {
                c += outward;
                if (!c.InBounds(map)) return false;
                var t = PortThingAt(c, map, out _);
                if (t == null || t.Rotation.IsHorizontal != rot.IsHorizontal) continue;
                var partner = PartnerOf(t, out _);
                if (partner == null) return false;
                var d = partner.Position - t.Position;
                return d.x * outward.x + d.z * outward.z < 0;
            }
            return false;
        }

        /// <summary>The whole pair's price: both ports plus every buried tile.</summary>
        public static (int Steel, int Stuff, float Work) PairPrice(int buried)
        {
            var p = Props;
            int n = buried < 0 ? 0 : buried;
            return (Steel(EntranceDef) + Steel(ExitDef) + n * p.steelPerTile,
                    EntranceDef.costStuffCount + ExitDef.costStuffCount + n * p.stuffPerTile,
                    2f * p.portWork + n * p.workPerTile);
        }

        static int Steel(ThingDef def)
        {
            if (def.costList != null)
                foreach (var c in def.costList)
                    if (c.thingDef == ThingDefOf.Steel) return c.count;
            return 0;
        }

        /// <summary>
        /// Buried tiles charged to this port thing: for an entrance in any form (blueprint, frame, building), the
        /// distance to its partner in any form; 0 for an exit and for an entrance with no partner.
        /// </summary>
        public static int BuriedFor(Thing portThing)
        {
            if (portThing == null || !portThing.Spawned || EndOfThing(portThing) != TunnelEnd.Entrance) return 0;
            return PartnerOf(portThing, out int buried) != null ? buried : 0;
        }

        static readonly Dictionary<(List<ThingDefCountClass>, ThingDef, int), List<ThingDefCountClass>> shareCache
            = new Dictionary<(List<ThingDefCountClass>, ThingDef, int), List<ThingDefCountClass>>();

        /// <summary>
        /// cost plus the tunnel's share for that many buried tiles (steel, and the stone the port is made of), as a
        /// new list: the game caches the list passed in, so it is never changed. One list is kept per input.
        /// </summary>
        public static List<ThingDefCountClass> WithTunnelShare(List<ThingDefCountClass> cost, ThingDef stuff, int buried)
        {
            if (cost == null || buried <= 0) return cost;
            var key = (cost, stuff, buried);
            if (shareCache.TryGetValue(key, out var cached)) return cached;
            var p = Props;
            var list = new List<ThingDefCountClass>(cost.Count + 2);
            bool steelDone = false, stuffDone = stuff == null;
            foreach (var c in cost)
            {
                int n = c.count;
                if (c.thingDef == ThingDefOf.Steel) { n += buried * p.steelPerTile; steelDone = true; }
                if (c.thingDef == stuff) { n += buried * p.stuffPerTile; stuffDone = true; }
                list.Add(new ThingDefCountClass(c.thingDef, n));
            }
            if (!steelDone && p.steelPerTile > 0) list.Add(new ThingDefCountClass(ThingDefOf.Steel, buried * p.steelPerTile));
            if (!stuffDone && p.stuffPerTile > 0) list.Add(new ThingDefCountClass(stuff, buried * p.stuffPerTile));
            shareCache[key] = list;
            return list;
        }

        public static Thing PartnerOf(Thing port, out int buried)
        {
            buried = 0;
            if (port == null || !port.Spawned) return null;
            return PartnerOf(port.Position, port.Rotation, EndOfThing(port), port.Map, out buried);
        }
    }
}
