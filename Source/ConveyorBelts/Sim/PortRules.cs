namespace ConveyorBelts.Sim
{
    public enum GateDecision { Release, Wait, TakeLeft, TakeRight, TakeFront }

    /// <summary>
    /// One way out of a tile, for one item. Open: the side is set to Output (ignored for the front).
    /// Allows: its filter allows the item. HasRoom: its target takes at least part of it now. ArmFree: no cycle running.
    /// </summary>
    public readonly record struct ExitState(bool Open, bool Allows, bool HasRoom, bool ArmFree);

    /// <summary>
    /// What an input found when it looked: Ready = a stack can go onto the centre now; Blocked = the tile cannot take
    /// one this tick (centre taken, the other side's arm is out); Idle = nothing to pull, or the line is stopped.
    /// </summary>
    public enum InputState { Ready, Blocked, Idle }

    /// <summary>The decisions ports make that need no game state (design §4.2, §4.4).</summary>
    public static class PortRules
    {
        /// <summary>
        /// What happens to an item stopped at a tile's centre. frontPort: the head is a port (a machine in front);
        /// otherwise the front is the next belt or the ground and only its filter matters here.
        /// </summary>
        public static GateDecision Decide(ExitState left, ExitState right, bool frontPort, ExitState front, bool preferRight)
        {
            bool l = left.Open && left.Allows && left.HasRoom;
            bool r = right.Open && right.Allows && right.HasRoom;
            // 1. A side output that wants it and has room: the preferred one, else the other; busy arms make it wait.
            if (l || r)
            {
                bool first = preferRight ? r : l, second = preferRight ? l : r;
                bool firstFree = preferRight ? right.ArmFree : left.ArmFree, secondFree = preferRight ? left.ArmFree : right.ArmFree;
                var takeFirst = preferRight ? GateDecision.TakeRight : GateDecision.TakeLeft;
                var takeSecond = preferRight ? GateDecision.TakeLeft : GateDecision.TakeRight;
                if (first && firstFree) return takeFirst;
                if (second && secondFree) return takeSecond;
                return GateDecision.Wait;
            }
            // 2. A front port that allows it: push when the machine has room and the arm is free, else hold it here.
            if (frontPort && front.Allows) return front.HasRoom && front.ArmFree ? GateDecision.TakeFront : GateDecision.Wait;
            // 3. The front is open to it: carry on (a full side never blocks a line whose front is open).
            if (front.Allows) return GateDecision.Release;
            // 4. The front refuses it: wait for a side that allows it; with no exit at all it carries on and sticks at the head.
            return (left.Open && left.Allows) || (right.Open && right.Allows) ? GateDecision.Wait : GateDecision.Release;
        }

        /// <summary>
        /// When an input that did not start a cycle looks again: the next tick while the tile is merely busy (so the arm
        /// keeps up with the belt), after idleRetryTicks when there was nothing to pull (looking is not free).
        /// </summary>
        public static int NextInputTry(int now, InputState state, int idleRetryTicks)
            => state == InputState.Blocked ? now + 1 : state == InputState.Idle ? now + idleRetryTicks : now;

        /// <summary>
        /// The mode an untouched side takes beside a machine. The tiles of a row whose same side faces the same building
        /// form a run of count tiles; index 0 is the most upstream. Outputs open on the first info.Outputs tiles, inputs
        /// on the last info.Inputs; where both would, the output wins. The rest stay closed.
        /// </summary>
        public static PortMode AutoSideMode(RoleInfo info, int index, int count)
        {
            if (index < 0 || index >= count) return PortMode.Disabled;
            if (index < info.Outputs) return PortMode.Output;
            if (index >= count - info.Inputs) return PortMode.Input;
            return PortMode.Disabled;
        }

        /// <summary>
        /// The default for a role (a rule can say otherwise, see RoleInfo.AllowAll): an untouched port facing a pure
        /// producer or consumer allows everything; facing storage or a "both" it allows nothing until the player sets it.
        /// </summary>
        public static bool AutoAllowsAll(MachineRole role) => role == MachineRole.Producer || role == MachineRole.Consumer;

        /// <summary>
        /// Is the tail a port? Behind storage always; behind a producer or a "both" only when its rule opens an input by
        /// default (a bench whose rule opens nothing gets no tail port either). gives: the mod can take items out of it.
        /// </summary>
        public static bool TailOpens(RoleInfo info, bool gives)
        {
            if (!gives) return false;
            if (info.Role == MachineRole.Storage) return true;
            return (info.Role == MachineRole.Producer || info.Role == MachineRole.Both) && info.Inputs > 0;
        }
    }
}
