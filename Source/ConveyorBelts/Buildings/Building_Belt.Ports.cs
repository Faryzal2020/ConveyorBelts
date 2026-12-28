using System.Collections.Generic;
using ConveyorBelts.Sim;
using Verse;

namespace ConveyorBelts
{
    public partial class Building_Belt
    {
        void OnSpawned(bool respawningAfterLoad) { }

        void OnTurned() { }

        public IEnumerable<PortTabSection> TabSections
        {
            get { yield break; }
        }

        internal IEnumerable<Gizmo> ConfigGizmos() { yield break; }
    }
}
