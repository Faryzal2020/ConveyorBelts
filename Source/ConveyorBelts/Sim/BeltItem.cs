namespace ConveyorBelts.Sim
{
    public struct BeltItem
    {
        public long Handle;
        public int Count;
        public float Progress;
        public Dir EnteredFrom;
        /// <summary>Has passed (or bypasses) this tile's centre gate. False again on every new tile.</summary>
        public bool Cleared;
    }
}
