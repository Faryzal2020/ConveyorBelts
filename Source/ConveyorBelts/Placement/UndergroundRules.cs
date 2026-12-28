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

        public static Thing PartnerOf(Thing port, out int buried)
        {
            buried = 0;
            if (port == null || !port.Spawned) return null;
            return PartnerOf(port.Position, port.Rotation, EndOfThing(port), port.Map, out buried);
        }
    }
}
