using System.Collections.Generic;
using ConveyorBelts.Sim;
using HarmonyLib;
using RimWorld;
using UnityEngine;
using Verse;
using Verse.AI;

namespace ConveyorBelts
{
    // The game prices a building by its def. An underground pair costs more the longer it is, and the buried tiles'
    // share is charged to the entrance (colonists cannot deliver to tiles under a wall). None of the cost lookups is
    // virtual, so each one gets a postfix that acts only on underground ports. Materials are added to the def's cost;
    // work is added to the port work that StatPart_UndergroundWork puts in place of the stone-multiplied figure.

    [HarmonyPatch(typeof(Blueprint_Build), nameof(Blueprint_Build.TotalMaterialCost))]
    static class Patch_UndergroundBlueprintCost
    {
        static void Postfix(Blueprint_Build __instance, ref List<ThingDefCountClass> __result)
        {
            int n = UndergroundRules.BuriedFor(__instance);
            if (n > 0) __result = UndergroundRules.WithTunnelShare(__result, __instance.stuffToUse, n);
        }
    }

    [HarmonyPatch(typeof(Blueprint_Build), "WorkTotal", MethodType.Getter)]
    static class Patch_UndergroundBlueprintWork
    {
        static void Postfix(Blueprint_Build __instance, ref float __result)
        {
            int n = UndergroundRules.BuriedFor(__instance);
            if (n > 0) __result += n * UndergroundRules.Props.workPerTile;
        }
    }

    [HarmonyPatch(typeof(Frame), nameof(Frame.TotalMaterialCost))]
    static class Patch_UndergroundFrameCost
    {
        static void Postfix(Frame __instance, ref List<ThingDefCountClass> __result)
        {
            int n = UndergroundRules.BuriedFor(__instance);
            if (n > 0) __result = UndergroundRules.WithTunnelShare(__result, __instance.Stuff, n);
        }
    }

    [HarmonyPatch(typeof(Frame), nameof(Frame.WorkToBuild), MethodType.Getter)]
    static class Patch_UndergroundFrameWork
    {
        static void Postfix(Frame __instance, ref float __result)
        {
            int n = UndergroundRules.BuriedFor(__instance);
            if (n > 0) __result += n * UndergroundRules.Props.workPerTile;
        }
    }

    /// <summary>What a finished entrance gives back (deconstruct, cancel) includes the tunnel's share.</summary>
    [HarmonyPatch(typeof(CostListCalculator), nameof(CostListCalculator.CostListAdjusted), new[] { typeof(Thing) })]
    static class Patch_UndergroundRefund
    {
        static void Postfix(Thing thing, ref List<ThingDefCountClass> __result)
        {
            if (!(thing is Building_UndergroundPort port) || port.End != TunnelEnd.Entrance) return;
            int n = port.RefundBuried;
            if (n > 0) __result = UndergroundRules.WithTunnelShare(__result, port.Stuff, n);
        }
    }

    /// <summary>Deconstructing either port takes the whole pair's work; the game's 3000 cap does not apply to it.</summary>
    [HarmonyPatch(typeof(JobDriver_Deconstruct), "TotalNeededWork", MethodType.Getter)]
    static class Patch_UndergroundDeconstructWork
    {
        static void Postfix(JobDriver_Deconstruct __instance, ref float __result)
        {
            if (__instance.job?.targetA.Thing is Building_UndergroundPort port) __result = Mathf.Max(20f, port.PairWork);
        }
    }
}
