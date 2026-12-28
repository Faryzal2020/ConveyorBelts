using System.Collections.Generic;
using System.Linq;
using ConveyorBelts.Sim;
using Xunit;

namespace ConveyorBelts.Tests
{
    public class PortSimTests
    {
        static (BeltSim s, FakeHost h) New(bool motors = false)
        {
            var h = new FakeHost();
            return (new BeltSim(h) { RequireMotors = motors }, h);
        }
        static void Ticks(BeltSim s, int n) { for (int i = 0; i < n; i++) s.Tick(); }

        [Fact] public void Gate_StopsAtCenter_UntilReleased() {
            var (s, _) = New(); s.AddBelt(new(0,0), Dir.East); s.SetGate(new(0,0), true);
            s.TryInsert(new(0,0), Dir.West, 1, 1);
            Ticks(s, 60);
            Assert.Equal(0.5f, s.ItemsAt(new(0,0))[0].Progress);
            Assert.Equal(new[] { (new Cell(0,0), 1L) }, s.GateWaiting.ToArray());
            s.ReleaseGate(new(0,0), 1); Ticks(s, 20);
            Assert.Equal(1f, s.ItemsAt(new(0,0))[0].Progress);
            Assert.Empty(s.GateWaiting);
        }
        [Fact] public void Gate_HeldItemBlocksTheOneBehind() {
            var (s, _) = New(); s.AddBelt(new(0,0), Dir.East); s.SetGate(new(0,0), true);
            s.TryInsert(new(0,0), Dir.West, 1, 1); Ticks(s, 30); s.TryInsert(new(0,0), Dir.West, 2, 1); Ticks(s, 60);
            Assert.Equal(0.5f, s.ItemsAt(new(0,0))[0].Progress);
            Assert.Equal(0f, s.ItemsAt(new(0,0))[1].Progress);
        }
        [Fact] public void Gate_NextTileGatesAgain() {
            var (s, _) = New(); s.AddBelt(new(0,0), Dir.East); s.AddBelt(new(1,0), Dir.East);
            s.SetGate(new(0,0), true); s.SetGate(new(1,0), true);
            s.TryInsert(new(0,0), Dir.West, 1, 1); Ticks(s, 25); s.ReleaseGate(new(0,0), 1); Ticks(s, 80);
            Assert.Equal(0.5f, s.ItemsAt(new(1,0)).Single().Progress);
        }
        [Fact] public void Gate_Off_ItemsPass() {
            var (s, _) = New(); s.AddBelt(new(0,0), Dir.East); s.SetGate(new(0,0), true);
            s.TryInsert(new(0,0), Dir.West, 1, 1); Ticks(s, 30); s.SetGate(new(0,0), false); Ticks(s, 30);
            Assert.Equal(1f, s.ItemsAt(new(0,0))[0].Progress);
        }
        [Fact] public void StoppedLine_ReportsNoGateOrEndWaiting() {
            var (s, _) = New(true); s.AddBelt(new(0,0), Dir.East); s.SetGate(new(0,0), true);
            s.RestoreItem(new(0,0), new BeltItem { Handle = 1, Count = 1, Progress = 0.5f });
            s.Tick();
            Assert.Empty(s.GateWaiting); Assert.Empty(s.EndWaiting);
        }
        [Fact] public void InsertCenter_NeedsFreeCenter() {
            var (s, _) = New(); s.AddBelt(new(0,0), Dir.East);
            Assert.True(s.CanInsertCenter(new(0,0)));
            Assert.True(s.TryInsertCenter(new(0,0), Dir.North, 1, 1));
            Assert.Equal(0.5f, s.ItemsAt(new(0,0))[0].Progress);
            Assert.False(s.CanInsertCenter(new(0,0)));
            Ticks(s, 20);
            Assert.True(s.TryInsertCenter(new(0,0), Dir.North, 2, 1));
            Assert.False(s.TryInsertCenter(new(0,0), Dir.North, 3, 1));
            Assert.Equal(new long[] { 1, 2 }, s.ItemsAt(new(0,0)).Select(i => i.Handle));   // front item first
        }
        [Fact] public void InsertCenter_SkipsThisTilesGate() {
            var (s, _) = New(); s.AddBelt(new(0,0), Dir.East); s.SetGate(new(0,0), true);
            s.TryInsertCenter(new(0,0), Dir.North, 1, 1); Ticks(s, 30);
            Assert.Equal(1f, s.ItemsAt(new(0,0))[0].Progress);
        }
        [Fact] public void InsertCenter_RefusedAboveMaxStack() {
            var (s, _) = New(); s.AddBelt(new(0,0), Dir.East);
            Assert.False(s.TryInsertCenter(new(0,0), Dir.North, 1, 11));
            Assert.False(s.TryInsertCenter(new(0,0), Dir.North, 1, 0));
            Assert.False(s.TryInsertCenter(new(9,9), Dir.North, 1, 1));
            Assert.False(s.CanInsertCenter(new(9,9)));
        }
        [Fact] public void CenterReserved_HoldsIncomingItemsBehind() {
            var (s, _) = New(); s.AddBelt(new(0,0), Dir.East);
            s.SetCenterReserved(new(0,0), true);
            s.TryInsert(new(0,0), Dir.West, 1, 1); Ticks(s, 30);
            Assert.Equal(0f, s.ItemsAt(new(0,0))[0].Progress);
            Assert.True(s.TryInsertCenter(new(0,0), Dir.North, 2, 1));
            s.SetCenterReserved(new(0,0), false); Ticks(s, 10);
            Assert.InRange(s.ItemsAt(new(0,0))[0].Progress, 0.749f, 0.751f);
            Assert.InRange(s.ItemsAt(new(0,0))[1].Progress, 0.249f, 0.251f);
        }
        [Fact] public void CenterReserved_DoesNotStopItemsPastCenter() {
            var (s, _) = New(); s.AddBelt(new(0,0), Dir.East);
            s.RestoreItem(new(0,0), new BeltItem { Handle = 1, Count = 1, Progress = 0.6f });
            s.SetCenterReserved(new(0,0), true); Ticks(s, 20);
            Assert.Equal(1f, s.ItemsAt(new(0,0))[0].Progress);
        }
        [Fact] public void FrontFilter_BlocksHandOver_UntilAllowed() {
            var (s, h) = New(); s.AddBelt(new(0,0), Dir.East); s.AddBelt(new(1,0), Dir.East);
            s.SetFrontFiltered(new(0,0), true); h.Blocked.Add(1);
            s.TryInsert(new(0,0), Dir.West, 1, 1); Ticks(s, 80);
            Assert.Equal(1f, s.ItemsAt(new(0,0)).Single().Progress);
            Assert.Empty(s.EndWaiting);
            h.Blocked.Clear(); Ticks(s, 2);
            Assert.Single(s.ItemsAt(new(1,0)));
        }
        [Fact] public void FrontFilter_NotAskedWhenFlagOff() {
            var (s, h) = New(); s.AddBelt(new(0,0), Dir.East); s.AddBelt(new(1,0), Dir.East);
            h.Blocked.Add(1);
            s.TryInsert(new(0,0), Dir.West, 1, 1); Ticks(s, 45);
            Assert.Single(s.ItemsAt(new(1,0)));
        }
        [Fact] public void RemoveBelt_ReturnsGatedItems() {
            var (s, _) = New(); s.AddBelt(new(0,0), Dir.East); s.SetGate(new(0,0), true);
            s.TryInsert(new(0,0), Dir.West, 1, 4); Ticks(s, 40);
            var dropped = new List<BeltItem>(); s.RemoveBelt(new(0,0), dropped);
            Assert.Equal(4, dropped.Single().Count);
            s.Tick(); Assert.Empty(s.GateWaiting);
        }
        [Fact] public void RestoredItemAtCenter_IsGatedAgain() {
            var (s, _) = New(); s.AddBelt(new(0,0), Dir.East); s.SetGate(new(0,0), true);
            s.RestoreItem(new(0,0), new BeltItem { Handle = 1, Count = 1, Progress = 0.5f });
            s.RestoreItem(new(0,0), new BeltItem { Handle = 2, Count = 1, Progress = 0f });
            s.Tick();
            Assert.Contains((new Cell(0,0), 1L), s.GateWaiting);
        }
        [Fact] public void RestoredItemPastCenter_IsNotGated() {
            var (s, _) = New(); s.AddBelt(new(0,0), Dir.East); s.SetGate(new(0,0), true);
            s.RestoreItem(new(0,0), new BeltItem { Handle = 1, Count = 1, Progress = 0.6f });
            Ticks(s, 30);
            Assert.Equal(1f, s.ItemsAt(new(0,0))[0].Progress);
        }
        [Fact] public void SetBelt_KeepsItemsAndGate() {
            var (s, _) = New(); s.AddBelt(new(0,0), Dir.East); s.SetGate(new(0,0), true);
            s.TryInsert(new(0,0), Dir.West, 1, 1); Ticks(s, 40);
            s.SetBelt(new(0,0), Dir.South); Ticks(s, 5);
            Assert.Equal(0.5f, s.ItemsAt(new(0,0)).Single().Progress);
            Assert.Single(s.GateWaiting);
        }
    }
}
