using ConveyorBelts.Sim;
using HarmonyLib;
using RimWorld;
using Verse;

namespace ConveyorBelts
{
    /// <summary>
    /// A port never stands alone, also while it is only planned: when a port blueprint or frame is cancelled,
    /// deconstructed or destroyed, the other half (blueprint, frame or finished port) is cancelled with a full refund.
    /// A blueprint turning into a frame, a frame into a building (both Vanish) and a failed construction attempt
    /// (the frame falls back to a blueprint) are not removals. Finished ports handle themselves
    /// (Building_UndergroundPort.Destroy).
    /// </summary>
    static class UndergroundPlanRemoval
    {
        public static bool IsRemoval(DestroyMode mode)
            => mode == DestroyMode.Cancel || mode == DestroyMode.Deconstruct || mode == DestroyMode.KillFinalize;

        /// <summary>An underground port (in any form) that its partner's removal has already destroyed.</summary>
        public static bool AlreadyGone(Thing t) => t != null && t.Destroyed && UndergroundRules.EndOfThing(t) != TunnelEnd.None;

        /// <summary>Before the plan goes: its partner by position, and the tunnel length the pair had.</summary>
        public static void Before(Thing plan, DestroyMode mode, out (Thing Partner, int Buried) state)
        {
            state = default;
            if (UndergroundRules.RemovingPair || !IsRemoval(mode) || plan == null || !plan.Spawned) return;
            if (UndergroundRules.EndOfThing(plan) == TunnelEnd.None) return;
            var partner = UndergroundRules.PartnerOf(plan, out int buried);
            state = (partner, buried);
        }

        public static void After((Thing Partner, int Buried) state)
        {
            var partner = state.Partner;
            if (partner == null || partner.Destroyed) return;
            // A finished entrance paid for the tunnel: its full refund includes that share.
            if (partner is Building_UndergroundPort port) port.RememberBuried(state.Buried);
            UndergroundRules.RemovingPair = true;
            try { partner.Destroy(DestroyMode.Cancel); }
            finally { UndergroundRules.RemovingPair = false; }
        }
    }

    // With both halves selected, the game runs Cancel (or god-mode Deconstruct) once per selected thing. The first
    // call takes the partner with it, so the second would be told to destroy a destroyed thing, which logs an error.
    [HarmonyPatch(typeof(Designator_Cancel), nameof(Designator_Cancel.DesignateThing))]
    static class Patch_UndergroundCancelTwice
    {
        static bool Prefix(Thing t) => !UndergroundPlanRemoval.AlreadyGone(t);
    }

    [HarmonyPatch(typeof(Designator_Deconstruct), nameof(Designator_Deconstruct.DesignateThing))]
    static class Patch_UndergroundDeconstructTwice
    {
        static bool Prefix(Thing t) => !UndergroundPlanRemoval.AlreadyGone(t);
    }

    [HarmonyPatch(typeof(Blueprint_Build), nameof(Blueprint_Build.DeSpawn))]
    static class Patch_UndergroundBlueprintGone
    {
        static void Prefix(Blueprint_Build __instance, DestroyMode mode, out (Thing Partner, int Buried) __state)
            => UndergroundPlanRemoval.Before(__instance, mode, out __state);

        static void Postfix((Thing Partner, int Buried) __state) => UndergroundPlanRemoval.After(__state);
    }

    [HarmonyPatch(typeof(Frame), nameof(Frame.Destroy))]
    static class Patch_UndergroundFrameGone
    {
        static void Prefix(Frame __instance, DestroyMode mode, out (Thing Partner, int Buried) __state)
            => UndergroundPlanRemoval.Before(__instance, mode, out __state);

        static void Postfix((Thing Partner, int Buried) __state) => UndergroundPlanRemoval.After(__state);
    }
}
