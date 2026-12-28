using System.Collections.Generic;
using ConveyorBelts.Sim;
using Verse;

namespace ConveyorBelts
{
    /// <summary>
    /// One rule of the machine classifier (see Defs/MachineRoleDefs/CB_MachineRoles.xml for the format and the
    /// built-in rules). Any mod may add its own; nothing has to be patched.
    /// </summary>
    public class MachineRoleDef : Def
    {
        /// <summary>ThingDef names. Names of defs that are not loaded are simply never matched.</summary>
        public List<string> defNames;
        /// <summary>Full names of building classes or interfaces (a building of a derived class matches too).</summary>
        public List<string> thingClasses;
        /// <summary>Full names of comp classes (a derived comp matches too).</summary>
        public List<string> compClasses;
        public MachineRole role = MachineRole.None;
        /// <summary>Ports a belt opens by itself along this building; -1 = the role's default.</summary>
        public int autoOutputs = -1, autoInputs = -1;
        public int priority;
    }
}
