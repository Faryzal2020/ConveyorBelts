using RimWorld;
using Verse;

namespace ConveyorBelts
{
    public class ConveyorBeltsMod : Mod
    {
        public ConveyorBeltsMod(ModContentPack content) : base(content)
        {
            new HarmonyLib.Harmony("faryzal2020.conveyorbelts").PatchAll(typeof(ConveyorBeltsMod).Assembly);
            Log.Message("[ConveyorBelts] loaded v2");
        }
    }

    /// <summary>
    /// The belt def has canGenerateDefaultDesignator=false in XML so the architect tab shows only the two-click
    /// Designator_BeltPath button. But vanilla Ideo.MembersCanBuild refuses any def with that flag false
    /// (unless a meme/style/precept lists it), so colonists of a non-classic ideoligion would never build belts.
    /// Once the designation categories have resolved their designators (that happens before static
    /// constructors run), set the flag back to true; any default Designator_Build that slipped in is removed.
    /// </summary>
    [StaticConstructorOnStartup]
    static class BeltDefFixups
    {
        static BeltDefFixups()
        {
            BeltGizmos.BeltDef.canGenerateDefaultDesignator = true;
            UndergroundRules.EntranceDef.canGenerateDefaultDesignator = true;
            UndergroundRules.ExitDef.canGenerateDefaultDesignator = true;
            // Underground ports: work is fixed by their def extension, not by the stone they are made of.
            var work = StatDefOf.WorkToBuild;
            work.parts ??= new System.Collections.Generic.List<StatPart>();
            work.parts.Add(new StatPart_UndergroundWork { parentStat = work });
            int removed = 0;
            foreach (var cat in DefDatabase<DesignationCategoryDef>.AllDefs)
                removed += cat.AllResolvedDesignators?.RemoveAll(d => d is Designator_Build b && !(d is Designator_BeltPath) && !(d is Designator_Underground)
                                                                    && b.PlacingDef is ThingDef td && BeltGizmos.IsBeltDef(td)) ?? 0;
            if (removed > 0) Log.Warning($"[ConveyorBelts] removed {removed} default belt designators");
        }
    }
}
