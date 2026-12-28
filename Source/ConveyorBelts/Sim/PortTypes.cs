namespace ConveyorBelts.Sim
{
    public enum PortMode : byte { Disabled = 0, Input = 1, Output = 2 }

    /// <summary>A belt tile's port directions, relative to the way the belt runs.</summary>
    public enum PortSide : byte { Front = 0, Left = 1, Right = 2 }

    public static class PortSideExt
    {
        public static Dir ToDir(this PortSide s, Dir beltDir)
            => s == PortSide.Left ? beltDir.Left() : s == PortSide.Right ? beltDir.Right() : beltDir;
    }
}
