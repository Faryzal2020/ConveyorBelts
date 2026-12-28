using System.Collections.Generic;
using ConveyorBelts.Sim;
using RimWorld;
using UnityEngine;
using Verse;

namespace ConveyorBelts
{
    /// <summary>
    /// What the belt's ports do (design §3, §4). All of it runs from MapComponent_Belts after Sim.Tick, never inside it.
    /// Every hand-over happens at the tile centre and needs the line running. Nothing is ever held: what a target
    /// refuses goes straight back where it came from.
    /// </summary>
    public partial class Building_Belt
    {
        /// <summary>An idle input looks at its source again after this many ticks.</summary>
        const int IdleRetryTicks = 30;

        bool frontMachine;   // cached: no belt in front, and a building there that takes items
        bool tailMachine;    // cached: no belt behind, and a producer or storage there the mod can pull from
        bool preferRight;    // two side outputs wanting the same item take turns

        MapComponent_Belts Comp => MapComponent_Belts.For(Map);

        /// <summary>The head faces a machine: it is a port, and pushes into the machine.</summary>
        public bool FrontPortActive => frontMachine;

        /// <summary>The tail has a producer or storage behind it: it is an input port (static, no arm).</summary>
        public bool TailPortActive => tailMachine;

        /// <summary>Ports that are open on this tile (each costs the line's motor power).</summary>
        public int OpenPortCount
            => (left.Mode != PortMode.Disabled ? 1 : 0) + (right.Mode != PortMode.Disabled ? 1 : 0) + (frontMachine ? 1 : 0) + (tailMachine ? 1 : 0);

        void OnSpawned(bool respawningAfterLoad)
        {
            // After a load the neighbours spawn in no particular order: everything is looked at once on the first tick.
            if (respawningAfterLoad) { Comp.RefreshAllBeltsSoon(); return; }
            RefreshNeighbours();
            RefreshAround(Comp, Position);
            RefreshRow(Comp, Position, Rotation);
        }

        void OnTurned(Rot4 oldRot)
        {
            RefreshNeighbours();
            var comp = Comp;
            RefreshAround(comp, Position);
            RefreshRow(comp, Position, oldRot);     // the row it left
            RefreshRow(comp, Position, Rotation);   // the row it joined
        }

        /// <summary>A run never needs to be followed further than this: no building is this wide.</summary>
        const int MaxRun = 16;

        bool Faces(PortSide side, Thing machine)
        {
            var c = CellOf(side);
            return c.InBounds(Map) && Map.thingGrid.ThingsListAt(c).Contains(machine);
        }

        /// <summary>
        /// The run this tile belongs to: the consecutive tiles of its row (same direction) whose same side faces the
        /// same building. index is this tile's place in it, counted from the upstream end.
        /// </summary>
        void RunAlong(PortSide side, Thing machine, out int index, out int count)
        {
            var comp = Comp;
            var step = Rotation.FacingCell;
            int before = 0, after = 0;
            for (var c = Position - step; before < MaxRun; c -= step, before++)
            {
                var b = comp.BeltAt(c);
                if (b == null || b.Rotation != Rotation || !b.Faces(side, machine)) break;
            }
            for (var c = Position + step; after < MaxRun; c += step, after++)
            {
                var b = comp.BeltAt(c);
                if (b == null || b.Rotation != Rotation || !b.Faces(side, machine)) break;
            }
            index = before;
            count = before + 1 + after;
        }

        /// <summary>
        /// Tells the belts of the row through pos (heading rot) that the row changed, so runs along a building decide
        /// their ports again. pos itself is not refreshed.
        /// </summary>
        internal static void RefreshRow(MapComponent_Belts comp, IntVec3 pos, Rot4 rot)
        {
            if (comp == null) return;
            var step = rot.FacingCell;
            for (int sign = -1; sign <= 1; sign += 2)
            {
                var c = pos + step * sign;
                for (int i = 0; i < MaxRun; i++, c += step * sign)
                {
                    var b = comp.BeltAt(c);
                    if (b == null || b.Rotation != rot) break;
                    b.RefreshNeighbours();
                }
            }
        }

        /// <summary>Tells the belts next to pos that what is beside them changed.</summary>
        internal static void RefreshAround(MapComponent_Belts comp, IntVec3 pos)
        {
            if (comp == null) return;
            for (int d = 0; d < 4; d++) comp.BeltAt(pos + new Rot4(d).FacingCell)?.RefreshNeighbours();
        }

