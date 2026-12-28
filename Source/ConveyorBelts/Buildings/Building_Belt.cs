using System.Collections.Generic;
using System.Text;
using ConveyorBelts.Sim;
using RimWorld;
using Verse;

namespace ConveyorBelts
{
    /// <summary>
    /// One belt tile. It has a tail (where items come in) and a head (where they leave), and four ports that are
    /// settings of the tile: front, left, right and back (the tail) (see Building_Belt.Ports.cs for what they do). The tile is drawn by
    /// BeltRenderer, not by the map mesh.
    /// </summary>
    public partial class Building_Belt : Building, IPortTabOwner
    {
        BeltPort front = new BeltPort(false), left = new BeltPort(true), right = new BeltPort(true), back = new BeltPort(true);

        /// <summary>
        /// False on underground ports: no side or tail ports ever open, the direction is fixed, and there are no Config,
        /// Copy or Paste commands.
        /// </summary>
        public virtual bool Configurable => true;

        /// <summary>May the head become a front port when it faces a machine?</summary>
        protected virtual bool FrontPortAllowed => true;

        public BeltPort Port(PortSide s) => s == PortSide.Left ? left : s == PortSide.Right ? right : s == PortSide.Back ? back : front;

        /// <summary>The map direction the given side of this belt faces.</summary>
        public Dir DirOf(PortSide s) => s.ToDir(Rotation.ToDir());

        /// <summary>The cell next to the belt on the given side.</summary>
        public IntVec3 CellOf(PortSide s) => Position + DirOf(s).ToRot4().FacingCell;

        public override void SpawnSetup(Map map, bool respawningAfterLoad)
        {
            base.SpawnSetup(map, respawningAfterLoad);
            var comp = MapComponent_Belts.For(map);
            comp.Sim.AddBelt(Position.ToCell(), Rotation.ToDir());
            comp.RegisterBelt(this);
            OnSpawned(respawningAfterLoad);
        }

        public override void DeSpawn(DestroyMode mode = DestroyMode.Vanish)
        {
            var map = Map;
            var cell = Position;
            var rot = Rotation;
            var comp = MapComponent_Belts.For(map);
            List<BeltItem> dropped = null;
            if (comp != null)
            {
                dropped = new List<BeltItem>();
                comp.UnregisterBelt(this);
                comp.Sim.RemoveBelt(cell.ToCell(), dropped);
            }
            base.DeSpawn(mode);
            if (dropped != null && dropped.Count > 0) comp.DropItems(cell, dropped);
            RefreshAround(comp, cell);   // the belts beside this one now face something else
            RefreshRow(comp, cell, rot);
        }

        /// <summary>Turns the belt in place: its items stay on the tile and every port stays on its side.</summary>
        public void SetDirection(Rot4 rot)
        {
            if (!Configurable || Rotation == rot) return;
            var old = Rotation;
            Rotation = rot;
            if (!Spawned) return;
            MapComponent_Belts.For(Map)?.Sim.SetBelt(Position.ToCell(), rot.ToDir());
            OnTurned(old);
        }

        public override IEnumerable<Gizmo> GetGizmos()
        {
            foreach (var g in base.GetGizmos()) yield return g;
            foreach (var g in BeltGizmos.For(this)) yield return g;
        }

        public override string GetInspectString()
        {
            var sb = new StringBuilder(base.GetInspectString());
            var comp = MapComponent_Belts.For(Map);
            if (comp != null) AppendBeltInspect(sb, comp);
            return sb.ToString();
        }

        /// <summary>The row's length and state and the items on this tile (only those in the open: see BeltSim.IsVisible).</summary>
        protected virtual void AppendBeltInspect(StringBuilder sb, MapComponent_Belts comp)
        {
            var cell = Position.ToCell();
            int line = comp.Sim.LineIdAt(cell);
            int tiles = comp.Sim.LineTiles(line);
            string state = (comp.Sim.IsLineRunning(line) ? "CB_Running" : "CB_Stopped").Translate();

            var items = new StringBuilder();
            foreach (var it in comp.Sim.ItemsAt(cell))
            {
                if (!comp.Sim.IsVisible(cell, it)) continue;
                if (items.Length > 0) items.Append(", ");
                var t = comp.Store.Get(it.Handle);
                items.Append(t != null ? t.Label : "?");
                if (Prefs.DevMode) items.Append(" (").Append(it.Progress.ToString("0.00")).Append(')');
            }
            if (items.Length == 0) items.Append("CB_None".Translate());

            if (sb.Length > 0) sb.AppendLine();
            sb.Append("CB_BeltInspect".Translate(tiles, state, items.ToString()));
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Deep.Look(ref front, "portFront");
            Scribe_Deep.Look(ref left, "portLeft");
            Scribe_Deep.Look(ref right, "portRight");
            Scribe_Deep.Look(ref back, "portBack");
            if (Scribe.mode == LoadSaveMode.PostLoadInit)
            {
                front ??= new BeltPort(false);
                left ??= new BeltPort(true);
                right ??= new BeltPort(true);
                back ??= new BeltPort(true);   // v2 saves have none
            }
        }
    }
}
