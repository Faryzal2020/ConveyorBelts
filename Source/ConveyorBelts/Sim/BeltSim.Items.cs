using System.Collections.Generic;

namespace ConveyorBelts.Sim
{
    public sealed partial class BeltSim
    {
        const float MinGap = 0.5f;
        const int ItemsPerTile = 2;

        readonly Dictionary<Cell, int> pending = new Dictionary<Cell, int>();   // receiving cell -> bitmask of fromSide dirs
        byte[] lineRun = new byte[0];                                            // 0 unknown, 1 running, 2 stopped (per tick)

        readonly List<(Cell Cell, long Handle)> endWaiting = new List<(Cell, long)>();

        /// <summary>
        /// Filled by each Tick: front items at the end of a running tile whose front cell holds no belt (an open end).
        /// The host decides what happens to them (a port, the ground) after the tick.
        /// </summary>
        public IReadOnlyList<(Cell Cell, long Handle)> EndWaiting => endWaiting;

        TierSpec SpecOf(BeltCell b) => Tiers.Get(b.LineId >= 0 && b.LineId < lineTier.Length ? lineTier[b.LineId] : Tiers.Basic);

        public int MaxStackAt(Cell belt)
        {
            EnsureDrivers();
            return Belts.TryGetValue(belt, out var b) ? SpecOf(b).MaxStack : 0;
        }

        static bool HasEntrySpace(BeltCell b)
        {
            int n = b.Items.Count;
            return n < CapacityOf(b) && (n == 0 || b.Items[n - 1].Progress >= MinGap - Eps);
        }

        public bool CanInsert(Cell belt, Dir fromSide)
            => Belts.TryGetValue(belt, out var b) && b.Dir != fromSide && AcceptsInsert(b, fromSide) && HasEntrySpace(b);

        public bool TryInsert(Cell belt, Dir fromSide, long handle, int count)
        {
            EnsureDrivers();
            if (!Belts.TryGetValue(belt, out var b)) return false;
            if (count <= 0 || b.Dir == fromSide || !AcceptsInsert(b, fromSide) || count > SpecOf(b).MaxStack || !HasEntrySpace(b)) return false;
            b.Items.Add(new BeltItem { Handle = handle, Count = count, Progress = 0f, EnteredFrom = fromSide });
            return true;
        }

        public bool TryRemoveItem(Cell belt, long handle, out BeltItem item)
        {
            if (Belts.TryGetValue(belt, out var b))
                for (int i = 0; i < b.Items.Count; i++)
                    if (b.Items[i].Handle == handle) { item = b.Items[i]; b.Items.RemoveAt(i); return true; }
            item = default; return false;
        }

        public bool RestoreItem(Cell belt, BeltItem item)
        {
            if (!Belts.TryGetValue(belt, out var b)) return false;
            // An item past the centre is past the gate; one at or before it is looked at (again) when it gets there.
            if (!item.Cleared) item.Cleared = item.Progress > Center + Eps;
            InsertSorted(b, item);
            return true;
        }

        /// <summary>The belt's front item once it has reached the tile's end (progress ≥ length − Eps), else false.</summary>
        public bool TryGetEndItem(Cell belt, out BeltItem item)
        {
            if (Belts.TryGetValue(belt, out var b) && b.Items.Count > 0 && b.Items[0].Progress >= LenOf(b) - Eps)
            {
                item = b.Items[0]; return true;
            }
            item = default; return false;
        }

        static readonly IReadOnlyList<BeltItem> NoItems = new BeltItem[0];
        public IReadOnlyList<BeltItem> ItemsAt(Cell c) => Belts.TryGetValue(c, out var b) ? b.Items : NoItems;

        public IEnumerable<(Cell Cell, BeltItem Item)> AllItems()
        {
            foreach (var kv in Belts)
                foreach (var it in kv.Value.Items) yield return (kv.Key, it);
        }

        public static (float Dx, float Dz) LocalPos(Dir enteredFrom, Dir beltDir, float progress)
        {
            Dir edge = progress < 0.5f ? enteredFrom : beltDir;
            float k = progress < 0.5f ? 1f - progress * 2f : (progress - 0.5f) * 2f;
            var (dx, dz) = edge.Offset();
            return (dx * 0.5f * k, dz * 0.5f * k);
        }

        bool LineRunning(int lineId)
        {
            if (RequireMotors == false) return true;
            if (lineId < 0) return false;
            if (lineId >= lineRun.Length) return IsLineRunning(lineId);
            if (lineRun[lineId] == 0) lineRun[lineId] = (byte)(IsLineRunning(lineId) ? 1 : 2);
            return lineRun[lineId] == 1;
        }

