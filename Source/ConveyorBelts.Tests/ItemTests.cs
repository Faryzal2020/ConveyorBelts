using System.Collections.Generic;
using System.Linq;
using ConveyorBelts.Sim;
using Xunit;

namespace ConveyorBelts.Tests
{
    public class ItemTests
    {
        static (BeltSim s, FakeHost h) New(bool motors = false)
        {
            var h = new FakeHost();
            return (new BeltSim(h) { RequireMotors = motors }, h);
        }
        static void DrainEnds(BeltSim s) { foreach (var (c, h) in s.EndWaiting.ToArray()) s.TryRemoveItem(c, h, out _); }
        static void Ticks(BeltSim s, int n) { for (int i = 0; i < n; i++) s.Tick(); }
        static void Near(float expected, float actual) => Assert.InRange(actual, expected - 1e-3f, expected + 1e-3f);

        [Fact] public void Item_MovesAtTierSpeed()
        {
            var (s, _) = New(); s.AddBelt(new(0,0), Dir.East);
            Assert.True(s.TryInsert(new(0,0), Dir.West, 1, 1));
            Ticks(s, 20);
            Near(0.5f, s.ItemsAt(new(0,0))[0].Progress);
        }
        [Fact] public void Item_TransfersToNextBelt()
        {
            var (s, _) = New();
            s.AddBelt(new(0,0), Dir.East); s.AddBelt(new(1,0), Dir.East);
            s.TryInsert(new(0,0), Dir.West, 1, 1);
            Ticks(s, 39);
            Assert.Single(s.ItemsAt(new(0,0)));
            Near(0.975f, s.ItemsAt(new(0,0))[0].Progress);
            Ticks(s, 2);
            Assert.Empty(s.ItemsAt(new(0,0)));
            var it = s.ItemsAt(new(1,0)).Single();
            Assert.Equal(Dir.West, it.EnteredFrom);
            Assert.True(it.Progress < 0.05f);
        }
        [Fact] public void Item_StopsAtEndWithNoTarget()
        {
            var (s, _) = New(); s.AddBelt(new(0,0), Dir.East);
            s.TryInsert(new(0,0), Dir.West, 1, 1);
            Ticks(s, 200);
            Assert.Equal(1f, s.ItemsAt(new(0,0)).Single().Progress);
        }
        [Fact] public void TryGetEndItem_OnlyAtTileEnd()
        {
            var (s, _) = New(); s.AddBelt(new(0,0), Dir.East);
            Assert.True(s.TryInsert(new(0,0), Dir.West, 7, 3));
            Ticks(s, 20);
            Assert.False(s.TryGetEndItem(new(0,0), out _));
            Ticks(s, 21);
            Assert.True(s.TryGetEndItem(new(0,0), out var it));
            Assert.Equal(7, it.Handle);
            Assert.Equal(3, it.Count);
            Assert.False(s.TryGetEndItem(new(1,0), out _));
        }
        [Fact] public void Insert_RespectsMinGap()
        {
            var (s, _) = New(); s.AddBelt(new(0,0), Dir.East);
            Assert.True(s.TryInsert(new(0,0), Dir.West, 1, 1));
            Assert.False(s.TryInsert(new(0,0), Dir.West, 2, 1));
            Ticks(s, 20);
            Assert.True(s.TryInsert(new(0,0), Dir.West, 2, 1));
            Assert.False(s.TryInsert(new(0,0), Dir.West, 3, 1));
        }
        [Fact] public void Insert_RefusedFromFrontSide()
        {
            var (s, _) = New(); s.AddBelt(new(0,0), Dir.East);
            Assert.False(s.TryInsert(new(0,0), Dir.East, 1, 1));
            Assert.False(s.TryInsert(new(5,5), Dir.West, 1, 1));
        }
        [Fact] public void Insert_RefusedAboveMaxStack()
        {
            var (s, _) = New(); s.AddBelt(new(0,0), Dir.East);
            Assert.Equal(10, s.MaxStackAt(new(0,0)));
            Assert.False(s.TryInsert(new(0,0), Dir.West, 1, 11));
            Assert.True(s.TryInsert(new(0,0), Dir.West, 1, 10));
        }
        [Fact] public void HeadOn_DoesNotTransfer()
        {
            var (s, _) = New();
            s.AddBelt(new(0,0), Dir.East); s.AddBelt(new(1,0), Dir.West);
            s.TryInsert(new(0,0), Dir.West, 1, 1);
            Ticks(s, 200);
            Assert.Equal(1f, s.ItemsAt(new(0,0)).Single().Progress);
            Assert.Empty(s.ItemsAt(new(1,0)));
        }
        [Fact] public void SideMerge_IsRoundRobin()
        {
            var (s, _) = New();
            s.AddBelt(new(0,0), Dir.East); s.AddBelt(new(1,0), Dir.East); s.AddBelt(new(2,0), Dir.East);
            s.AddBelt(new(1,1), Dir.South);
            int west = 0, north = 0; long id = 1;
            for (int t = 0; t < 1200; t++)
            {
                s.TryInsert(new(0,0), Dir.West, id++, 1);
                s.TryInsert(new(1,1), Dir.North, id++, 1);
                s.Tick(); DrainEnds(s);
                foreach (var it in s.ItemsAt(new(1,0)))
                    if (it.Progress == 0f) { if (it.EnteredFrom == Dir.West) west++; else if (it.EnteredFrom == Dir.North) north++; }
            }
            Assert.True(west > 0 && north > 0);
            Assert.True(System.Math.Abs(west - north) <= 1, $"west={west} north={north}");
        }
        [Fact] public void StoppedLine_Freezes_ThenRuns()
        {
            var (s, _) = New(true); s.AddBelt(new(0,0), Dir.East);
            s.TryInsert(new(0,0), Dir.West, 1, 1);
            Ticks(s, 30);
            Assert.Equal(0f, s.ItemsAt(new(0,0))[0].Progress);
            s.AddMotor(new(0,1), Dir.South, Tiers.Basic); s.SetMotorPowered(new(0,1), true);
            Ticks(s, 20);
            Near(0.5f, s.ItemsAt(new(0,0))[0].Progress);
        }
        [Fact] public void StoppedLine_StillAcceptsAtEntry()
        {
            var (s, _) = New(true);
            s.AddBelt(new(0,0), Dir.East); s.AddBelt(new(1,0), Dir.North);
            s.AddMotor(new(0,1), Dir.South, Tiers.Basic); s.SetMotorPowered(new(0,1), true);
            s.TryInsert(new(0,0), Dir.West, 1, 1);
            Ticks(s, 45);
            var it = s.ItemsAt(new(1,0)).Single();
            Assert.Equal(Dir.West, it.EnteredFrom);
            Assert.Equal(0f, it.Progress);
        }
        [Fact] public void TryInsert_RejectsNonPositiveCount()
        {
            var (s, _) = New(); s.AddBelt(new(0,0), Dir.East);
            Assert.False(s.TryInsert(new(0,0), Dir.West, 1, 0));
            Assert.False(s.TryInsert(new(0,0), Dir.West, 2, -3));
            Assert.Empty(s.ItemsAt(new(0,0)));
        }
        [Fact] public void RemoveBelt_ReturnsItems()
        {
            var (s, _) = New(); s.AddBelt(new(0,0), Dir.East);
            s.TryInsert(new(0,0), Dir.West, 1, 1); Ticks(s, 20); s.TryInsert(new(0,0), Dir.West, 2, 1);
            var dropped = new List<BeltItem>();
            s.RemoveBelt(new(0,0), dropped);
            Assert.Equal(new long[] { 1, 2 }, dropped.Select(i => i.Handle).OrderBy(x => x));
            Assert.Empty(s.ItemsAt(new(0,0)));
        }
        [Fact] public void TryRemoveItem_ByHandle()
        {
            var (s, _) = New(); s.AddBelt(new(0,0), Dir.East);
            s.TryInsert(new(0,0), Dir.West, 1, 1); Ticks(s, 20); s.TryInsert(new(0,0), Dir.West, 2, 3);
            Assert.False(s.TryRemoveItem(new(0,0), 99, out _));
            Assert.True(s.TryRemoveItem(new(0,0), 2, out var it));
            Assert.Equal(3, it.Count);
            Assert.Equal(1L, s.ItemsAt(new(0,0)).Single().Handle);
        }
        [Fact] public void RestoreItem_NoBelt_ReturnsFalse()
        {
            var (s, _) = New(); s.AddBelt(new(0,0), Dir.East);
            Assert.False(s.RestoreItem(new(3,3), new BeltItem { Handle = 1, Count = 1 }));
            Assert.True(s.RestoreItem(new(0,0), new BeltItem { Handle = 1, Count = 1, Progress = 0.3f, EnteredFrom = Dir.West }));
            Assert.True(s.RestoreItem(new(0,0), new BeltItem { Handle = 2, Count = 1, Progress = 0.9f, EnteredFrom = Dir.West }));
            Assert.Equal(2L, s.ItemsAt(new(0,0))[0].Handle);   // front item first
        }

