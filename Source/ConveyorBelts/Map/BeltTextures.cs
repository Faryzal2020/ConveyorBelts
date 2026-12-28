using System.Collections.Generic;
using UnityEngine;
using Verse;

namespace ConveyorBelts
{
    /// <summary>
    /// The animation sets (design §6). A set is a folder of frames named 0, 1, 2…, each 256×256 and authored for a
    /// belt heading north; the code rotates them. Belt sets paint half a tile each (tail = back half, head = front
    /// half); the port set is the arm, authored as the front port.
    /// </summary>
    [StaticConstructorOnStartup]
    public static class BeltTextures
    {
        const string Root = "ConveyorBelts/";

        public static readonly Material[] TailEnd = LoadSet(Root + "Belt/Tail_End");
        public static readonly Material[] TailMid = LoadSet(Root + "Belt/Tail_Mid");
        public static readonly Material[] HeadEnd = LoadSet(Root + "Belt/Head_End");
        public static readonly Material[] HeadMid = LoadSet(Root + "Belt/Head_Mid");
        public static readonly Material[] Port = LoadSet(Root + "Port");

        /// <summary>How many frames one loop of the belt animation has (the smallest belt set decides).</summary>
        public static readonly int BeltFrames = Mathf.Min(Mathf.Min(TailEnd.Length, TailMid.Length), Mathf.Min(HeadEnd.Length, HeadMid.Length));

        /// <summary>
        /// One material per frame: folder/0, folder/1, … until a number is missing. Never empty, so a frame index
        /// below Length is always safe; a missing set shows the engine's bad-texture material.
        /// </summary>
        public static Material[] LoadSet(string folder)
        {
            var list = new List<Material>();
            for (int i = 0; i < 64; i++)
            {
                var tex = ContentFinder<Texture2D>.Get(folder + "/" + i, reportFailure: false);
                if (tex == null) break;
                list.Add(MaterialPool.MatFrom(tex, ShaderDatabase.Transparent, Color.white));
            }
            if (list.Count == 0)
            {
                Log.Error($"[CB] no frames in Textures/{folder} (expected 0.png, 1.png, …)");
                list.Add(BaseContent.BadMat);
            }
            return list.ToArray();
        }
    }
}
