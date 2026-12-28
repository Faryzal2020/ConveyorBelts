using ConveyorBelts.Sim;
using UnityEngine;
using Verse;

namespace ConveyorBelts
{
    /// <summary>
    /// Draws the belts (they are not in the map mesh), their ports and the items riding them, every frame, from
    /// MapComponentDraw. A tile is two quads on the same spot: a tail set and a head set, each "end" or "mid" by its
    /// neighbour in the row. An open port is another quad on top, turned to its side; the tail port is a still one.
    /// </summary>
    public static class BeltRenderer
    {
        static readonly float BeltY = AltitudeLayer.FloorEmplacement.AltitudeFor();
        static readonly float PortY = AltitudeLayer.ItemImportant.AltitudeFor();
        static readonly Quaternion[] Quats =
        {
            Quaternion.AngleAxis(0f, Vector3.up), Quaternion.AngleAxis(90f, Vector3.up),
            Quaternion.AngleAxis(180f, Vector3.up), Quaternion.AngleAxis(270f, Vector3.up),
        };

        /// <summary>What one tile shows right now: which sets, which frame, which ports and their arm frames.</summary>
        public struct TilePlan
        {
            public Dir Dir;
            public bool TailMid, HeadMid;
            public int Frame;
            /// <summary>Bit per PortSide (front, left, right) that is drawn.</summary>
            public int Ports;
            /// <summary>Bit per PortSide drawn from the input set (the others use the output set).</summary>
            public int Inputs;
            /// <summary>The tail is a port: its still frame is drawn.</summary>
            public bool TailPort;
            /// <summary>An underground port: only its open belt half is drawn, with the cover on the other half.</summary>
            public TunnelEnd Tunnel;
            public int ArmFront, ArmLeft, ArmRight;
            public int ArmFrame(PortSide s) => s == PortSide.Left ? ArmLeft : s == PortSide.Right ? ArmRight : ArmFront;
        }

        public static TilePlan PlanFor(MapComponent_Belts comp, Building_Belt b, int now)
        {
            var sim = comp.Sim;
            var cell = b.Position.ToCell();
            var dir = b.Rotation.ToDir();
            int line = sim.LineIdAt(cell);
            var plan = new TilePlan
            {
                Dir = dir,
                // "mid" = the row carries on: the neighbour is a belt heading the same way.
                TailMid = sim.TryGetBelt(cell.Step(dir.Opposite()), out var rd) && rd == dir,
                HeadMid = sim.TryGetBelt(cell.Step(dir), out var fd) && fd == dir,
                Frame = sim.IsLineRunning(line) ? comp.BeltFrame(sim.LineTier(line)) : 0,
                Tunnel = sim.TunnelEndAt(cell),
            };
            if (b.OpenPortCount == 0) return plan;
            plan.TailPort = b.TailPortActive;
            for (var side = PortSide.Front; side <= PortSide.Right; side++)
            {
                var p = b.Port(side);
                if (side == PortSide.Front ? !b.FrontPortActive : p.Mode == PortMode.Disabled) continue;
                plan.Ports |= 1 << (int)side;
                bool input = side != PortSide.Front && p.Mode == PortMode.Input;
                if (input) plan.Inputs |= 1 << (int)side;
                int f = BeltAnim.ArmFrame(now - p.CycleStart, p.CycleTicks, (input ? BeltTextures.PortInput : BeltTextures.PortOutput).Length);
                if (side == PortSide.Left) plan.ArmLeft = f; else if (side == PortSide.Right) plan.ArmRight = f; else plan.ArmFront = f;
            }
            return plan;
        }

        /// <summary>Returns the number of items drawn (in view and not fogged).</summary>
        public static int Draw(MapComponent_Belts comp)
        {
            if (comp.map != Find.CurrentMap) return 0;
            var belts = comp.AllBelts;
            if (belts.Count == 0) return 0;
            var view = Find.CameraDriver.CurrentViewRect.ExpandedBy(1);
            var fog = comp.map.fogGrid;
            var sim = comp.Sim;
            int now = Find.TickManager.TicksGame;
            var mesh = MeshPool.plane10;

            for (int i = 0; i < belts.Count; i++)
            {
                var b = belts[i];
                var c = b.Position;
                if (!view.Contains(c) || fog.IsFogged(c)) continue;
                var plan = PlanFor(comp, b, now);
                var pos = c.ToVector3Shifted();
                var q = Quats[(int)plan.Dir];
                // An underground port shows one belt half: the tail on an entrance, the head on an exit.
                if (plan.Tunnel != TunnelEnd.Exit)
                {
                    pos.y = BeltY;
                    GenDraw.DrawMeshNowOrLater(mesh, pos, q, (plan.TailMid ? BeltTextures.TailMid : BeltTextures.TailEnd)[plan.Frame], drawNow: false);
                }
                if (plan.Tunnel != TunnelEnd.Entrance)
                {
                    pos.y = BeltY + 0.002f;
                    GenDraw.DrawMeshNowOrLater(mesh, pos, q, (plan.HeadMid ? BeltTextures.HeadMid : BeltTextures.HeadEnd)[plan.Frame], drawNow: false);
                }
                pos.y = PortY;
                // The cover sits above the items, so one sliding in or out is hidden by it.
                if (plan.Tunnel != TunnelEnd.None)
                    GenDraw.DrawMeshNowOrLater(mesh, pos, q, (plan.Tunnel == TunnelEnd.Entrance ? BeltTextures.UndergroundEntrance : BeltTextures.UndergroundExit)[0], drawNow: false);

                if (plan.Ports == 0 && !plan.TailPort) continue;
                if (plan.TailPort) GenDraw.DrawMeshNowOrLater(mesh, pos, q, BeltTextures.PortTail[0], drawNow: false);
                for (var side = PortSide.Front; side <= PortSide.Right; side++)
                    if ((plan.Ports & (1 << (int)side)) != 0)
                    {
                        var set = (plan.Inputs & (1 << (int)side)) != 0 ? BeltTextures.PortInput : BeltTextures.PortOutput;
                        GenDraw.DrawMeshNowOrLater(mesh, pos, Quats[(int)side.ToDir(plan.Dir)], set[plan.ArmFrame(side)], drawNow: false);
                    }
            }

            if (comp.Store.Count == 0) return 0;
            int drawn = 0;
            float y = AltitudeLayer.Item.AltitudeFor();
            foreach (var (cell, item) in sim.AllItems())
            {
                if (!sim.IsVisible(cell, item)) continue;   // underground, or under a port's cover
                var c = cell.ToIntVec3();
                if (!view.Contains(c) || fog.IsFogged(c)) continue;
                if (!sim.TryGetBelt(cell, out var dir)) continue;
                var t = comp.Store.Get(item.Handle);
                if (t == null) continue;
                var (dx, dz) = BeltSim.LocalPos(item.EnteredFrom, dir, item.Progress);
                var pos = c.ToVector3Shifted();
                t.DrawNowAt(new Vector3(pos.x + dx, y, pos.z + dz));
                drawn++;
            }
            return drawn;
        }
    }
}
