using System.Collections.Generic;

namespace ConveyorBelts.Sim
{
    /// <summary>What a building next to a belt is to the belt: it gives items, takes them, both, or stores them.</summary>
    public enum MachineRole : byte { None = 0, Producer = 1, Consumer = 2, Both = 3, Storage = 4 }

    /// <summary>
    /// One rule of the classifier, as plain names so it can be matched without the game: the buildings it covers (by def
    /// name, by class or interface, by comp class; full type names), their role, and how many ports open by default
    /// (-1 = the role's default).
    /// </summary>
    public sealed record MachineRule(string[] DefNames, string[] Classes, string[] Comps, MachineRole Role,
        int Outputs = -1, int Inputs = -1, int Priority = 0, bool? AllowAll = null);

    /// <summary>
    /// A building's role with the default port counts resolved (never -1). AllowAll: a port a belt opens for it by
    /// itself lets everything through (the machine limits what moves); otherwise it lets nothing through until the
    /// player sets its filter.
    /// </summary>
    public readonly record struct RoleInfo(MachineRole Role, int Outputs, int Inputs, bool AllowAll = false);

    public static class MachineRules
    {
        /// <summary>How many ports a role opens by default.</summary>
        public static RoleInfo Defaults(MachineRole role)
        {
            switch (role)
            {
                case MachineRole.Consumer: return new RoleInfo(role, 1, 0, true);
                case MachineRole.Producer: return new RoleInfo(role, 0, 1, true);
                case MachineRole.Both: return new RoleInfo(role, 1, 1);
                case MachineRole.Storage: return new RoleInfo(role, 1, 0);
                default: return default;
            }
        }

        public static RoleInfo Pick(IReadOnlyList<MachineRule> rules, string defName, ICollection<string> classNames, ICollection<string> compNames)
            => Pick(rules, defName, classNames, compNames, out _);

        /// <summary>
        /// The rule that applies to a building: the highest priority wins; at equal priority a rule naming its def beats
        /// one naming one of its comps, which beats one naming its class (or a base class or interface); then the earlier
        /// rule. classNames / compNames hold full type names, base types included. matched is false when no rule applies.
        /// </summary>
        public static RoleInfo Pick(IReadOnlyList<MachineRule> rules, string defName, ICollection<string> classNames,
            ICollection<string> compNames, out bool matched)
        {
            MachineRule best = null;
            int bestKind = -1;
            for (int i = 0; i < rules.Count; i++)
            {
                var r = rules[i];
                int kind = Contains(r.DefNames, defName) ? 2 : Any(r.Comps, compNames) ? 1 : Any(r.Classes, classNames) ? 0 : -1;
                if (kind < 0) continue;
                if (best == null || r.Priority > best.Priority || (r.Priority == best.Priority && kind > bestKind)) { best = r; bestKind = kind; }
            }
            matched = best != null;
            if (best == null) return default;
            var d = Defaults(best.Role);
            return new RoleInfo(best.Role, best.Outputs < 0 ? d.Outputs : best.Outputs, best.Inputs < 0 ? d.Inputs : best.Inputs,
                best.AllowAll ?? d.AllowAll);
        }

        static bool Contains(string[] names, string name)
        {
            if (names == null || name == null) return false;
            for (int i = 0; i < names.Length; i++) if (names[i] == name) return true;
            return false;
        }

        static bool Any(string[] names, ICollection<string> have)
        {
            if (names == null || have == null) return false;
            for (int i = 0; i < names.Length; i++) if (have.Contains(names[i])) return true;
            return false;
        }

        /// <summary>
        /// What the rule amounts to given what the mod can actually do with the building: takes = it can put items in,
        /// gives = it can take items out. A role without its ability is None; "both" with one ability is that one.
        /// Without a rule the abilities decide.
        /// </summary>
        public static RoleInfo Effective(RoleInfo rule, bool hasRule, bool takes, bool gives)
        {
            if (!hasRule)
            {
                // A building nobody wrote a rule for: ports open by what the mod can do with it, but let nothing through
                // until the player says so (it may be a container whose contents must stay put).
                var role = takes && gives ? MachineRole.Both : takes ? MachineRole.Consumer : gives ? MachineRole.Producer : MachineRole.None;
                var d = Defaults(role);
                return new RoleInfo(role, d.Outputs, d.Inputs);
            }
            switch (rule.Role)
            {
                case MachineRole.Consumer: return takes ? rule : default;
                case MachineRole.Producer: return gives ? rule : default;
                case MachineRole.Storage:
                    return takes || gives ? new RoleInfo(MachineRole.Storage, takes ? rule.Outputs : 0, gives ? rule.Inputs : 0, rule.AllowAll) : default;
                case MachineRole.Both:
                    if (takes && gives) return rule;
                    if (takes) return new RoleInfo(MachineRole.Consumer, rule.Outputs, 0, rule.AllowAll);
                    if (gives) return new RoleInfo(MachineRole.Producer, 0, rule.Inputs, rule.AllowAll);
                    return default;
                default: return default;
            }
        }
    }
}
