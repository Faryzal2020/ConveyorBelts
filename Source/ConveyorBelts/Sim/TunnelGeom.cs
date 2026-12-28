using System;

namespace ConveyorBelts.Sim
{
    /// <summary>Geometry of the underground tool's two clicks.</summary>
    public static class TunnelGeom
    {
        /// <summary>
        /// Snaps the second click onto the straight line from the first: along X when the mouse is at least as far
        /// across as up/down, else along Z. Buried is the number of cells strictly between the two ends
        /// (-1 when both clicks are the same cell, which also returns the fallback direction).
        /// </summary>
        public static (Cell End, Dir Dir, int Buried) Snap(Cell start, Cell mouse, Dir fallback)
        {
            int dx = mouse.X - start.X, dz = mouse.Z - start.Z;
            if (dx == 0 && dz == 0) return (start, fallback, -1);
            if (Math.Abs(dx) >= Math.Abs(dz))
                return (new Cell(mouse.X, start.Z), dx > 0 ? Dir.East : Dir.West, Math.Abs(dx) - 1);
            return (new Cell(start.X, mouse.Z), dz > 0 ? Dir.North : Dir.South, Math.Abs(dz) - 1);
        }
    }
}
