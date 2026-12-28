using ConveyorBelts.Sim;
using Verse;

namespace ConveyorBelts
{
    /// <summary>
    /// Marks a ThingDef as an underground belt port and says which end it is. The entrance def's copy also carries
    /// the pair's numbers (the exit's are ignored).
    /// </summary>
    public class UndergroundExtension : DefModExtension
    {
        public TunnelEnd end;
        /// <summary>Most buried tiles between the two ports.</summary>
        public int maxBuried = 16;
        /// <summary>Added to the entrance's price for each buried tile.</summary>
        public int steelPerTile = 4, stuffPerTile = 4;
        public float workPerTile = 150f;
        /// <summary>Work to build one port, whatever stone it is made of.</summary>
        public float portWork = 300f;
        /// <summary>A buried tile costs the row's motor this many times its per-tile watts.</summary>
        public float buriedWattsFactor = 3f;
    }
}
