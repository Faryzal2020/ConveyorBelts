using System.Collections.Generic;
using System.Diagnostics;
using ConveyorBelts.Sim;
using RimWorld;
using UnityEngine;
using Verse;

namespace ConveyorBelts
{
    /// <summary>
    /// Owns the belt simulation and the off-map item store for one map.
    /// IBeltHost/IBeltSink callbacks run inside Sim.Tick(): they must never mutate the sim
    /// (no AddBelt/SetBelt/RemoveBelt/TryInsert/TryRemoveItem from inside them).
    /// </summary>
    public class MapComponent_Belts : MapComponent, IBeltHost
    {
        public const int RotInterval = 250;

        public BeltSim Sim;
        public BeltItemStore Store;

        List<SavedBeltItem> savedItems;
        List<SavedBeltItem> deferredItems;   // loaded items whose belt was not registered yet at FinalizeInit

        public MapComponent_Belts(Map map) : base(map)
        {
            Sim = new BeltSim(this) { RequireMotors = true, BuriedWattsFactor = UndergroundRules.Props.buriedWattsFactor };
            Store = new BeltItemStore(map);
        }

        // Test-only state of the debug actions (never saved; per map, so it cannot leak into another save or map).
        internal readonly List<IntVec3> PerfLineStarts = new List<IntVec3>();
        internal bool PerfRefillOn;
        /// <summary>Debug (perf layout): an item a belt would drop on one of these cells is destroyed instead.</summary>
        internal readonly HashSet<IntVec3> PerfVoidEnds = new HashSet<IntVec3>();
        internal float? HeldTemp;

        readonly List<Building_BeltMotor> motors = new List<Building_BeltMotor>();

        /// <summary>Registers the motor with the sim. The sim's "first-registered" rule must not depend on save/spawn
        /// order, so all motors are (re)registered in thingIDNumber order.</summary>
        public void RegisterMotor(Building_BeltMotor m)
        {
            if (motors.Contains(m)) return;
            // Usual case (a newly built motor has the highest id): append. Otherwise (load/spawn order) one sorted pass.
            if (motors.Count == 0 || motors[motors.Count - 1].thingIDNumber < m.thingIDNumber)
            {
                motors.Add(m);
                AddToSim(m);
                return;
            }
            motors.Add(m);
            ReregisterMotors();
        }

        public void UnregisterMotor(Building_BeltMotor m)
        {
            motors.Remove(m);   // removing one motor keeps the others' relative order: no re-registration needed
            Sim.RemoveMotor(m.Position.ToCell());
        }

        void ReregisterMotors()
        {
            Sim.ClearMotors();
            motors.Sort((a, b) => a.thingIDNumber.CompareTo(b.thingIDNumber));
            foreach (var m in motors) AddToSim(m);
        }

        void AddToSim(Building_BeltMotor m)
        {
            Sim.AddMotor(m.Position.ToCell(), m.Facing, m.Tier);
            Sim.SetMotorPowered(m.Position.ToCell(), m.SimPowered);
        }

        public static MapComponent_Belts For(Map map) => map?.GetComponent<MapComponent_Belts>();

        readonly Dictionary<IntVec3, Building_Belt> beltAt = new Dictionary<IntVec3, Building_Belt>();
        readonly List<Building_Belt> allBelts = new List<Building_Belt>();

        public void RegisterBelt(Building_Belt b)
        {
            if (beltAt.TryGetValue(b.Position, out var old) && old == b) return;
            if (old != null) allBelts.Remove(old);
            beltAt[b.Position] = b;
            allBelts.Add(b);
        }

        public void UnregisterBelt(Building_Belt b)
        {
            if (!beltAt.TryGetValue(b.Position, out var cur) || cur != b) return;
            beltAt.Remove(b.Position);
            allBelts.Remove(b);
            OnBeltUnregistered(b);
        }

        /// <summary>The spawned belt on the cell, or null.</summary>
        public Building_Belt BeltAt(IntVec3 c) => beltAt.TryGetValue(c, out var b) ? b : null;

        public IReadOnlyList<Building_Belt> AllBelts => allBelts;