        /// <summary>
        /// Looks at the three cells the ports face: sides still in auto take the mode their neighbour calls for, and the
        /// head becomes a port when it faces a machine. Called when the belt is built or turned and when a building next
        /// to it appears or goes.
        /// </summary>
        public void RefreshNeighbours()
        {
            if (!Spawned) return;
            var map = Map;
            for (var side = PortSide.Left; side <= PortSide.Right; side++)
            {
                var p = Port(side);
                if (!p.Auto) continue;
                var info = MachineRoles.At(CellOf(side), map, out var machine);
                var mode = PortMode.Disabled;
                if (machine != null)
                {
                    RunAlong(side, machine, out int index, out int count);
                    mode = PortRules.AutoSideMode(info, index, count);
                }
                if (mode != p.Mode) { p.Mode = mode; p.InputPending = false; }
                // Untouched filter: everything for a pure producer or consumer, nothing for storage and "both".
                p.Whitelist = !PortRules.AutoAllowsAll(info.Role);
            }
            var f = CellOf(PortSide.Front);
            frontMachine = f.InBounds(map) && Comp.BeltAt(f) == null && PortMachines.Takes(f, map);

            // The tail: a port when what is behind gives items (a producer, storage, or a "both" that gives).
            var bc = CellOf(PortSide.Back);
            var behind = MachineRoles.At(bc, map, out var source);
            tailMachine = source != null && Comp.BeltAt(bc) == null && PortMachines.Gives(source)
                          && (behind.Role == MachineRole.Producer || behind.Role == MachineRole.Storage || behind.Role == MachineRole.Both);
            if (back.Auto) back.Whitelist = !PortRules.AutoAllowsAll(tailMachine ? behind.Role : MachineRole.None);
            PushSimFlags();
        }

        /// <summary>The player sets a side's mode: from now on it no longer follows its neighbour.</summary>
        public void SetMode(PortSide side, PortMode mode)
        {
            if (side == PortSide.Front || side == PortSide.Back) return;   // the head is always an output, the tail an input
            var p = Port(side);
            p.Mode = mode;
            p.Auto = false;
            p.InputPending = false;
            if (Spawned) PushSimFlags();
        }

        /// <summary>A port's filter or whitelist switch was changed by the player.</summary>
        public void Notify_PortEdited(PortSide side)
        {
            if (side != PortSide.Front) Port(side).Auto = false;
            if (Spawned) PushSimFlags();
        }

        void PushSimFlags()
        {
            var comp = Comp;
            if (comp == null) return;
            var sim = comp.Sim;
            var c = Position.ToCell();
            sim.SetGate(c, left.Mode == PortMode.Output || right.Mode == PortMode.Output || frontMachine);
            sim.SetFrontFiltered(c, !front.AllowsEverything);
            sim.SetPortCount(c, OpenPortCount);
            sim.SetCenterReserved(c, left.InputPending || right.InputPending);
            comp.SetHasInputs(this, left.Mode == PortMode.Input || right.Mode == PortMode.Input || tailMachine);
        }

        int CycleTicks()
        {
            var sim = Comp.Sim;
            return BeltAnim.CycleTicks(Tiers.Get(sim.LineTier(sim.LineIdAt(Position.ToCell()))).TilesPerTick);
        }

        /// <summary>
        /// What the port on that side currently faces, for the Config tab: "Belt", a building, a zone, "Ground" for an
        /// open head; null for nothing.
        /// </summary>
        public string Sees(PortSide side)
        {
            if (!Spawned) return null;
            var map = Map;
            var cell = CellOf(side);
            if (!cell.InBounds(map)) return null;
            var dir = DirOf(side);
            if (side == PortSide.Back) return tailMachine ? PullSources.Describe(cell, map, dir.Opposite()) : null;
            if (side == PortSide.Front)
            {
                if (Comp.Sim.TryGetBelt(cell.ToCell(), out var d)) return d != dir.Opposite() ? PullSources.BeltLabel : null;
                if (frontMachine) return PushTargets.Describe(cell, map, dir);
                return cell.Walkable(map) ? (string)"CB_Ground".Translate() : null;
            }
            switch (Port(side).Mode)
            {
                case PortMode.Input: return PullSources.Describe(cell, map, dir.Opposite());
                case PortMode.Output: return PushTargets.Describe(cell, map, dir);
                default: return PushTargets.Describe(cell, map, dir) ?? PullSources.Describe(cell, map, dir.Opposite());
            }
        }

        // ---- outputs ----

