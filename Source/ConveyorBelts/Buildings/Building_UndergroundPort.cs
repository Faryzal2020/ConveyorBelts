using System.Collections.Generic;
using System.Text;
using ConveyorBelts.Sim;
using RimWorld;
using Verse;

namespace ConveyorBelts
{
    /// <summary>
    /// One end of an underground belt: the entrance or the exit (by its def). It is a belt tile with its ports
    /// switched off, so it is part of the row it sits in; in the sim the linked entrance is a long tile whose front is
    /// the exit (BeltSim.Tunnels.cs). The two ports are one thing: whatever removes one removes the other.
    /// </summary>
    public class Building_UndergroundPort : Building_Belt
    {
        public TunnelEnd End => UndergroundRules.EndOf(def);

        public override bool Configurable => false;
        protected override bool FrontPortAllowed => End == TunnelEnd.Exit;

        /// <summary>The built partner, found by position; null while there is none.</summary>
        public Building_UndergroundPort Partner => Spawned ? UndergroundRules.PartnerOf(this, out _) as Building_UndergroundPort : null;

        /// <summary>The two ports are joined in the sim: items travel.</summary>
        public bool Linked => Spawned && MapComponent_Belts.For(Map).Sim.TryGetTunnelPartner(Position.ToCell(), out _);

        /// <summary>Buried tiles between the two ports; 0 while not linked.</summary>
        public int Buried => Spawned ? MapComponent_Belts.For(Map).Sim.BuriedTiles(Position.ToCell()) : 0;

        /// <summary>Work in the whole pair: both ports and every buried tile. A port alone: its own.</summary>
        public float PairWork
        {
            get
            {
                var p = UndergroundRules.Props;
                return Linked ? 2f * p.portWork + Buried * p.workPerTile : p.portWork;
            }
        }

        int lastBuried;   // the pair's length when it was last known (the link is undone before the refund is worked out)

        /// <summary>Told the pair's length by whatever is about to remove this port.</summary>
        internal void RememberBuried(int buried) { if (buried > 0) lastBuried = buried; }

        /// <summary>Buried tiles this port's refund counts (the entrance carries the tunnel's share).</summary>
        public int RefundBuried => Linked ? Buried : lastBuried > 0 ? lastBuried : UndergroundRules.BuriedFor(this);

        public override void SpawnSetup(Map map, bool respawningAfterLoad)
        {
            base.SpawnSetup(map, respawningAfterLoad);
            var sim = MapComponent_Belts.For(map).Sim;
            sim.SetTunnelEnd(Position.ToCell(), End);
            // Whichever port spawns second joins the two (also after a load, in either order).
            var partner = Partner;
            if (partner == null) return;
            var entrance = End == TunnelEnd.Entrance ? this : partner;
            var exit = End == TunnelEnd.Entrance ? partner : this;
            sim.LinkTunnel(entrance.Position.ToCell(), exit.Position.ToCell());
        }

        /// <summary>An entrance hands on only into its tunnel: nothing ever leaves it over the ground.</summary>
        internal override void HandleEnd(long handle)
        {
            if (End == TunnelEnd.Exit) base.HandleEnd(handle);
        }

        /// <summary>Stacks of this pair that nobody can see: in the tunnel or under either cover.</summary>
        public int HiddenStacks
        {
            get
            {
                if (!Spawned) return 0;
                var sim = MapComponent_Belts.For(Map).Sim;
                var cell = Position.ToCell();
                int n = CountHidden(sim, cell);
                if (sim.TryGetTunnelPartner(cell, out var other)) n += CountHidden(sim, other);
                return n;
            }
        }

        static int CountHidden(BeltSim sim, Cell c)
        {
            int n = 0;
            foreach (var it in sim.ItemsAt(c))
                if (!sim.IsVisible(c, it)) n++;
            return n;
        }

        protected override void AppendBeltInspect(StringBuilder sb, MapComponent_Belts comp)
        {
            base.AppendBeltInspect(sb, comp);
            sb.AppendLine();
            if (!Linked) { sb.Append("CB_UndergroundNoPartner".Translate()); return; }
            string state = (comp.Sim.IsLineRunning(comp.Sim.LineIdAt(Position.ToCell())) ? "CB_Running" : "CB_Stopped").Translate();
            sb.Append("CB_UndergroundInspect".Translate(Buried, HiddenStacks, state));
        }

        /// <summary>Selected: a line to the other end, whose cell is outlined (the only time the connection shows).</summary>
        public override void DrawExtraSelectionOverlays()
        {
            base.DrawExtraSelectionOverlays();
            var partner = UndergroundRules.PartnerOf(this, out _);
            if (partner == null) return;
            GenDraw.DrawLineBetween(this.TrueCenter(), partner.TrueCenter());
            GenDraw.DrawFieldEdges(new List<IntVec3> { partner.Position });
        }

        public override void Destroy(DestroyMode mode = DestroyMode.Vanish)
        {
            if (!Spawned || UndergroundRules.RemovingPair) { base.Destroy(mode); return; }
            var comp = MapComponent_Belts.For(Map);
            // The other half in whatever form it has: a finished port, or still a blueprint or frame.
            var partner = UndergroundRules.PartnerOf(this, out int length);
            RememberBuried(length);   // the refund is worked out after the link is gone
            (partner as Building_UndergroundPort)?.RememberBuried(length);
            var here = Position;
            var cell = here.ToCell();
            if (comp != null && comp.Sim.TryGetTunnelPartner(cell, out var other))
            {
                // The buried items come up before the tunnel goes: beside this port when it is being deconstructed
                // (the colonist is here), otherwise at whichever end each one is nearer to.
                var entrance = End == TunnelEnd.Entrance ? here : other.ToIntVec3();
                var exit = End == TunnelEnd.Entrance ? other.ToIntVec3() : here;
                int n = comp.Sim.BuriedTiles(cell);
                var buried = new List<BeltItem>();
                comp.Sim.UnlinkTunnel(cell, buried);
                var one = new List<BeltItem>(1);
                foreach (var it in buried)
                {
                    var at = mode == DestroyMode.Deconstruct ? here : it.Progress - 1f < n / 2f ? entrance : exit;
                    one.Clear();
                    one.Add(it);
                    comp.DropItems(at, one);
                }
            }
            UndergroundRules.RemovingPair = true;
            try
            {
                base.Destroy(mode);
                // A finished partner goes the same way; a planned one is cancelled (what it holds is given back whole).
                if (partner != null && !partner.Destroyed)
                    partner.Destroy(partner is Building_UndergroundPort ? mode : DestroyMode.Cancel);
            }
            finally { UndergroundRules.RemovingPair = false; }
        }
    }
}