        /// <summary>
        /// Market value of everything this mod holds off-map on this map: the items on belts.
        /// Fogged cells are skipped, like vanilla item wealth. Called by Patch_WealthItems.
        /// </summary>
        public float HeldItemsWealth()
        {
            float sum = 0f;
            foreach (var (cell, item) in Sim.AllItems())
            {
                var c = cell.ToIntVec3();
                if (c.Fogged(map)) continue;
                var t = Store.Get(item.Handle);
                if (t != null) sum += t.MarketValue * t.stackCount;
            }
            return sum;
        }

        long IBeltHost.Split(long handle, int count) => Store.Split(handle, count);

        /// <summary>The belt's front filter (asked by the sim only for belts whose front filter is not "everything").</summary>
        bool IBeltHost.MayLeaveFront(Cell belt, long handle)
        {
            var b = BeltAt(belt.ToIntVec3());
            var t = Store.Get(handle);
            return b == null || t == null || b.Port(PortSide.Front).Allows(t);
        }

        /// <summary>Puts t on the belt entering through fromSide. On refusal t is left untouched and unstored.</summary>
        public bool TryPutOnBelt(IntVec3 belt, Rot4 fromSide, Thing t)
        {
            if (t == null || t.Destroyed) return false;
            var cell = belt.ToCell();
            var from = fromSide.ToDir();
            if (!Sim.CanInsert(cell, from) || t.stackCount > Sim.MaxStackAt(cell)) return false;

            bool wasSpawned = t.Spawned;
            IntVec3 oldPos = t.Position;
            long handle = Store.Add(t);
            if (handle < 0)
            {
                Log.Error($"[CB] could not store {t}");
                if (wasSpawned && !t.Spawned && t.holdingOwner == null) GenSpawn.Spawn(t, oldPos, map);
                return false;
            }
            if (Sim.TryInsert(cell, from, handle, t.stackCount)) return true;

            // CanInsert agreed but TryInsert refused: undo.
            Store.Take(handle);
            if (wasSpawned) GenSpawn.Spawn(t, oldPos, map);
            return false;
        }

        /// <summary>
        /// Puts t on the centre of the belt tile, as a side input does. On refusal t is left untouched and unstored.
        /// </summary>
        public bool TryPutOnBeltCenter(IntVec3 belt, Rot4 fromSide, Thing t)
        {
            if (t == null || t.Destroyed) return false;
            var cell = belt.ToCell();
            if (!Sim.CanInsertCenter(cell) || t.stackCount > Sim.MaxStackAt(cell)) return false;

            bool wasSpawned = t.Spawned;
            IntVec3 oldPos = t.Position;
            long handle = Store.Add(t);
            if (handle < 0)
            {
                Log.Error($"[CB] could not store {t}");
                if (wasSpawned && !t.Spawned && t.holdingOwner == null) GenSpawn.Spawn(t, oldPos, map);
                return false;
            }
            if (Sim.TryInsertCenter(cell, fromSide.ToDir(), handle, t.stackCount)) return true;

            Store.Take(handle);
            if (wasSpawned) GenSpawn.Spawn(t, oldPos, map);
            return false;
        }

        /// <summary>Removes the item from the belt and returns its thing unspawned, or null if it is gone.</summary>
        public Thing TakeFromBelt(IntVec3 belt, long handle)
        {
            if (!Sim.TryRemoveItem(belt.ToCell(), handle, out _)) return null;
            return Store.Take(handle);
        }

        /// <summary>
        /// Takes count of the item off the belt and returns them unspawned and unowned; the rest stays on the belt at
        /// the same place (count ≥ the item's count takes it whole). Null if the item is gone. Never call from inside Sim.Tick.
        /// </summary>
        public Thing TakeFromBelt(IntVec3 belt, long handle, int count)
        {
            var cell = belt.ToCell();
            if (count <= 0 || !Sim.TryRemoveItem(cell, handle, out var item)) return null;
            if (count >= item.Count) return Store.Take(handle);
            long piece = Store.Split(handle, count);
            if (piece < 0) { Sim.RestoreItem(cell, item); return null; }   // thing gone (orphan): PurgeOrphans drops it
            item.Count -= count;
            Sim.RestoreItem(cell, item);
            return Store.Take(piece);
        }

