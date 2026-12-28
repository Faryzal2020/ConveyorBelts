using System.Collections.Generic;

namespace ConveyorBelts.Sim
{
    /// <summary>
    /// What ports need from the simulation. The sim knows nothing about machines: it stops items at a tile's centre
    /// when asked (the gate), lists them, and lets the host take them, release them or put one on the centre.
    /// </summary>
    public sealed partial class BeltSim
    {
        const float Center = 0.5f;

        readonly List<(Cell Cell, long Handle)> gateWaiting = new List<(Cell, long)>();

        /// <summary>
        /// Filled by each Tick: items stopped at the centre of a gated tile on a running line (listed again on every
        /// tick they sit there). The host takes them (TryRemoveItem) or lets them go (ReleaseGate) after the tick.
        /// </summary>
        public IReadOnlyList<(Cell Cell, long Handle)> GateWaiting => gateWaiting;

        /// <summary>With the gate on, an item that has not been released never passes the tile's centre.</summary>
        public void SetGate(Cell c, bool on)
        {
            if (Belts.TryGetValue(c, out var b)) b.Gate = on;
        }

        /// <summary>Lets a stopped item carry on to the head.</summary>
        public void ReleaseGate(Cell c, long handle)
        {
            if (!Belts.TryGetValue(c, out var b)) return;
            for (int i = 0; i < b.Items.Count; i++)
                if (b.Items[i].Handle == handle)
                {
                    var it = b.Items[i];
                    it.Cleared = true;
                    b.Items[i] = it;
                    return;
                }
        }

        /// <summary>When on, the host's MayLeaveFront is asked before the tile's front item is handed to the next belt.</summary>
        public void SetFrontFiltered(Cell c, bool on)
        {
            if (Belts.TryGetValue(c, out var b)) b.FrontFiltered = on;
        }

        /// <summary>
        /// While on, items behind the centre stay a full gap away from it, so the item an input is bringing still fits
        /// when its arm arrives. Items at or past the centre are not affected.
        /// </summary>
        public void SetCenterReserved(Cell c, bool on)
        {
            if (Belts.TryGetValue(c, out var b)) b.CenterReserved = on;
        }

        /// <summary>The centre is free: fewer than two items, none within the minimum gap of the centre.</summary>
        public bool CanInsertCenter(Cell c)
        {
            if (!Belts.TryGetValue(c, out var b) || b.End != TunnelEnd.None || b.Items.Count >= ItemsPerTile) return false;
            for (int i = 0; i < b.Items.Count; i++)
            {
                float d = b.Items[i].Progress - Center;
                if ((d < 0f ? -d : d) < MinGap - Eps) return false;
            }
            return true;
        }

        /// <summary>Puts a stack on the tile's centre (a side input's hand-over). It is not offered to this tile's gate.</summary>
        public bool TryInsertCenter(Cell c, Dir fromSide, long handle, int count)
        {
            EnsureDrivers();
            if (count <= 0 || !CanInsertCenter(c)) return false;
            var b = Belts[c];
            if (count > SpecOf(b).MaxStack) return false;
            InsertSorted(b, new BeltItem { Handle = handle, Count = count, Progress = Center, EnteredFrom = fromSide, Cleared = true });
            return true;
        }

        /// <summary>Keeps the tile's items front (highest progress) first.</summary>
        static void InsertSorted(BeltCell b, BeltItem item)
        {
            int i = 0;
            while (i < b.Items.Count && b.Items[i].Progress >= item.Progress) i++;
            b.Items.Insert(i, item);
        }
    }
}
