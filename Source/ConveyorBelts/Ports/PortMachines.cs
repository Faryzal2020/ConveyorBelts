using RimWorld;
using Verse;

namespace ConveyorBelts
{
    /// <summary>
    /// The buildings a belt opens a port for by itself (a side in auto, or the head): a building that takes items or
    /// gives them. Narrower than what a port set by hand works with (PushTargets / PullSources): no zones, no loose
    /// items, no belts, and no construction frames (ports would blink open and shut beside every building site).
    /// </summary>
    public static class PortMachines
    {
        static bool Candidate(Thing t) => t is Building && !(t is Frame) && !(t is Building_Belt);

        /// <summary>A building on the cell that takes items: storage, a fuel user, a fermenting barrel, a grave.</summary>
        public static bool Takes(IntVec3 cell, Map map)
        {
            if (map == null || !cell.InBounds(map)) return false;
            var list = map.thingGrid.ThingsListAt(cell);
            for (int i = 0; i < list.Count; i++)
            {
                var t = list[i];
                if (!Candidate(t)) continue;
                if (t is ISlotGroupParent) return true;
                if (t is IHaulDestination && t is IThingHolder) return true;
                foreach (var a in PushAdapters.All)
                    if (a.Applies(t)) return true;
            }
            return false;
        }

        /// <summary>A building on the cell that gives items: storage, a container, a machine with a finished product.</summary>
        public static bool Gives(IntVec3 cell, Map map)
        {
            if (map == null || !cell.InBounds(map)) return false;
            var list = map.thingGrid.ThingsListAt(cell);
            for (int i = 0; i < list.Count; i++)
            {
                var t = list[i];
                if (!Candidate(t)) continue;
                if (t is ISlotGroupParent) return true;
                if (PullSources.IsContainer((Building)t)) return true;
                if (ProductAdapters.For(t) != null) return true;
            }
            return false;
        }
    }
}
