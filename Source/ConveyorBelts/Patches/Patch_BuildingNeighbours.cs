using HarmonyLib;
using Verse;

namespace ConveyorBelts
{
    /// <summary>
    /// Belts open ports by themselves next to machines, so they must hear when a building next to them appears or
    /// goes. Belts tell their own neighbours (Building_Belt), every other building is caught here.
    /// </summary>
    static class BeltNeighbours
    {
        /// <summary>Refreshes every belt on a cell edge-adjacent to rect.</summary>
        public static void Notify(Map map, CellRect rect)
        {
            var comp = MapComponent_Belts.For(map);
            if (comp == null || comp.AllBelts.Count == 0) return;
            for (int x = rect.minX; x <= rect.maxX; x++)
            {
                comp.BeltAt(new IntVec3(x, 0, rect.minZ - 1))?.RefreshNeighbours();
                comp.BeltAt(new IntVec3(x, 0, rect.maxZ + 1))?.RefreshNeighbours();
            }
            for (int z = rect.minZ; z <= rect.maxZ; z++)
            {
                comp.BeltAt(new IntVec3(rect.minX - 1, 0, z))?.RefreshNeighbours();
                comp.BeltAt(new IntVec3(rect.maxX + 1, 0, z))?.RefreshNeighbours();
            }
        }
    }

    [HarmonyPatch(typeof(Building), nameof(Building.SpawnSetup))]
    static class Patch_BuildingSpawned
    {
        static void Postfix(Building __instance, Map map, bool respawningAfterLoad)
        {
            // After a load every belt is looked at once on the first tick (MapComponent_Belts.RefreshAllBeltsSoon).
            if (respawningAfterLoad || __instance is Building_Belt || map == null) return;
            BeltNeighbours.Notify(map, __instance.OccupiedRect());
        }
    }

    [HarmonyPatch(typeof(Building), nameof(Building.DeSpawn))]
    static class Patch_BuildingDespawned
    {
        static void Prefix(Building __instance, out (Map Map, CellRect Rect) __state)
        {
            __state = __instance.Spawned && !(__instance is Building_Belt) ? (__instance.Map, __instance.OccupiedRect()) : (null, default);
        }

        static void Postfix((Map Map, CellRect Rect) __state)
        {
            if (__state.Map != null) BeltNeighbours.Notify(__state.Map, __state.Rect);
        }
    }
}
