using System.Collections.Generic;

namespace ConveyorBelts.Sim
{
    public sealed partial class BeltSim
    {
        public const float Eps = 1e-4f;

        internal sealed class BeltCell
        {
            public Dir Dir;
            public int PortCount;    // open ports on this tile (motor power)
            public bool Gate;        // stop unreleased items at the centre
            public bool FrontFiltered;   // ask the host before handing the front item on
            public bool CenterReserved;  // an input is about to put an item on the centre: hold the ones behind it back
            public readonly List<BeltItem> Items = new List<BeltItem>(2);
            public int LineId = -1;
            public Dir LastFrom;   // round-robin cursor for merging inputs (valid when HasLast)
            public bool HasLast;
            public int AdvStamp;     // tick number this tile last advanced
            public bool Visiting;    // scratch for ordered advance
            public TunnelEnd End;    // an underground port tile (BeltSim.Tunnels.cs)
            public bool Linked;      // the port has its partner
            public int Buried;       // buried tiles of the linked pair (both ends)
            public Cell Partner;     // the other end, valid when Linked
        }

        readonly IBeltHost host;
        internal readonly Dictionary<Cell, BeltCell> Belts = new Dictionary<Cell, BeltCell>();

        public BeltSim(IBeltHost host) { this.host = host; }

        public bool RequireMotors { get; set; } = true;
        public int BeltCount => Belts.Count;

        public void AddBelt(Cell c, Dir dir) => SetBelt(c, dir);

        /// <summary>Adds the belt, or turns the one already there (its items and port flags stay).</summary>
        public void SetBelt(Cell c, Dir dir)
        {
            if (Belts.TryGetValue(c, out var b)) b.Dir = dir;
            else Belts[c] = new BeltCell { Dir = dir };
            linesDirty = true;
        }

        public void RemoveBelt(Cell c, List<BeltItem> dropped)
        {
            if (!Belts.TryGetValue(c, out var b)) return;
            if (b.Linked) UnlinkTunnel(c, dropped);   // a tunnel never outlives one of its ends
            if (dropped != null) dropped.AddRange(b.Items);
            Belts.Remove(c);
            linesDirty = true;
        }

        public bool TryGetBelt(Cell c, out Dir dir)
        {
            if (Belts.TryGetValue(c, out var b)) { dir = b.Dir; return true; }
            dir = default; return false;
        }
    }
}