        [Fact] public void StoppedReceiver_NoOverlapAtBoundary()
        {
            var (s, _) = New(true);
            s.AddBelt(new(0,0), Dir.East); s.AddBelt(new(1,0), Dir.North);
            s.AddMotor(new(0,1), Dir.South, Tiers.Basic); s.SetMotorPowered(new(0,1), true);
            s.RestoreItem(new(1,0), new BeltItem { Handle = 1, Count = 1, Progress = 0f, EnteredFrom = Dir.West });
            s.TryInsert(new(0,0), Dir.West, 2, 1);
            Ticks(s, 200);
            Near(0.5f, s.ItemsAt(new(0,0)).Single().Progress);
            Assert.Single(s.ItemsAt(new(1,0)));
        }
        [Fact] public void EndWaiting_ListsOpenEndsOnly()
        {
            var (s, _) = New();
            s.AddBelt(new(0,0), Dir.East); s.AddBelt(new(0,2), Dir.East); s.AddBelt(new(1,2), Dir.West);   // second is head-on
            s.TryInsert(new(0,0), Dir.West, 1, 1); s.TryInsert(new(0,2), Dir.West, 2, 1);
            Ticks(s, 45);
            Assert.Equal(new[] { (new Cell(0,0), 1L) }, s.EndWaiting.ToArray());
        }
        [Fact] public void LineSplit_FastLineIntoBasicLine()
        {
            var (s, h) = New(true);
            s.AddBelt(new(0,0), Dir.East); s.AddBelt(new(1,0), Dir.North);
            s.AddMotor(new(0,1), Dir.South, Tiers.Express); s.SetMotorPowered(new(0,1), true);
            s.AddMotor(new(2,0), Dir.West, Tiers.Basic); s.SetMotorPowered(new(2,0), true);
            Assert.True(s.TryInsert(new(0,0), Dir.West, 5, 75));
            Ticks(s, 11);
            Assert.Equal(10, s.ItemsAt(new(1,0)).Single().Count);
            Assert.Equal(65, s.ItemsAt(new(0,0)).Single().Count);
            Assert.Contains(h.Splits, x => x.Handle == 5 && x.Count == 10);
        }
        [Fact] public void FasterMotorAdded_NewSpeedApplies_ItemsKept()
        {
            var (s, _) = New(true); s.AddBelt(new(0,0), Dir.East);
            s.AddMotor(new(0,1), Dir.South, Tiers.Basic); s.SetMotorPowered(new(0,1), true);
            s.TryInsert(new(0,0), Dir.West, 1, 1); Ticks(s, 10);
            float before = s.ItemsAt(new(0,0))[0].Progress;
            s.AddMotor(new(0,-1), Dir.North, Tiers.Express); s.SetMotorPowered(new(0,-1), true); s.Tick();
            Near(before + 0.1f, s.ItemsAt(new(0,0))[0].Progress);
        }
        [Fact] public void FastLineIntoBasicLine_KeepsHalfTileGap()
        {
            var (s, _) = New(true);
            s.AddBelt(new(0,0), Dir.East); s.AddBelt(new(1,0), Dir.North);
            s.AddMotor(new(0,1), Dir.South, Tiers.Fast); s.SetMotorPowered(new(0,1), true);
            s.AddMotor(new(2,0), Dir.West, Tiers.Basic); s.SetMotorPowered(new(2,0), true);
            long id = 1;
            for (int t = 0; t < 600; t++)
            {
                s.TryInsert(new(0,0), Dir.West, id++, 1);
                s.Tick(); DrainEnds(s);
                var up = s.ItemsAt(new(0,0)); var down = s.ItemsAt(new(1,0));
                if (up.Count > 0 && down.Count > 0)
                    Assert.True((1f - up[0].Progress) + down[down.Count - 1].Progress >= 0.5f - 1e-4f, $"tick {t}");
                if (up.Count == 2) Assert.True(up[0].Progress - up[1].Progress >= 0.5f - 1e-4f);
                if (down.Count == 2) Assert.True(down[0].Progress - down[1].Progress >= 0.5f - 1e-4f);
            }
        }