        ExitState SideExit(PortSide side, Thing thing, int now, out object target, out int room)
        {
            target = null;
            room = 0;
            var p = Port(side);
            if (p.Mode != PortMode.Output) return default;
            bool allows = p.Allows(thing);
            if (allows) room = PushTargets.Room(CellOf(side), Map, DirOf(side), thing, out target);
            return new ExitState(true, allows, room > 0, !p.ArmBusy(now));
        }

        /// <summary>An item is stopped at this tile's centre: a side output or the front port takes it, it waits, or it goes on.</summary>
        internal void HandleGate(long handle)
        {
            var comp = Comp;
            var thing = comp.Store.Get(handle);
            if (thing == null) return;   // destroyed (rotted away): the map component drops its sim item
            int now = Find.TickManager.TicksGame;

            var l = SideExit(PortSide.Left, thing, now, out var leftTarget, out int leftRoom);
            var r = SideExit(PortSide.Right, thing, now, out var rightTarget, out int rightRoom);
            bool frontAllows = front.Allows(thing);
            object frontTarget = null;
            int frontRoom = 0;
            if (frontMachine && frontAllows)
                frontRoom = PushTargets.Room(CellOf(PortSide.Front), Map, DirOf(PortSide.Front), thing, out frontTarget);
            var f = new ExitState(false, frontAllows, frontRoom > 0, !front.ArmBusy(now));

            switch (PortRules.Decide(l, r, frontMachine, f, preferRight))
            {
                case GateDecision.Release:
                    comp.Sim.ReleaseGate(Position.ToCell(), handle);
                    break;
                case GateDecision.TakeLeft:
                    Push(PortSide.Left, handle, thing, leftRoom, leftTarget, now);
                    preferRight = true;
                    break;
                case GateDecision.TakeRight:
                    Push(PortSide.Right, handle, thing, rightRoom, rightTarget, now);
                    preferRight = false;
                    break;
                case GateDecision.TakeFront:
                    Push(PortSide.Front, handle, thing, frontRoom, frontTarget, now);
                    break;
            }
        }

        /// <summary>
        /// An item waits at the head with no belt in front. A front port takes it (it came in through an input on this
        /// tile, or was already here when the machine was built); otherwise it is put on the cell in front.
        /// </summary>
        internal void HandleEnd(long handle)
        {
            var comp = Comp;
            var thing = comp.Store.Get(handle);
            if (thing == null || !front.Allows(thing)) return;
            var map = Map;
            var cell = CellOf(PortSide.Front);
            int now = Find.TickManager.TicksGame;

            if (comp.PerfVoidEnds.Count > 0 && comp.PerfVoidEnds.Contains(cell))
            {
                comp.TakeFromBelt(Position, handle)?.Destroy();
                return;
            }
            if (frontMachine)
            {
                if (front.ArmBusy(now)) return;
                int room = PushTargets.Room(cell, map, DirOf(PortSide.Front), thing, out var target);
                if (room > 0) Push(PortSide.Front, handle, thing, room, target, now);
                return;
            }
            // The ground: only a cell a pawn could walk on, and only as much as fits there now.
            if (!cell.InBounds(map) || !cell.Walkable(map)) return;
            int n = Mathf.Min(thing.stackCount, GroundRoom(cell, map, thing));
            if (n <= 0) return;
            var item = FindItem(handle);
            var part = comp.TakeFromBelt(Position, handle, n);
            if (part == null) return;
            GenPlace.TryPlaceThing(part, cell, map, ThingPlaceMode.Direct);
            if (Leftover(part) > 0) PutBack(handle, item, part);
        }

        /// <summary>How many of thing the cell takes: room in the stacks it merges with plus the cell's free item slots.</summary>
        static int GroundRoom(IntVec3 cell, Map map, Thing thing)
        {
            var list = map.thingGrid.ThingsListAt(cell);
            int items = 0, room = 0;
            for (int i = 0; i < list.Count; i++)
            {
                var t = list[i];
                if (t.def.category != ThingCategory.Item) continue;
                items++;
                if (t.CanStackWith(thing)) room += Mathf.Max(0, t.def.stackLimit - t.stackCount);
            }
            return room + Mathf.Max(0, cell.GetMaxItemsAllowedInCell(map) - items) * thing.def.stackLimit;
        }

        BeltItem FindItem(long handle)
        {
            var items = Comp.Sim.ItemsAt(Position.ToCell());
            for (int i = 0; i < items.Count; i++)
                if (items[i].Handle == handle) return items[i];
            return default;
        }

