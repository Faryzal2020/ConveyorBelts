using Verse;

namespace ConveyorBelts
{
    /// <summary>A motor's tier (ConveyorBelts.Sim.Tiers: 0 basic, 1 fast, 2 express): the speed and stack limit of the line it drives.</summary>
    public class MotorTierExtension : DefModExtension
    {
        public int tier;
    }
}
