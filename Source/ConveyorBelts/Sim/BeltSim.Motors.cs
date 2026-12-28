using System.Collections.Generic;

namespace ConveyorBelts.Sim
{
    public enum MotorState { Idle, Standby, Driving }
    public readonly record struct MotorStatus(MotorState State, int LineTiles, float Watts);

    public sealed partial class BeltSim
    {
        public const float MotorBaseWatts = 20f;
        public const float MotorStandbyWatts = 5f;
        public const float PortWatts = 25f;

        /// <summary>A buried tile costs the driving motor this many times its per-tile watts.</summary>
        public float BuriedWattsFactor { get; set; } = 3f;

        sealed class Motor { public Cell Pos; public Dir Facing; public int Tier; public bool Powered; }
        readonly List<Motor> motors = new List<Motor>();                       // registration order
        readonly Dictionary<Cell, Motor> motorAt = new Dictionary<Cell, Motor>();

        // Line -> index into motors of its driver (-1: none). Rebuilt in one pass over the motors whenever the lines,
        // the motor list, a facing or a power state changed, so per-line lookups during Tick are O(1).
        int[] lineDriver = new int[0];
        int[] lineTier = new int[0];      // the driver's tier, 0 without a motor
        bool driversDirty = true;

        public void AddMotor(Cell motor, Dir facing, int tier)
        {
            if (motorAt.TryGetValue(motor, out var old))
            {
                if (old.Tier != tier) { old.Tier = tier; driversDirty = true; }
                SetMotorFacing(motor, facing);
                return;
            }
            var m = new Motor { Pos = motor, Facing = facing, Tier = tier };
            motors.Add(m);
            motorAt[motor] = m;
            driversDirty = true;
        }

        public void SetMotorFacing(Cell motor, Dir facing)
        {
            if (motorAt.TryGetValue(motor, out var m) && m.Facing != facing) { m.Facing = facing; driversDirty = true; }
        }

        public void SetMotorPowered(Cell motor, bool powered)
        {
            if (motorAt.TryGetValue(motor, out var m) && m.Powered != powered) { m.Powered = powered; driversDirty = true; }
        }

        public void RemoveMotor(Cell motor)
        {
            if (!motorAt.TryGetValue(motor, out var m)) return;
            motorAt.Remove(motor);
            motors.Remove(m);
            driversDirty = true;
        }

        /// <summary>Removes every motor (callers re-add them in the order that defines "first registered").</summary>
        public void ClearMotors()
        {
            motors.Clear();
            motorAt.Clear();
            driversDirty = true;
        }

        int LineFacedBy(Motor m)
        {
            EnsureLines();
            return Belts.TryGetValue(m.Pos.Step(m.Facing), out var b) ? b.LineId : -1;
        }

        void EnsureDrivers()
        {
            EnsureLines();   // a rebuild sets driversDirty
            if (!driversDirty) return;
            driversDirty = false;
            if (lineDriver.Length < lines.Count) { lineDriver = new int[lines.Count]; lineTier = new int[lines.Count]; }
            System.Array.Fill(lineDriver, -1, 0, lines.Count);
            // A powered motor beats an unpowered one, then the higher tier; ties keep the first registered.
            for (int i = 0; i < motors.Count; i++)
            {
                var m = motors[i];
                if (!Belts.TryGetValue(m.Pos.Step(m.Facing), out var b)) continue;
                int d = lineDriver[b.LineId];
                if (d < 0 || (m.Powered && !motors[d].Powered) || (m.Powered == motors[d].Powered && m.Tier > motors[d].Tier))
                    lineDriver[b.LineId] = i;
            }
            for (int l = 0; l < lines.Count; l++) lineTier[l] = lineDriver[l] >= 0 ? motors[lineDriver[l]].Tier : Tiers.Basic;
        }

        /// <summary>The tier the line runs at: its driver's, basic when it has no motor.</summary>
        public int LineTier(int lineId)
        {
            EnsureDrivers();
            return lineId >= 0 && lineId < lines.Count ? lineTier[lineId] : Tiers.Basic;
        }

        /// <summary>How many ports are open on the tile; the line's driver pays PortWatts for each.</summary>
        public void SetPortCount(Cell c, int n)
        {
            if (Belts.TryGetValue(c, out var b)) b.PortCount = n;
        }

        /// <summary>Index into motors of the line's driver, or -1.</summary>
        int DriverOf(int lineId)
        {
            if (lineId < 0) return -1;
            EnsureDrivers();
            return lineId < lines.Count ? lineDriver[lineId] : -1;
        }

        public MotorStatus GetMotorStatus(Cell motor)
        {
            if (!motorAt.TryGetValue(motor, out var m)) return new MotorStatus(MotorState.Idle, 0, MotorStandbyWatts);
            int line = LineFacedBy(m);
            if (line < 0) return new MotorStatus(MotorState.Idle, 0, MotorStandbyWatts);
            var cells = LineCells(line);
            int tiles = LineTiles(line);
            int d = DriverOf(line);
            if (d < 0 || motors[d] != m) return new MotorStatus(MotorState.Standby, tiles, MotorStandbyWatts);
            float perTile = Tiers.Get(m.Tier).WattsPerTile;
            float w = MotorBaseWatts;
            foreach (var c in cells)
            {
                var b = Belts[c];
                int buried = (int)LenOf(b) - 1;
                w += (1 + buried * BuriedWattsFactor) * perTile + b.PortCount * PortWatts;
            }
            return new MotorStatus(MotorState.Driving, tiles, w);
        }

        public IEnumerable<Dir> AdjacentBeltDirs(Cell c)
        {
            for (int d = 0; d < 4; d++)
                if (Belts.ContainsKey(c.Step((Dir)d))) yield return (Dir)d;
        }
    }
}