        /// <summary>Moves as much of the belt item as the target takes into it and starts that port's arm.</summary>
        void Push(PortSide side, long handle, Thing thing, int room, object target, int now)
        {
            var comp = Comp;
            int amount = Mathf.Min(thing.stackCount, Mathf.Min(room, thing.def.stackLimit));
            if (amount <= 0) return;
            var item = FindItem(handle);
            var part = comp.TakeFromBelt(Position, handle, amount);
            if (part == null) return;
            int taken = part.stackCount;
            PushTargets.Give(target, part);
            int back = Leftover(part);
            if (back > 0) PutBack(handle, item, part);
            if (back < taken) Port(side).StartCycle(now, CycleTicks());
        }

        /// <summary>How many of part its target did not take (part not destroyed, spawned or held).</summary>
        static int Leftover(Thing part)
            => part.Destroyed || part.Spawned || part.holdingOwner != null || part.stackCount <= 0 ? 0 : part.stackCount;

        /// <summary>
        /// Returns what a target refused to the belt: merged into the item it was split from, or (when that item was
        /// taken whole) put back at the same place on the tile; dropped beside the belt only if neither works.
        /// </summary>
        void PutBack(long handle, BeltItem item, Thing part)
        {
            var comp = Comp;
            if (comp.ReturnToBelt(Position, handle, part)) return;
            if (item.Handle == handle && comp.RestoreToBelt(Position, item, part)) return;
            PortGizmos.DropBuffer(part, Position, Map);
        }

        // ---- inputs ----

        /// <summary>Called every tick while a side is an input.</summary>
        internal void TickInputs(int now)
        {
            if (left.Mode == PortMode.Input) TickInput(PortSide.Left, left, right, now);
            if (right.Mode == PortMode.Input) TickInput(PortSide.Right, right, left, now);
            if (tailMachine && now >= back.NextTry)
            {
                var state = PullTail();
                back.NextTry = state == InputState.Ready ? now + 1 : PortRules.NextInputTry(now, state, IdleRetryTicks);
            }
        }

        /// <summary>
        /// The tail port: the first thing behind the belt that the back filter allows goes onto the belt's start, as
        /// soon as there is room there. No arm and no cycle: the belt's own spacing sets the pace.
        /// </summary>
        InputState PullTail()
        {
            var comp = Comp;
            var sim = comp.Sim;
            var cell = Position.ToCell();
            if (!sim.IsLineRunning(sim.LineIdAt(cell))) return InputState.Idle;
            var backDir = DirOf(PortSide.Back);
            if (!sim.CanInsert(cell, backDir)) return InputState.Blocked;
            var c = PickCandidate(back, CellOf(PortSide.Back), Rotation.ToDir(), sim.MaxStackAt(cell), out int amount);
            if (c == null) return InputState.Idle;
            var part = c.Take(amount);
            if (part == null) return InputState.Idle;
            if (comp.TryPutOnBelt(Position, backDir.ToRot4(), part)) return InputState.Ready;
            if (c.PutBack == null || !c.PutBack(part) || Leftover(part) > 0) PortGizmos.DropBuffer(part, Position, Map);
            return InputState.Blocked;
        }

        /// <summary>
        /// The first thing on the source cell that the port allows, and how many of it to move: at most one stack and at
        /// most what the line carries per stack; a whole batch only if it fits. toBelt: the direction from the source to
        /// this belt. Null when there is nothing. The candidate is good for one take.
        /// </summary>
        PullCandidate PickCandidate(BeltPort p, IntVec3 source, Dir toBelt, int max, out int amount)
        {
            amount = 0;
            foreach (var c in PullSources.At(source, Map, toBelt, includeForbidden: true))
            {
                if (c.Thing == null || c.Available <= 0 || !p.Allows(c.Thing)) continue;
                int n;
                if (c.WholeBatch)
                {
                    if (c.Available > max) continue;   // a batch comes out whole or not at all
                    n = c.Available;
                }
                else n = Mathf.Min(c.Available, Mathf.Min(c.Thing.def.stackLimit, max));
                if (n <= 0) continue;
                amount = n;
                return c;
            }
            return null;
        }

        void TickInput(PortSide side, BeltPort p, BeltPort other, int now)
        {
            if (p.InputPending)
            {
                if (p.ArmBusy(now)) return;
                // The arm is back over the centre: the item lands now (if it is still there to take).
                p.InputPending = false;
                Comp.Sim.SetCenterReserved(Position.ToCell(), other.InputPending);
                Pull(side, p, commit: true);
                return;
            }
            if (now < p.NextTry) return;
            var state = other.InputPending ? InputState.Blocked : Pull(side, p, commit: false);
            if (state == InputState.Ready)
            {
                p.StartCycle(now, CycleTicks());
                p.InputPending = true;
                Comp.Sim.SetCenterReserved(Position.ToCell(), true);
            }
            else p.NextTry = PortRules.NextInputTry(now, state, IdleRetryTicks);
        }

