using ConveyorBelts.Sim;
using Verse;

namespace ConveyorBelts
{
    /// <summary>
    /// One direction of a belt tile (front, left or right): its mode, its item filter and the state of its arm.
    /// A port is a setting of the belt, not a building. The filter lists items; Whitelist says whether listed items are
    /// the only ones allowed or the only ones refused.
    /// </summary>
    public class BeltPort : IExposable
    {
        /// <summary>Sides only (the front is always an output).</summary>
        public PortMode Mode;

        /// <summary>Sides only: the mode still follows what is next to the belt. Ends when the player sets the side.</summary>
        public bool Auto = true;

        public bool Whitelist;
        public ThingFilter Filter = new ThingFilter();

        // Arm state: never saved, a loaded port starts idle.
        public int CycleStart = -100000, CycleTicks;
        /// <summary>An input's arm is out: the item lands on the belt when the cycle ends.</summary>
        public bool InputPending;
        /// <summary>An idle input looks for an item again at this tick.</summary>
        public int NextTry;

        public BeltPort() { }

        /// <summary>Sides start as an empty whitelist (nothing allowed), the front as an empty blacklist (everything).</summary>
        public BeltPort(bool whitelist) { Whitelist = whitelist; }

        public bool Allows(Thing t) => t != null && Filter.Allows(t) == Whitelist;

        /// <summary>An empty blacklist: no item needs checking.</summary>
        public bool AllowsEverything => !Whitelist && Filter.AllowedDefCount == 0;

        public bool ArmBusy(int now) => now < CycleStart + CycleTicks;

        public void StartCycle(int now, int cycleTicks)
        {
            CycleStart = now;
            CycleTicks = cycleTicks;
        }

        /// <summary>Takes the other port's settings (a paste): from then on the side is the player's, not auto.</summary>
        public void CopyFrom(BeltPort other)
        {
            Mode = other.Mode;
            Whitelist = other.Whitelist;
            Filter.CopyAllowancesFrom(other.Filter);
            Auto = false;
        }

        public BeltPort Copy()
        {
            var c = new BeltPort(Whitelist) { Mode = Mode, Auto = Auto };
            c.Filter.CopyAllowancesFrom(Filter);
            return c;
        }

        public void ExposeData()
        {
            Scribe_Values.Look(ref Mode, "mode");
            Scribe_Values.Look(ref Auto, "auto", true);
            Scribe_Values.Look(ref Whitelist, "whitelist");
            Scribe_Deep.Look(ref Filter, "filter");
            if (Scribe.mode == LoadSaveMode.PostLoadInit && Filter == null) Filter = new ThingFilter();
        }
    }
}