        /// <summary>
        /// Merges part back into the belt item handle it was split from (same place on the belt). False when that item
        /// is gone (it was taken whole) or can't stack with part. Never call from inside Sim.Tick.
        /// </summary>
        public bool ReturnToBelt(IntVec3 belt, long handle, Thing part)
        {
            if (part == null || part.Destroyed || part.stackCount <= 0) return true;
            var t = Store.Get(handle);
            var cell = belt.ToCell();
            if (t == null || !t.CanStackWith(part) || !Sim.TryRemoveItem(cell, handle, out var item)) return false;
            t.TryAbsorbStack(part, respectStackLimit: false);
            item.Count = t.stackCount;
            Sim.RestoreItem(cell, item);
            return true;
        }

        /// <summary>Drops the given belt items' things on/near cell as normal map items.</summary>
        public void DropItems(IntVec3 cell, List<BeltItem> items)
        {
            if (items == null) return;
            foreach (var it in items) DropHandle(cell, it.Handle);
        }

        void OnBeltUnregistered(Building_Belt b) => inputBelts.Remove(b);

        readonly List<Building_Belt> inputBelts = new List<Building_Belt>();   // belts with a side set to Input
        readonly List<(Cell Cell, long Handle)> waitScratch = new List<(Cell, long)>();
        bool refreshAllBelts;

        /// <summary>Keeps the list of belts whose inputs are ticked.</summary>
        internal void SetHasInputs(Building_Belt b, bool any)
        {
            bool listed = inputBelts.Contains(b);
            if (any && !listed) inputBelts.Add(b);
            else if (!any && listed) inputBelts.Remove(b);
        }

        /// <summary>Every belt looks at its neighbours again on the next tick (after a load).</summary>
        public void RefreshAllBeltsSoon() => refreshAllBelts = true;

        /// <summary>
        /// The ports' turn, right after Sim.Tick: items stopped at a centre gate, items waiting at an open head, then
        /// the inputs. The sim's lists are copied first because the handlers take items off the belts.
        /// </summary>
        void PortPass()
        {
            if (Sim.GateWaiting.Count > 0)
            {
                waitScratch.Clear();
                waitScratch.AddRange(Sim.GateWaiting);
                foreach (var (cell, handle) in waitScratch) BeltAt(cell.ToIntVec3())?.HandleGate(handle);
            }
            if (Sim.EndWaiting.Count > 0)
            {
                waitScratch.Clear();
                waitScratch.AddRange(Sim.EndWaiting);
                foreach (var (cell, handle) in waitScratch) BeltAt(cell.ToIntVec3())?.HandleEnd(handle);
            }
            if (inputBelts.Count > 0)
            {
                int now = Find.TickManager.TicksGame;
                for (int i = inputBelts.Count - 1; i >= 0; i--) inputBelts[i].TickInputs(now);
            }
        }

        /// <summary>
        /// Puts part back on the belt where item was (same progress), after the item was taken whole and its target
        /// refused some of it. Never call from inside Sim.Tick.
        /// </summary>
        public bool RestoreToBelt(IntVec3 belt, BeltItem item, Thing part)
        {
            if (part == null || part.Destroyed || part.stackCount <= 0) return true;
            long h = Store.Add(part);
            if (h < 0) return false;
            item.Handle = h;
            item.Count = part.stackCount;
            if (Sim.RestoreItem(belt.ToCell(), item)) return true;
            Store.Take(h);
            return false;
        }

        void DropHandle(IntVec3 cell, long handle)
        {
            var t = Store.Take(handle);
            if (t == null) return;
            if (!GenPlace.TryPlaceThing(t, cell, map, ThingPlaceMode.Near))
            {
                Log.Warning($"[CB] no room near {cell} for {t}; spawning on the cell");
                GenSpawn.Spawn(t, cell, map);
            }
        }

        // Timing counters (read and reset by the "Perf: report" debug action). Cost: four timestamp reads per tick
        // (whole MapComponentTick + Sim.Tick), two per frame (BeltRenderer.Draw).
        // PerfMotorTicks: time spent in Building_BeltMotor.Tick (two more reads per motor per tick).
        public long PerfSimTicks, PerfCompTicks, PerfDrawTicks, PerfSimMax, PerfMotorTicks, PerfPortTicks;
        public int PerfTickSamples, PerfDrawSamples;
        public long PerfDrawnItems;   // items drawn, summed over PerfDrawSamples frames
        public double PerfFrameSeconds;