        static BeltSim Ring(int items)
        {
            var (s, _) = New();
            s.AddBelt(new(0,0), Dir.East); s.AddBelt(new(1,0), Dir.North);
            s.AddBelt(new(1,1), Dir.West); s.AddBelt(new(0,1), Dir.South);
            var cells = new[] { new Cell(0,0), new Cell(1,0), new Cell(1,1), new Cell(0,1) };
            var from = new[] { Dir.West, Dir.South, Dir.East, Dir.North };
            long h = 1; int left = items;
            for (int k = 0; k < 2 && left > 0; k++)
                for (int i = 0; i < 4 && left > 0; i++, left--)
                    s.RestoreItem(cells[i], new BeltItem { Handle = h++, Count = 1, Progress = k == 0 ? 0.9f : 0.4f, EnteredFrom = from[i] });
            return s;
        }
        [Fact] public void Ring_FullRingKeepsItems()
        {
            var s = Ring(8);
            Ticks(s, 600);
            Assert.Equal(8, s.AllItems().Count());
        }
        [Fact] public void Ring_SevenItemsCirculate()
        {
            var s = Ring(7);
            var before = s.AllItems().ToDictionary(x => x.Item.Handle, x => x.Cell);
            Ticks(s, 600);
            var after = s.AllItems().ToList();
            Assert.Equal(7, after.Count);
            Assert.Contains(after, x => before[x.Item.Handle] != x.Cell);
        }
    }
}
