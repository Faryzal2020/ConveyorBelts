namespace ConveyorBelts.Sim
{
    public interface IBeltHost
    {
        /// <summary>Returns a new handle carrying <paramref name="count"/>; the old handle keeps the rest.</summary>
        long Split(long handle, int count);

        /// <summary>
        /// May this item leave the belt through its head? Asked only for tiles flagged with SetFrontFiltered, before a
        /// hand-over to the next belt. Called inside Tick: must not change the sim.
        /// </summary>
        bool MayLeaveFront(Cell belt, long handle);
    }
}