        public void Tick()
        {
            EnsureDrivers();
            endWaiting.Clear();
            gateWaiting.Clear();
            if (RequireMotors)
            {
                if (lineRun.Length < lines.Count) lineRun = new byte[lines.Count];
                else System.Array.Clear(lineRun, 0, lineRun.Length);
            }

            // Phase 1: advance items on running lines; collect front items waiting at the end.
            pending.Clear();
            tickNo++;
            foreach (var kv in Belts)
            {
                var b = kv.Value;
                if (b.Items.Count == 0 || b.AdvStamp == tickNo || !LineRunning(b.LineId)) continue;
                // Receivers advance before their feeders so the gap cap sees this tick's rear position.
                advStack.Clear();
                b.Visiting = true; advStack.Add(kv.Key);
                while (advStack.Count > 0)
                {
                    var c = advStack[advStack.Count - 1];
                    var cb = Belts[c];
                    var front = FrontOf(c, cb);
                    if (Belts.TryGetValue(front, out var rb) && rb.Items.Count > 0 && !rb.Visiting
                        && rb.AdvStamp != tickNo && LineRunning(rb.LineId))
                    {
                        rb.Visiting = true; advStack.Add(front);
                        continue;
                    }
                    advStack.RemoveAt(advStack.Count - 1);
                    cb.Visiting = false; cb.AdvStamp = tickNo;
                    AdvanceTile(c, cb);
                }
            }

            // Phase 2: each receiving cell accepts at most one candidate, round-robin.
            foreach (var kv in pending)
            {
                var r = kv.Key;
                int mask = kv.Value;
                var target = Belts[r];
                int start = target.HasLast ? (int)target.LastFrom + 1 : 0;
                for (int k = 0; k < 4; k++)
                {
                    var d = (Dir)((start + k) & 3);
                    if ((mask & (1 << (int)d)) == 0) continue;
                    // The rear side of a linked exit is its tunnel, not the surface cell behind it.
                    var src = d == target.Dir.Opposite() ? RearOf(r, target) : r.Step(d);
                    if (!TryTransfer(src, d, target)) continue;
                    target.LastFrom = d; target.HasLast = true;
                    break;
                }
            }
        }


        readonly List<Cell> advStack = new List<Cell>();
        int tickNo;

        void AdvanceTile(Cell cell, BeltCell b)
        {
            float speed = SpecOf(b).TilesPerTick;
            float len = LenOf(b);   // 1, or 1 + buried tiles for a tunnel entrance
            float limit = len;
            var front = FrontOf(cell, b);
            // Don't advance into the space of the item ahead on the receiving belt.
            if (Belts.TryGetValue(front, out var rb) && rb.Dir != b.Dir.Opposite() && rb.Items.Count > 0)
            {
                float cap = (len - 1f) + MinGap + rb.Items[rb.Items.Count - 1].Progress;
                if (cap < limit) limit = cap;
            }
            for (int i = 0; i < b.Items.Count; i++)
            {
                var it = b.Items[i];
                if (b.CenterReserved && it.Progress < Center - Eps && limit > Center - MinGap) limit = Center - MinGap;
                float p = it.Progress + speed;
                if (p > limit) p = limit;
                if (b.Gate && !it.Cleared && it.Progress <= Center + Eps && p >= Center - Eps)
                {
                    p = Center;   // held at the gate until the host takes or releases it
                    gateWaiting.Add((cell, it.Handle));
                }
                else if (p >= len - Eps && limit >= len - Eps) p = len;
                if (p < it.Progress) p = it.Progress;
                it.Progress = p;
                b.Items[i] = it;
                limit = p - MinGap;
            }
            if (b.Items[0].Progress >= len - Eps && !Sealed(b))
            {
                var dir = b.Dir;
                var r = front;
                if (!Belts.ContainsKey(r)) endWaiting.Add((cell, b.Items[0].Handle));
                else
                {
                    pending.TryGetValue(r, out int mask);
                    pending[r] = mask | (1 << (int)dir.Opposite());   // fromSide as seen by the receiver
                }
            }
        }

        bool TryTransfer(Cell src, Dir fromSide, BeltCell target)
        {
            var sb = Belts[src];
            if (sb.Items.Count == 0 || sb.Items[0].Progress < LenOf(sb) - Eps) return false;
            var item = sb.Items[0];
            if (target.Dir == fromSide || !Accepts(target, fromSide) || !HasEntrySpace(target)) return false;
            if (sb.FrontFiltered && !host.MayLeaveFront(src, item.Handle)) return false;
            int max = SpecOf(target).MaxStack;
            if (item.Count > max)
            {
                long nh = host.Split(item.Handle, max);
                item.Count -= max;
                sb.Items[0] = item;
                target.Items.Add(new BeltItem { Handle = nh, Count = max, Progress = 0f, EnteredFrom = fromSide });
            }
            else
            {
                sb.Items.RemoveAt(0);
                target.Items.Add(new BeltItem { Handle = item.Handle, Count = item.Count, Progress = 0f, EnteredFrom = fromSide });
            }
            return true;
        }
    }
}
