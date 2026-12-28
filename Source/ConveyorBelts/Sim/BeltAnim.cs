using System;

namespace ConveyorBelts.Sim
{
    /// <summary>Frame maths for the belt and arm animations (design §6). No game state.</summary>
    public static class BeltAnim
    {
        /// <summary>A tile is this many segments; one loop of a belt set moves the pattern by one segment.</summary>
        public const int SegmentsPerTile = 6;

        /// <summary>Ticks of one arm cycle: the time an item needs for half a tile.</summary>
        public static int CycleTicks(float tilesPerTick)
            => Math.Max(1, (int)MathF.Round(0.5f / tilesPerTick));

        /// <summary>
        /// The belt phase (in frames, 0 ≤ phase &lt; frames) after ticks more ticks of travel at tilesPerTick. The step is
        /// capped at maxStep frames so a fast line never appears to run backwards.
        /// </summary>
        public static float Advance(float phase, float tilesPerTick, int ticks, int frames, float maxStep = 1f)
        {
            if (frames <= 0 || ticks <= 0) return phase;
            float step = tilesPerTick * SegmentsPerTile * frames * ticks;
            if (step > maxStep) step = maxStep;
            phase = (phase + step) % frames;
            return phase < 0f ? 0f : phase;
        }

        public static int Frame(float phase, int frames)
            => frames <= 1 ? 0 : (int)phase % frames;

        /// <summary>The arm's frame ticksSinceStart ticks into a cycle; 0 (at rest) outside the cycle.</summary>
        public static int ArmFrame(int ticksSinceStart, int cycleTicks, int frames)
        {
            if (frames <= 1 || cycleTicks <= 0 || ticksSinceStart < 0 || ticksSinceStart >= cycleTicks) return 0;
            return Math.Min(frames - 1, ticksSinceStart * frames / cycleTicks);
        }
    }
}
