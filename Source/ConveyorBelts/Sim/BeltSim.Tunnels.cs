using System.Collections.Generic;

namespace ConveyorBelts.Sim
{
    /// <summary>What an underground port tile is to its tunnel.</summary>
    public enum TunnelEnd : byte { None = 0, Entrance = 1, Exit = 2 }

    /// <summary>
    /// Underground tunnels. The buried stretch is not a set of cells: a linked entrance is one tile that is
    /// 1 + n tiles long (item progress runs 0..length on it) and whose front is the exit instead of the next cell.
    /// Nothing is stored for the cells in between, so whatever is above them cannot collide with the tunnel.
    /// A port tile takes items only from its rear, and none while it has no partner.
    /// </summary>
    public sealed partial class BeltSim
    {
        /// <summary>The tile's length in tiles: 1 + buried for a linked entrance, 1 for everything else.</summary>
        static float LenOf(BeltCell b) => b.End == TunnelEnd.Entrance && b.Linked ? 1f + b.Buried : 1f;

        /// <summary>How many stacks the tile holds.</summary>
        static int CapacityOf(BeltCell b) => ItemsPerTile * (b.End == TunnelEnd.Entrance && b.Linked ? 1 + b.Buried : 1);

        /// <summary>The cell this tile hands its front item to.</summary>
        static Cell FrontOf(Cell c, BeltCell b) => b.End == TunnelEnd.Entrance && b.Linked ? b.Partner : c.Step(b.Dir);

        /// <summary>The cell this tile is fed from in its row.</summary>
        static Cell RearOf(Cell c, BeltCell b) => b.End == TunnelEnd.Exit && b.Linked ? b.Partner : c.Step(b.Dir.Opposite());

        /// <summary>May an item enter this tile from that side? A port tile: only from its rear, and only once linked.</summary>
        static bool Accepts(BeltCell b, Dir fromSide)
            => b.End == TunnelEnd.None || (b.Linked && fromSide == b.Dir.Opposite());

        /// <summary>May the host put an item on this tile from that side (TryInsert)? An exit is fed by its tunnel only.</summary>
        static bool AcceptsInsert(BeltCell b, Dir fromSide) => b.End != TunnelEnd.Exit && Accepts(b, fromSide);

        /// <summary>An entrance without a partner never hands its front item on.</summary>
        static bool Sealed(BeltCell b) => b.End == TunnelEnd.Entrance && !b.Linked;

        /// <summary>Marks an existing belt as a port tile (unlinked). Ignored on a linked end.</summary>
        public void SetTunnelEnd(Cell c, TunnelEnd end)
        {
            if (!Belts.TryGetValue(c, out var b) || b.Linked) return;
            b.End = end;
            linesDirty = true;
        }

        /// <summary>
        /// Joins an entrance and an exit: both must be belts marked as such, unlinked, heading the same way, with the
        /// exit two or more steps ahead of the entrance in that direction. False (and no change) otherwise.
        /// </summary>
        public bool LinkTunnel(Cell entrance, Cell exit)
        {
            if (!Belts.TryGetValue(entrance, out var eb) || !Belts.TryGetValue(exit, out var xb)) return false;
            if (eb.End != TunnelEnd.Entrance || xb.End != TunnelEnd.Exit || eb.Linked || xb.Linked || eb.Dir != xb.Dir) return false;
            var (ox, oz) = eb.Dir.Offset();
            int dx = exit.X - entrance.X, dz = exit.Z - entrance.Z;
            int k = ox != 0 ? dx * ox : dz * oz;   // offsets are ±1: multiplying divides
            if (k < 2 || dx != ox * k || dz != oz * k) return false;
            eb.Linked = xb.Linked = true;
            eb.Buried = xb.Buried = k - 1;
            eb.Partner = exit;
            xb.Partner = entrance;
            linesDirty = true;
            return true;
        }

        /// <summary>
        /// Undoes a link, given either end. The entrance's items that were underground (progress past its own tile)
        /// are removed into buried, front first; with a null list they are discarded. No-op when not linked.
        /// </summary>
        public void UnlinkTunnel(Cell end, List<BeltItem> buried)
        {
            if (!Belts.TryGetValue(end, out var b) || !b.Linked) return;
            var eb = b.End == TunnelEnd.Entrance ? b : Belts[b.Partner];
            var xb = b.End == TunnelEnd.Entrance ? Belts[b.Partner] : b;
            int n = 0;
            while (n < eb.Items.Count && eb.Items[n].Progress > 1f + Eps) n++;   // items are kept front first
            if (n > 0)
            {
                if (buried != null) for (int i = 0; i < n; i++) buried.Add(eb.Items[i]);
                eb.Items.RemoveRange(0, n);
            }
            eb.Linked = xb.Linked = false;
            eb.Buried = xb.Buried = 0;
            linesDirty = true;
        }

        /// <summary>Buried tiles of the linked pair this cell is an end of, else 0.</summary>
        public int BuriedTiles(Cell c) => Belts.TryGetValue(c, out var b) && b.Linked ? b.Buried : 0;

        public bool TryGetTunnelPartner(Cell c, out Cell partner)
        {
            if (Belts.TryGetValue(c, out var b) && b.Linked) { partner = b.Partner; return true; }
            partner = default; return false;
        }

        /// <summary>Kind of port tile on the cell (None for a plain belt or no belt).</summary>
        public TunnelEnd TunnelEndAt(Cell c) => Belts.TryGetValue(c, out var b) ? b.End : TunnelEnd.None;

        /// <summary>
        /// Is the item on an open half of its tile? On an entrance only the first half is open, on an exit only the
        /// second; everything else is open. What is not visible is not drawn and cannot be taken by hand.
        /// </summary>
        public bool IsVisible(Cell c, BeltItem item)
        {
            if (!Belts.TryGetValue(c, out var b)) return true;
            if (b.End == TunnelEnd.Entrance) return item.Progress < Center;
            if (b.End == TunnelEnd.Exit) return item.Progress >= Center;
            return true;
        }
    }
}
