using System.Collections.Generic;
using ConveyorBelts.Sim;
using UnityEngine;
using Verse;

namespace ConveyorBelts
{
    /// <summary>
    /// Config tab, top block: the belt's directions laid out as the belt sees them. Front is always on top, left and
    /// right are the belt's own sides, Back (the tail port) appears underneath while it exists; the picture does not turn when the belt does. Each direction shows what it
    /// faces and a filter button (which picks the direction the filter editor below edits); the sides also have a mode
    /// button. The widgets only call the belt's operations (SetMode, SelectedSide, RotateClockwise).
    /// </summary>
    public class Section_PortCompass : PortTabSection
    {
        const float BlockW = 176f;
        const float LineH = 20f;
        const float BtnH = 26f;
        const float Gap = 6f;
        const float IconSize = 72f;
        const float FrontH = 2f * LineH + BtnH;
        const float SideH = 2f * LineH + 2f * BtnH + 2f;

        static Texture2D beltIcon, rotateIcon;

        readonly Building_Belt belt;

        public Section_PortCompass(Building_Belt belt) { this.belt = belt; }

        public static string SideLabel(PortSide s)
            => (s == PortSide.Left ? "CB_PortLeft" : s == PortSide.Right ? "CB_PortRight" : s == PortSide.Back ? "CB_PortBack" : "CB_PortFront").Translate();

        public static string ModeLabel(PortMode m)
            => (m == PortMode.Input ? "CB_ModeInput" : m == PortMode.Output ? "CB_ModeOutput" : "CB_ModeDisabled").Translate();

        /// <summary>The Back block is there only while the tail is a port.</summary>
        public override float Height(float width) => FrontH + Gap + SideH + (belt.TailPortActive ? Gap + FrontH : 0f);

        public override float Draw(Rect rect)
        {
            beltIcon ??= ContentFinder<Texture2D>.Get("ConveyorBelts/Belt/Icon");
            rotateIcon ??= ContentFinder<Texture2D>.Get("ConveyorBelts/UI/RotateMotor");
            float x = rect.x, w = rect.width, y = rect.y;
            Text.Font = GameFont.Small;

            // Rotate: top right.
            var rot = new Rect(x + w - 96f, y, 96f, BtnH);
            if (Widgets.ButtonText(rot, "CB_Rotate".Translate())) belt.RotateClockwise();

            // Front: centred on top.
            DrawBlock(new Rect(x + (w - BlockW) / 2f, y, BlockW, FrontH), PortSide.Front, TextAnchor.MiddleCenter);
            y += FrontH + Gap;

            // Left and right, the belt between them.
            DrawBlock(new Rect(x, y, BlockW, SideH), PortSide.Left, TextAnchor.MiddleLeft);
            DrawBlock(new Rect(x + w - BlockW, y, BlockW, SideH), PortSide.Right, TextAnchor.MiddleLeft);
            GUI.DrawTexture(new Rect(x + (w - IconSize) / 2f, y + (SideH - IconSize) / 2f, IconSize, IconSize), beltIcon);
            y += SideH;

            // Back (the tail): centred underneath, only while a producer or storage is behind the belt.
            if (belt.TailPortActive)
            {
                y += Gap;
                DrawBlock(new Rect(x + (w - BlockW) / 2f, y, BlockW, FrontH), PortSide.Back, TextAnchor.MiddleCenter);
                y += FrontH;
            }

            Text.Anchor = TextAnchor.UpperLeft;
            GUI.color = Color.white;
            return y - rect.y;
        }

        void DrawBlock(Rect r, PortSide side, TextAnchor anchor)
        {
            float y = r.y;
            Text.Anchor = anchor;
            Widgets.Label(new Rect(r.x, y, r.width, LineH), SideLabel(side));
            y += LineH;
            GUI.color = Color.gray;
            string sees = belt.Sees(side) ?? "CB_None".Translate();
            Widgets.Label(new Rect(r.x, y, r.width, LineH), "CB_PortSees".Translate(sees).ToString().Truncate(r.width));
            GUI.color = Color.white;
            y += LineH;
            Text.Anchor = TextAnchor.UpperLeft;

            if (side == PortSide.Left || side == PortSide.Right)
            {
                if (Widgets.ButtonText(new Rect(r.x, y, r.width, BtnH), ModeLabel(belt.Port(side).Mode)))
                {
                    var options = new List<FloatMenuOption>();
                    foreach (var m in new[] { PortMode.Disabled, PortMode.Input, PortMode.Output })
                    {
                        var mode = m;
                        options.Add(new FloatMenuOption(ModeLabel(mode), () => belt.SetMode(side, mode)));
                    }
                    Find.WindowStack.Add(new FloatMenu(options));
                }
                y += BtnH + 2f;
            }

            var filter = new Rect(r.x, y, r.width, BtnH);
            if (Widgets.ButtonText(filter, belt.FilterSummary(side))) belt.SelectedSide = side;
            if (belt.SelectedSide == side) Widgets.DrawBox(filter, 2);
        }
    }
}