        public void ResetPerf()
        {
            PerfSimTicks = PerfCompTicks = PerfDrawTicks = PerfSimMax = PerfMotorTicks = PerfPortTicks = 0;
            PerfTickSamples = PerfDrawSamples = 0;
            PerfDrawnItems = 0;
            PerfFrameSeconds = 0;
        }

        public override void MapComponentTick()
        {
            CB_DebugActions.PerfRefill(this);            // test-only; no-op unless "Perf: build test layout" ran
            long t0 = Stopwatch.GetTimestamp();
            if (deferredItems != null) RestoreDeferred();
            CB_DebugActions.ApplyHeldTemperature(map);   // test-only; no-op unless a debug action set it
            if (Store.Orphans.Count > 0) PurgeOrphans();
            if (refreshAllBelts)
            {
                refreshAllBelts = false;
                for (int i = 0; i < allBelts.Count; i++) allBelts[i].RefreshNeighbours();
            }
            if (Sim.BeltCount > 0)
            {
                long s0 = Stopwatch.GetTimestamp();
                Sim.Tick();
                long d = Stopwatch.GetTimestamp() - s0;
                PerfSimTicks += d;
                if (d > PerfSimMax) PerfSimMax = d;
                PortPass();
                PerfPortTicks += Stopwatch.GetTimestamp() - s0 - d;
            }
            if (Find.TickManager.TicksGame % RotInterval == 0 && Store.Count > 0) TickRot();
            PerfCompTicks += Stopwatch.GetTimestamp() - t0;
            PerfTickSamples++;
        }

        readonly List<(Cell Cell, long Handle)> rotScratch = new List<(Cell, long)>();

        /// <summary>
        /// Vanilla CompRottable.TickInterval, but at the temperature of the belt cell the item sits on
        /// (an unspawned thing would otherwise use the world tile's temperature). The vanilla "rotted away in
        /// storage" message and rot-stink gas only apply to spawned things, so they are skipped here as vanilla
        /// would. Runs outside Sim.Tick; things destroyed here are removed from the sim in the same pass.
        /// </summary>
        void TickRot()
        {
            rotScratch.Clear();
            foreach (var (cell, item) in Sim.AllItems()) rotScratch.Add((cell, item.Handle));
            foreach (var (cell, handle) in rotScratch)
            {
                var t = Store.Get(handle);
                var rot = t?.TryGetComp<CompRottable>();
                if (rot == null || !rot.Active) continue;
                float temp = GenTemperature.GetTemperatureForCell(cell.ToIntVec3(), map);
                float before = rot.RotProgress;
                rot.RotProgress += GenTemperature.RotRateAtTemperature(temp) * RotInterval;
                if (rot.Stage == RotStage.Rotting && rot.PropsRot.rotDestroys)
                {
                    t.Destroy();
                }
                else if (Mathf.FloorToInt(before / 60000f) != Mathf.FloorToInt(rot.RotProgress / 60000f))
                {
                    if (rot.Stage == RotStage.Rotting && rot.PropsRot.rotDamagePerDay > 0f)
                        t.TakeDamage(new DamageInfo(DamageDefOf.Rotting, GenMath.RoundRandom(rot.PropsRot.rotDamagePerDay)));
                    else if (rot.Stage == RotStage.Dessicated && rot.PropsRot.dessicatedDamagePerDay > 0f)
                        t.TakeDamage(new DamageInfo(DamageDefOf.Rotting, GenMath.RoundRandom(rot.PropsRot.dessicatedDamagePerDay)));
                }
            }
            if (Store.Orphans.Count > 0) PurgeOrphans();
        }

        /// <summary>Removes the sim items of stored things that were destroyed (never call from inside Sim.Tick).</summary>
        void PurgeOrphans()
        {
            var gone = new List<(Cell, long)>();
            foreach (var (cell, item) in Sim.AllItems())
                if (Store.Orphans.Contains(item.Handle)) gone.Add((cell, item.Handle));
            foreach (var (cell, handle) in gone) Sim.TryRemoveItem(cell, handle, out _);
            Store.Orphans.Clear();
        }

