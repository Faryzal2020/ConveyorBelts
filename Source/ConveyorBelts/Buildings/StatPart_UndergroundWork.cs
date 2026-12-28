using ConveyorBelts.Sim;
using RimWorld;
using Verse;

namespace ConveyorBelts
{
    /// <summary>
    /// Work to build an underground port is what the def's extension says, whatever stone it is made of (every stone
    /// multiplies WorkToBuild by 5 to 6 and adds 140, which would drown the per-tile work and push every pair past the
    /// game's cap on deconstruction work). For the def: one port's work (the blueprint and frame add the tunnel's
    /// share, Patch_UndergroundCost). For a finished port: the whole pair's, which is what deconstructing it takes.
    /// Added to StatDefOf.WorkToBuild at startup.
    /// </summary>
    public class StatPart_UndergroundWork : StatPart
    {
        public override void TransformValue(StatRequest req, ref float val)
        {
            if (req.HasThing)
            {
                if (req.Thing is Building_UndergroundPort port) val = port.PairWork;
                return;   // a frame or blueprint is its own def: left alone
            }
            if (req.Def is ThingDef def && UndergroundRules.EndOf(def) != TunnelEnd.None) val = UndergroundRules.Props.portWork;
        }

        public override string ExplanationPart(StatRequest req) => null;
    }
}
