using System.Collections.Generic;
using System.Linq;
using RimWorld;
using Verse;

namespace ConveyorBelts
{
    /// <summary>
    /// Upgrade / Downgrade on a motor: the line's speed and stack limit are the motor's. Each button shows the target
    /// motor's picture. The swap is an ordinary replace-blueprint on the motor's cell (the motors share a replace tag),
    /// so the line stops while pawns rebuild it; god mode swaps at once.
    /// </summary>
    public static class MotorGizmos
    {
        static List<ThingDef> motorDefs;

        /// <summary>Motor defs ordered by tier.</summary>
        public static List<ThingDef> MotorDefs => motorDefs ??= DefDatabase<ThingDef>.AllDefs
            .Where(d => d.thingClass != null && typeof(Building_BeltMotor).IsAssignableFrom(d.thingClass) && d.GetModExtension<MotorTierExtension>() != null)
            .OrderBy(d => d.GetModExtension<MotorTierExtension>().tier)
            .ToList();

        public static IEnumerable<Gizmo> For(Building_BeltMotor motor)
        {
            if (motor.Faction != Faction.OfPlayer) yield break;
            int own = motor.Tier;
            foreach (var def in MotorDefs)
            {
                if (def == motor.def) continue;
                var target = def;
                yield return new Command_Action
                {
                    defaultLabel = (def.GetModExtension<MotorTierExtension>().tier > own ? "CB_Upgrade" : "CB_Downgrade").Translate(),
                    icon = def.uiIcon,
                    action = () => ChangeTier(motor, target),
                };
            }
        }

        static bool HasPlanOf(ThingDef def, IntVec3 c, Map map)
        {
            var list = c.GetThingList(map);
            for (int i = 0; i < list.Count; i++)
                if ((list[i].def.IsBlueprint || list[i].def.IsFrame) && list[i].def.entityDefToBuild == def) return true;
            return false;
        }

        /// <summary>
        /// Replaces the motor by one of def on the same cell, facing the same way: at once in god mode, otherwise as a
        /// blueprint pawns build. Returns true if it placed something.
        /// </summary>
        public static bool ChangeTier(Building_BeltMotor motor, ThingDef def)
        {
            if (!motor.Spawned || motor.def == def) return false;
            var map = motor.Map;
            var c = motor.Position;
            var rot = motor.Rotation;
            if (DebugSettings.godMode)
            {
                motor.Destroy(DestroyMode.Vanish);
                var t = ThingMaker.MakeThing(def);
                t.SetFactionDirect(Faction.OfPlayer);
                GenSpawn.Spawn(t, c, map, rot);
                return true;
            }
            if (HasPlanOf(def, c, map)) return false;
            if (!GenConstruct.CanPlaceBlueprintAt(def, c, rot, map).Accepted) return false;
            GenConstruct.PlaceBlueprintForBuild(def, c, map, rot, Faction.OfPlayer, null);
            return true;
        }
    }
}
