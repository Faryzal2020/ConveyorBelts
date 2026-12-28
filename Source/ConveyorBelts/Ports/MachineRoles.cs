using System;
using System.Collections.Generic;
using ConveyorBelts.Sim;
using RimWorld;
using Verse;

namespace ConveyorBelts
{
    /// <summary>
    /// The machine classifier: what a building is to a belt beside it. The role comes from the MachineRoleDef rules
    /// (matched per ThingDef, cached); what a belt then does about it also depends on what the mod can actually move
    /// (PortMachines), so a port never opens by itself onto something it could not serve.
    /// </summary>
    public static class MachineRoles
    {
        static List<MachineRule> rules;
        static readonly Dictionary<ThingDef, (RoleInfo Info, bool HasRule)> cache = new Dictionary<ThingDef, (RoleInfo, bool)>();

        static List<MachineRule> Rules
        {
            get
            {
                if (rules != null) return rules;
                rules = new List<MachineRule>();
                foreach (var d in DefDatabase<MachineRoleDef>.AllDefsListForReading)
                    rules.Add(new MachineRule(d.defNames?.ToArray(), d.thingClasses?.ToArray(), d.compClasses?.ToArray(),
                        d.role, d.autoOutputs, d.autoInputs, d.priority, d.allowAll));
                return rules;
            }
        }

        public static int RuleCount => Rules.Count;

        /// <summary>The type's full name with those of its base classes and interfaces.</summary>
        static void AddTypeNames(Type t, HashSet<string> names)
        {
            if (t == null) return;
            foreach (var i in t.GetInterfaces()) if (i.FullName != null) names.Add(i.FullName);
            for (; t != null && t != typeof(object); t = t.BaseType) if (t.FullName != null) names.Add(t.FullName);
        }

        /// <summary>The rule for this kind of building (role and default port counts); hasRule false when none applies.</summary>
        public static RoleInfo RuleFor(ThingDef def, out bool hasRule)
        {
            if (def == null) { hasRule = false; return default; }
            if (!cache.TryGetValue(def, out var hit))
            {
                var classes = new HashSet<string>();
                var comps = new HashSet<string>();
                AddTypeNames(def.thingClass, classes);
                if (def.comps != null)
                    foreach (var c in def.comps) AddTypeNames(c?.compClass, comps);
                var info = MachineRules.Pick(Rules, def.defName, classes, comps, out bool matched);
                cache[def] = hit = (info, matched);
            }
            hasRule = hit.HasRule;
            return hit.Info;
        }

        /// <summary>
        /// The building on the cell a belt would open a port for, with its role as far as the mod can serve it
        /// (MachineRules.Effective). machine is null and the role None when there is none. Never a belt or a frame.
        /// </summary>
        public static RoleInfo At(IntVec3 cell, Map map, out Thing machine)
        {
            machine = null;
            if (map == null || !cell.InBounds(map)) return default;
            var list = map.thingGrid.ThingsListAt(cell);
            for (int i = 0; i < list.Count; i++)
            {
                var t = list[i];
                if (!PortMachines.Candidate(t)) continue;
                var rule = RuleFor(t.def, out bool hasRule);
                var info = MachineRules.Effective(rule, hasRule, PortMachines.Takes(t), PortMachines.Gives(t));
                if (info.Role == MachineRole.None) continue;
                machine = t;
                return info;
            }
            return default;
        }
    }
}