        /// <summary>
        /// The first thing the source holds that this port allows goes onto the tile centre: at most one stack, and at
        /// most what the line carries per stack. With commit false nothing moves; the answer says whether something would
        /// (Ready), the tile is only busy right now (Blocked), or there is nothing to pull (Idle).
        /// </summary>
        InputState Pull(PortSide side, BeltPort p, bool commit)
        {
            var comp = Comp;
            var sim = comp.Sim;
            var cell = Position.ToCell();
            if (!sim.IsLineRunning(sim.LineIdAt(cell))) return InputState.Idle;
            if (!sim.CanInsertCenter(cell)) return InputState.Blocked;   // cheap: asked again next tick
            var dir = DirOf(side);
            var c = PickCandidate(p, CellOf(side), dir.Opposite(), sim.MaxStackAt(cell), out int amount);
            if (c == null) return InputState.Idle;
            if (!commit) return InputState.Ready;

            var part = c.Take(amount);
            if (part == null) return InputState.Idle;
            if (comp.TryPutOnBeltCenter(Position, dir.ToRot4(), part)) return InputState.Ready;
            if (c.PutBack == null || !c.PutBack(part) || Leftover(part) > 0) PortGizmos.DropBuffer(part, Position, Map);
            return InputState.Blocked;
        }

        // ---- Config tab ----

        PortSide selectedSide = PortSide.Left;
        List<PortTabSection> sections;

        /// <summary>The direction whose filter the Config tab's editor shows (UI state, not saved).</summary>
        public PortSide SelectedSide { get => selectedSide; set => selectedSide = value; }

        /// <summary>The filter editor of the selected direction; its operations are what the tab's widgets call.</summary>
        public Section_ItemFilter FilterSection
        {
            get { EnsureSections(); return (Section_ItemFilter)sections[1]; }
        }

        void EnsureSections()
        {
            sections ??= new List<PortTabSection>
            {
                new Section_PortCompass(this),
                new Section_ItemFilter(() => Port(selectedSide).Filter, null,
                    title: () => "CB_FilterOf".Translate(Section_PortCompass.SideLabel(selectedSide)),
                    whitelist: () => Port(selectedSide).Whitelist,
                    setWhitelist: v => Port(selectedSide).Whitelist = v,
                    edited: () => Notify_PortEdited(selectedSide)),
            };
        }

        public IEnumerable<PortTabSection> TabSections
        {
            get { EnsureSections(); return sections; }
        }

        /// <summary>"Filter: all", "Filter: none", "Filter: 3 items" or "Filter: all but 3".</summary>
        public string FilterSummary(PortSide side)
        {
            var p = Port(side);
            int n = p.Filter.AllowedDefCount;
            if (p.Whitelist) return n == 0 ? "CB_FilterSummaryNone".Translate() : "CB_FilterSummaryN".Translate(n);
            return n == 0 ? "CB_FilterSummaryAll".Translate() : "CB_FilterSummaryAllBut".Translate(n);
        }

        /// <summary>Turns the belt a quarter clockwise in place (the Config tab's Rotate button).</summary>
        public void RotateClockwise() => SetDirection(Rotation.Rotated(RotationDirection.Clockwise));

        /// <summary>All four directions' settings (copies), for copy / paste. A paste ends auto on the sides and the tail.</summary>
        public BeltConfig Config
        {
            get => new BeltConfig { Front = front.Copy(), Left = left.Copy(), Right = right.Copy(), Back = back.Copy() };
            set
            {
                if (value.Front == null || value.Left == null || value.Right == null) return;
                front.CopyFrom(value.Front);
                left.CopyFrom(value.Left);
                right.CopyFrom(value.Right);
                if (value.Back != null) back.CopyFrom(value.Back);
                left.InputPending = right.InputPending = false;
                if (Spawned) RefreshNeighbours();
            }
        }

        internal IEnumerable<Gizmo> ConfigGizmos()
        {
            yield return PortGizmos.OpenTab();
            foreach (var g in PortGizmos.CopyPaste(() => Config, c => Config = c)) yield return g;
        }
    }

    /// <summary>A belt's port settings, copied and pasted together.</summary>
    public struct BeltConfig
    {
        public BeltPort Front, Left, Right, Back;
    }
}
