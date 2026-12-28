using ConveyorBelts.Sim;
using RimWorld;
using UnityEngine;
using Verse;
using Verse.Sound;

namespace ConveyorBelts
{
    /// <summary>
    /// Two-click placement of an underground belt: the first click is the entrance, the second the exit, snapped onto
    /// the straight line from the entrance (TunnelGeom.Snap). Both ports are placed together, with the same stone.
    /// The designator stays selected; right-click / Esc with a pending start clears only the start.
    /// Built on the entrance def, so the stone picker and the research / ideoligion rules are Designator_Build's.
    /// </summary>
    public class Designator_Underground : Designator_Build
    {
        public IntVec3? pendingStart;

        /// <summary>Test-only: stands in for the mouse cell in the ghost preview (the harness cannot move the mouse).</summary>
        internal IntVec3? debugMouseCell;

        /// <summary>Why the last second click was refused (accepted when it placed a pair).</summary>
        public AcceptanceReport lastReport = AcceptanceReport.WasAccepted;

        public Designator_Underground() : base(UndergroundRules.EntranceDef) { }

        public override string Label => "CB_UG_Tool".Translate();
        public override string Desc => "CB_UG_ToolDesc".Translate(UndergroundRules.Props.maxBuried);

        // Null style => DesignatorManager calls DesignateSingleCell on every left mouse-down.
        public override DrawStyleCategoryDef DrawStyleCategory => null;

        // Both clicks are accepted anywhere on the map; the pair is validated as a whole on the second.
        public override AcceptanceReport CanDesignateCell(IntVec3 c) => c.InBounds(Map);

        public override void Selected()
        {
            base.Selected();
            pendingStart = null;
        }

        public override void Deselected()
        {
            base.Deselected();
            pendingStart = null;
            debugMouseCell = null;
        }

        public override void DesignateSingleCell(IntVec3 c)
        {
            if (!pendingStart.HasValue) { pendingStart = c; return; }
            CompletePair(c);
        }

        /// <summary>The pair a second click on mouse would place, and whether it may be placed. Needs a pending start.</summary>
        public (IntVec3 Entrance, IntVec3 Exit, Rot4 Rot, int Buried, AcceptanceReport Report) PairFor(IntVec3 mouse)
        {
            var start = pendingStart.Value;
            var (end, dir, buried) = TunnelGeom.Snap(start.ToCell(), mouse.ToCell(), placingRot.ToDir());
            var rot = dir.ToRot4();
            var exit = end.ToIntVec3();
            return (start, exit, rot, buried, UndergroundRules.CanPlacePair(start, exit, rot, buried, Map));
        }

        /// <summary>
        /// The second click: places both ports (blueprints; built at once in god mode) and clears the start. A refused
        /// click says why and keeps the start, so the player can pick another exit.
        /// </summary>
        public bool CompletePair(IntVec3 mouse)
        {
            if (!pendingStart.HasValue) return false;
            var p = PairFor(mouse);
            lastReport = p.Report;
            if (!p.Report.Accepted)
            {
                Messages.Message(p.Report.Reason, MessageTypeDefOf.RejectInput, historical: false);
                return false;
            }
            pendingStart = null;
            var stuff = StuffDef;
            PlaceOne(UndergroundRules.EntranceDef, p.Entrance, p.Rot, stuff);
            PlaceOne(UndergroundRules.ExitDef, p.Exit, p.Rot, stuff);
            return true;
        }

        // Same sequence as Designator_Build.DesignateSingleCell, for one port.
        void PlaceOne(ThingDef def, IntVec3 c, Rot4 rot, ThingDef stuff)
        {
            var map = Map;
            if (DebugSettings.godMode)
            {
                var thing = ThingMaker.MakeThing(def, stuff);
                thing.SetFactionDirect(Faction.OfPlayer);
                GenSpawn.Spawn(thing, c, map, rot);
            }
            else
            {
                GenSpawn.WipeExistingThings(c, rot, def.blueprintDef, map, DestroyMode.Deconstruct);
                var bp = GenConstruct.PlaceBlueprintForBuild(def, c, map, rot, Faction.OfPlayer, stuff);
                bp.StyleSourcePrecept = sourcePrecept;
                if (bp.StyleSourcePrecept == null) bp.StyleDef = ThingStyleDefNonPreceptSource;
            }
            FleckMaker.ThrowMetaPuffs(GenAdj.OccupiedRect(c, rot, def.Size), map);
        }

