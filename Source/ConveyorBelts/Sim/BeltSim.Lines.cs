using System.Collections.Generic;

namespace ConveyorBelts.Sim
{
    public sealed partial class BeltSim
    {
        readonly List<List<Cell>> lines = new List<List<Cell>>();
        bool linesDirty = true;

        void EnsureLines()
        {
            if (!linesDirty) return;
            linesDirty = false;
            driversDirty = true;
            lines.Clear();
            foreach (var b in Belts.Values) b.LineId = -1;

            // Heads: belts whose rear neighbour is not a same-direction belt feeding into them. "Rear" and "front"
            // go through a tunnel (RearOf / FrontOf), so a surface belt above one is not mistaken for part of its row.
            foreach (var kv in Belts)
            {
                var rear = RearOf(kv.Key, kv.Value);
                if (Belts.TryGetValue(rear, out var rb) && rb.Dir == kv.Value.Dir && FrontOf(rear, rb) == kv.Key) continue;
                Walk(kv.Key);
            }
            // Anything unreached (cycles of same-dir belts are impossible, but guard) is its own line.
            foreach (var kv in Belts)
                if (kv.Value.LineId < 0) { var l = new List<Cell> { kv.Key }; kv.Value.LineId = lines.Count; lines.Add(l); }
        }

        void Walk(Cell head)
        {
            var line = new List<Cell>();
            int id = lines.Count;
            var cur = head;
            var prev = head;
            var dir = Belts[head].Dir;
            // The row carries on into the next cell only when that cell is fed from this one.
            while (Belts.TryGetValue(cur, out var b) && b.LineId < 0
                   && (line.Count == 0 || (b.Dir == dir && RearOf(cur, b) == prev)))
            {
                b.LineId = id;
                line.Add(cur);
                prev = cur;
                cur = FrontOf(cur, b);
            }
            lines.Add(line);
        }

        public int LineIdAt(Cell c)
        {
            EnsureLines();
            return Belts.TryGetValue(c, out var b) ? b.LineId : -1;
        }

        public IReadOnlyList<Cell> LineCells(int lineId)
        {
            EnsureLines();
            return lineId >= 0 && lineId < lines.Count ? lines[lineId] : new List<Cell>();
        }

        /// <summary>The row's length in tiles: its surface cells plus the buried tiles of any tunnel in it.</summary>
        public int LineTiles(int lineId)
        {
            int n = 0;
            foreach (var c in LineCells(lineId)) n += (int)LenOf(Belts[c]);
            return n;
        }

        public bool IsLineRunning(int lineId)
        {
            if (RequireMotors == false) return true;
            int d = DriverOf(lineId);
            return d >= 0 && motors[d].Powered;
        }
    }
}