        // Belt animation: one phase per motor tier, advanced once per drawn frame by the ticks since the last one,
        // so every running line of a tier shows the same frame and a paused game freezes the belts.
        readonly float[] beltPhase = new float[3];
        int beltPhaseTick = -1;

        /// <summary>The belt-set frame a running line of this tier shows now.</summary>
        public int BeltFrame(int tier)
            => BeltAnim.Frame(beltPhase[tier < 0 ? 0 : tier > 2 ? 2 : tier], BeltTextures.BeltFrames);

        internal void AdvanceBeltPhases()
        {
            int now = Find.TickManager.TicksGame;
            int ticks = beltPhaseTick < 0 ? 0 : now - beltPhaseTick;
            beltPhaseTick = now;
            if (ticks <= 0) return;
            for (int t = 0; t < beltPhase.Length; t++)
                beltPhase[t] = BeltAnim.Advance(beltPhase[t], Tiers.Get(t).TilesPerTick, ticks, BeltTextures.BeltFrames);
        }

        public override void MapComponentDraw()
        {
            long t0 = Stopwatch.GetTimestamp();
            AdvanceBeltPhases();
            PerfDrawnItems += BeltRenderer.Draw(this);
            PerfDrawTicks += Stopwatch.GetTimestamp() - t0;
            PerfDrawSamples++;
            PerfFrameSeconds += Time.unscaledDeltaTime;
        }

        public override void ExposeData()
        {
            Scribe_Deep.Look(ref Store, "store", map);
            if (Scribe.mode == LoadSaveMode.Saving)
            {
                savedItems = new List<SavedBeltItem>();
                // AllItems yields each cell's items front-first; RestoreItem relies on that order.
                foreach (var (cell, item) in Sim.AllItems())
                    savedItems.Add(new SavedBeltItem
                    {
                        cell = cell.ToIntVec3(), handle = item.Handle, count = item.Count,
                        progress = item.Progress, enteredFrom = item.EnteredFrom.ToRot4(),
                    });
            }
            Scribe_Collections.Look(ref savedItems, "items", LookMode.Deep);
            if (Scribe.mode == LoadSaveMode.Saving) savedItems = null;
            if (Scribe.mode == LoadSaveMode.PostLoadInit && Store == null) Store = new BeltItemStore(map);
        }

        public override void FinalizeInit()
        {
            // Everything on the map has spawned: belts can see their neighbours (front ports, auto sides) before the
            // first frame is drawn. The first tick looks once more, in case something spawns later still.
            for (int i = 0; i < allBelts.Count; i++) allBelts[i].RefreshNeighbours();
            if (savedItems == null) return;
            int restored = 0;
            foreach (var s in savedItems)
            {
                if (RestoreOne(s)) restored++;
                else (deferredItems ??= new List<SavedBeltItem>()).Add(s);
            }
            if (Prefs.DevMode) Log.Message($"[CB] FinalizeInit: restored {restored}/{savedItems.Count} belt items, deferred {deferredItems?.Count ?? 0}");
            savedItems = null;
            if (CB_DebugActions.DumpOnLoad)
            {
                CB_DebugActions.DumpOnLoad = false;   // one-shot: only the load right after the toggle dumps
                CB_DebugActions.Dump(map);
            }
        }

        bool RestoreOne(SavedBeltItem s)
        {
            if (Store.Get(s.handle) == null)
            {
                Log.Warning($"[CB] saved belt item {s.handle} at {s.cell} has no stored thing; skipped");
                return true;
            }
            return Sim.RestoreItem(s.cell.ToCell(), new BeltItem
            {
                Handle = s.handle, Count = s.count, Progress = s.progress, EnteredFrom = s.enteredFrom.ToDir(),
            });
        }

        void RestoreDeferred()
        {
            var list = deferredItems;
            deferredItems = null;
            int restored = 0, dropped = 0;
            foreach (var s in list)
            {
                if (RestoreOne(s)) restored++;
                else { DropHandle(s.cell, s.handle); dropped++; }
            }
            if (Prefs.DevMode) Log.Message($"[CB] first tick: restored {restored} deferred belt items, dropped {dropped}");
        }
    }
}
