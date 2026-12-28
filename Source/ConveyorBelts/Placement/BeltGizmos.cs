using System.Collections.Generic;
using ConveyorBelts.Sim;
using RimWorld;
using UnityEngine;
using Verse;

namespace ConveyorBelts
{
    /// <summary>
    /// Belt gizmos and the belt placement helpers they share with Designator_BeltPath.
    /// Every selected belt yields its own commands; commands with the same label group into one button, and a
    /// click runs each grouped command once (GizmoGridDrawer), so each command acts only on its own belt and a
    /// multi-selection is handled belt by belt.
    /// </summary>
    public static class BeltGizmos
    {
        static Texture2D selectLineIcon;
        static ThingDef beltDef;

        /// <summary>The one belt def.</summary>
        public static ThingDef BeltDef => beltDef ??= DefDatabase<ThingDef>.GetNamed("CB_Belt");

        public static bool IsBeltDef(ThingDef d)
            => d != null && d.thingClass != null && typeof(Building_Belt).IsAssignableFrom(d.thingClass);

        public static IEnumerable<Gizmo> For(Building_Belt belt)
        {
            if (belt.Faction != Faction.OfPlayer) yield break;
            selectLineIcon ??= ContentFinder<Texture2D>.Get("ConveyorBelts/UI/SelectLine");

            yield return new Command_Action
            {
                defaultLabel = "CB_SelectLine".Translate(),
                icon = selectLineIcon,
                action = () => SelectLine(belt),
            };
            if (belt.Configurable) foreach (var g in belt.ConfigGizmos()) yield return g;
        }

        /// <summary>
        /// "Select line": adds every belt of this belt's line (BeltSim.LineCells, the run a motor drives) to the
        /// selection, keeping what is already selected, so a multi-selection ends up with the union of its lines.
        /// Returns how many belts were newly selected.
        /// </summary>
        public static int SelectLine(Building_Belt belt)
        {
            if (!belt.Spawned) return 0;
            var map = belt.Map;
            var comp = MapComponent_Belts.For(map);
            if (comp == null) return 0;
            var sim = comp.Sim;
            int added = 0;
            foreach (var cell in sim.LineCells(sim.LineIdAt(belt.Position.ToCell())))
            {
                var b = BeltAt(cell.ToIntVec3(), map);
                if (b == null || Find.Selector.IsSelected(b)) continue;
                Find.Selector.Select(b, playSound: false, forceDesignatorDeselect: false);
                if (Find.Selector.IsSelected(b)) added++;
            }
            return added;
        }

        // ---- placement helpers shared with Designator_BeltPath ----

        /// <summary>The spawned belt on c, or null.</summary>
        public static Building_Belt BeltAt(IntVec3 c, Map map) => MapComponent_Belts.For(map)?.BeltAt(c);

        static bool IsBeltPlan(Thing t)
            => (t.def.IsBlueprint || t.def.IsFrame) && IsBeltDef(t.def.entityDefToBuild as ThingDef);

        /// <summary>Cancels (full refund) belt frames on c that a new belt plan replaces, as Designator_Build does.</summary>
        static void DestroyReplaceableFrames(ThingDef def, IntVec3 c, Map map)
        {
            var list = c.GetThingList(map);
            for (int i = list.Count - 1; i >= 0; i--)
                if (list[i] is Frame frame && IsBeltPlan(frame))
                    frame.Destroy(DestroyMode.Cancel);
        }

        /// <summary>Same sequence as Designator_Build.DesignateSingleCell (non-god branch).</summary>
        public static Blueprint_Build PlaceBeltBlueprint(ThingDef def, IntVec3 c, Rot4 rot, Map map, ThingDef stuff)
        {
            DestroyReplaceableFrames(def, c, map);
            GenSpawn.WipeExistingThings(c, rot, def.blueprintDef, map, DestroyMode.Deconstruct);
            return GenConstruct.PlaceBlueprintForBuild(def, c, map, rot, Faction.OfPlayer, stuff);
        }

        /// <summary>God-mode placement: cancels belt plans on c and spawns the belt.</summary>
        public static Thing SpawnBelt(ThingDef def, IntVec3 c, Rot4 rot, Map map, ThingDef stuff)
        {
            var list = c.GetThingList(map);
            for (int i = list.Count - 1; i >= 0; i--)
                if (IsBeltPlan(list[i])) list[i].Destroy(DestroyMode.Cancel);
            var thing = ThingMaker.MakeThing(def, stuff);
            thing.SetFactionDirect(Faction.OfPlayer);
            return GenSpawn.Spawn(thing, c, map, rot);
        }
    }
}
