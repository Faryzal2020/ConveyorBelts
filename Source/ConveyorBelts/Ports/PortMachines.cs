using RimWorld;
using Verse;

namespace ConveyorBelts
{
    /// <summary>
    /// What the mod can do with a building, as far as opening a port by itself goes (a side in auto, the head, the
    /// tail): put items in (Takes) or take them out (Gives). Narrower than what a port set by hand works with
    /// (PushTargets / PullSources): no zones, no loose items, no belts, and no construction frames (ports would blink
    /// open and shut beside every building site). The role a building plays is MachineRoles' business.
    /// </summary>
    public static class PortMachines
    {
        /// <summary>A building a belt may open a port for: not a frame, not a belt.</summary>
        public static bool Candidate(Thing t) => t is Building && !(t is Frame) && !(t is Building_Belt);

        /// <summary>The mod can put items into it: storage, a fuel user, a fermenting barrel, a grave.</summary>
        public static bool Takes(Thing t)
        {
            if (!Candidate(t)) return false;
            if (t is ISlotGroupParent) return true;
            if (t is IHaulDestination && t is IThingHolder) return true;
            foreach (var a in PushAdapters.All)
                if (a.Applies(t)) return true;
            return false;
        }

        /// <summary>The mod can take items out of it: storage, a container, a machine with a finished product.</summary>
        public static bool Gives(Thing t)
        {
            if (!Candidate(t)) return false;
            return t is ISlotGroupParent || PullSources.IsContainer((Building)t) || ProductAdapters.For(t) != null;
        }

        /// <summary>A building on the cell that takes items.</summary>
        public static bool Takes(IntVec3 cell, Map map)
        {
            if (map == null || !cell.InBounds(map)) return false;
            var list = map.thingGrid.ThingsListAt(cell);
            for (int i = 0; i < list.Count; i++)
                if (Takes(list[i])) return true;
            return false;
        }

        /// <summary>A building on the cell that gives items.</summary>
        public static bool Gives(IntVec3 cell, Map map)
        {
            if (map == null || !cell.InBounds(map)) return false;
            var list = map.thingGrid.ThingsListAt(cell);
            for (int i = 0; i < list.Count; i++)
                if (Gives(list[i])) return true;
            return false;
        }
    }
}