        /// <summary>Right-click / Esc with a pending start: clear the start only and consume the event.</summary>
        internal bool TryConsumeCancel(Event ev)
        {
            if (!pendingStart.HasValue || ev == null) return false;
            bool rightDown = ev.type == EventType.MouseDown && ev.button == 1;
            if (!rightDown && !KeyBindingDefOf.Cancel.KeyDownEvent) return false;
            pendingStart = null;
            SoundDefOf.CancelMode.PlayOneShotOnCamera();
            ev.Use();
            return true;
        }

        // DesignationManagerOnGUI (which calls this) runs before DesignatorManager.ProcessInputEvents, which would
        // deselect the tool on right-click / Esc (see Designator_BeltPath).
        public override void DrawMouseAttachments()
        {
            if (TryConsumeCancel(Event.current)) return;
            base.DrawMouseAttachments();
        }

        public override void SelectedProcessInput(Event ev)
        {
            if (TryConsumeCancel(ev)) return;
            base.SelectedProcessInput(ev);
        }

        /// <summary>Beside the mouse: what to click, or the pair's length and whole price, or why it is refused.</summary>
        protected override void DrawPlaceMouseAttachments(float curX, ref float curY)
        {
            if (ArchitectCategoryTab.InfoRect.Contains(UI.MousePositionOnUIInverted)) return;
            string text;
            bool refused = false;
            if (!pendingStart.HasValue) text = "CB_UG_ClickEntrance".Translate();
            else
            {
                var p = PairFor(debugMouseCell ?? UI.MouseCell());
                refused = !p.Report.Accepted;
                if (refused) text = p.Report.Reason;
                else
                {
                    var price = UndergroundRules.PairPrice(p.Buried);
                    text = "CB_UG_Readout".Translate(p.Buried, price.Steel, price.Stuff, StuffDef?.label ?? "?", price.Work.ToStringWorkAmount());
                }
            }
            Text.Font = GameFont.Small;
            var rect = new Rect(curX, curY, 999f, 29f);
            if (refused) GUI.color = Color.red;
            Widgets.Label(rect, text);
            GUI.color = Color.white;
            curY += 29f;
        }

        public override void SelectedUpdate()
        {
            var map = Map;
            if (!map.IsPocketMap) GenDraw.DrawNoBuildEdgeLines();
            var mouse = debugMouseCell ?? UI.MouseCell();
            if (!debugMouseCell.HasValue && ArchitectCategoryTab.InfoRect.Contains(UI.MousePositionOnUIInverted)) return;
            if (!mouse.InBounds(map)) return;
            if (!pendingStart.HasValue)
            {
                Ghost(true, false).DrawFromDef(mouse.ToVector3ShiftedWithAltitude(AltitudeLayer.Blueprint), placingRot, UndergroundRules.EntranceDef);
                return;
            }
            var p = PairFor(mouse);
            bool refused = !p.Report.Accepted;
            Ghost(true, refused).DrawFromDef(p.Entrance.ToVector3ShiftedWithAltitude(AltitudeLayer.Blueprint), p.Rot, UndergroundRules.EntranceDef);
            if (p.Buried < 0 || !p.Exit.InBounds(map)) return;
            Ghost(false, refused).DrawFromDef(p.Exit.ToVector3ShiftedWithAltitude(AltitudeLayer.Blueprint), p.Rot, UndergroundRules.ExitDef);
            GenDraw.DrawLineBetween(p.Entrance.ToVector3Shifted(), p.Exit.ToVector3Shifted(), refused ? SimpleColor.Red : SimpleColor.White);
        }

        readonly Graphic[] ghosts = new Graphic[4];

        /// <summary>The port's icon (it carries the direction arrow), tinted and see-through, as the belt tool's ghost.</summary>
        Graphic Ghost(bool entrance, bool refused)
        {
            ref Graphic g = ref ghosts[(entrance ? 0 : 2) + (refused ? 1 : 0)];
            var def = entrance ? UndergroundRules.EntranceDef : UndergroundRules.ExitDef;
            return g ??= GraphicDatabase.Get<Graphic_Single>(def.graphicData.texPath, ShaderDatabase.Transparent,
                def.graphicData.drawSize, refused ? CannotPlaceColor : CanPlaceColor);
        }
    }
}
