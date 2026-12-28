using System.Collections.Generic;
using System.Linq;
using ConveyorBelts.Sim;
using Xunit;

namespace ConveyorBelts.Tests
{
    /// <summary>Underground tunnels in the sim: a linked entrance is a long tile whose front is the exit.</summary>
    public class TunnelTests
    {
        static (BeltSim s, FakeHost h) New(bool motors = false)
        {
            var h = new FakeHost();
            return (new BeltSim(h) { RequireMotors = motors }, h);
        }
        static void Ticks(BeltSim s, int n) { for (int i = 0; i < n; i++) s.Tick(); }
        static void Near(float expected, float actual) => Assert.InRange(actual, expected - 1e-3f, expected + 1e-3f);

        /// <summary>East-heading entrance at (x,0) and exit at (x+n+1,0), linked: n buried tiles between them.</summary>
        internal static (Cell In, Cell Out) Tunnel(BeltSim s, int n, int x = 1)
        {
            var i = new Cell(x, 0); var o = new Cell(x + n + 1, 0);
            s.AddBelt(i, Dir.East); s.AddBelt(o, Dir.East);
            s.SetTunnelEnd(i, TunnelEnd.Entrance); s.SetTunnelEnd(o, TunnelEnd.Exit);
            Assert.True(s.LinkTunnel(i, o));
            return (i, o);
        }

        [Fact] public void Link_RequiresMarkedEndsInLine() {
            var (s, _) = New();
            s.AddBelt(new(1,0), Dir.East); s.AddBelt(new(2,0), Dir.East); s.AddBelt(new(5,0), Dir.East);
            s.AddBelt(new(5,3), Dir.East); s.AddBelt(new(7,0), Dir.North);
            s.SetTunnelEnd(new(1,0), TunnelEnd.Entrance);
            Assert.False(s.LinkTunnel(new(1,0), new(5,0)));                 // exit not marked
            foreach (var c in new[] { new Cell(2,0), new Cell(5,0), new Cell(5,3), new Cell(7,0) }) s.SetTunnelEnd(c, TunnelEnd.Exit);
            Assert.False(s.LinkTunnel(new(1,0), new(2,0)));                 // nothing buried
            Assert.False(s.LinkTunnel(new(1,0), new(5,3)));                 // not in line
            Assert.False(s.LinkTunnel(new(1,0), new(7,0)));                 // other direction
            Assert.False(s.LinkTunnel(new(5,0), new(1,0)));                 // wrong way round
            Assert.True(s.LinkTunnel(new(1,0), new(5,0)));
            Assert.Equal(3, s.BuriedTiles(new(1,0))); Assert.Equal(3, s.BuriedTiles(new(5,0)));
            Assert.True(s.TryGetTunnelPartner(new(5,0), out var p)); Assert.Equal(new Cell(1,0), p);
            Assert.False(s.LinkTunnel(new(1,0), new(5,0)));                 // already linked
        }
        [Fact] public void Item_CrossesTunnelAtBeltPace() {
            var (s, _) = New(); var (i, o) = Tunnel(s, 3);
            Assert.True(s.TryInsert(i, Dir.West, 1, 1));
            Ticks(s, 159);
            Near(3.975f, s.ItemsAt(i).Single().Progress); Assert.Empty(s.ItemsAt(o));
            Ticks(s, 2);
            Assert.Empty(s.ItemsAt(i));
            var it = s.ItemsAt(o).Single(); Assert.Equal(Dir.West, it.EnteredFrom); Assert.True(it.Progress < 0.05f);
        }
        [Fact] public void Tunnel_HoldsTwoStacksPerTile_AndBacksUp() {
            var (s, _) = New(); var (i, o) = Tunnel(s, 2);      // exit's head is open: its items wait there, never drained
            long h = 1;
            for (int t = 0; t < 2000; t++) { if (s.CanInsert(i, Dir.West)) s.TryInsert(i, Dir.West, h++, 1); s.Tick(); }
            Assert.Equal(2, s.ItemsAt(o).Count); Assert.Equal(6, s.ItemsAt(i).Count);
            Assert.False(s.CanInsert(i, Dir.West));
            var p = s.ItemsAt(i).Select(x => x.Progress).ToArray();
            for (int k = 1; k < p.Length; k++) Assert.True(p[k - 1] - p[k] >= 0.5f - 1e-3f);
            Assert.DoesNotContain(s.EndWaiting, e => e.Cell == i);
        }
        [Fact] public void Entrance_TakesOnlyFromBehind() {
            var (s, _) = New(); var (i, _) = Tunnel(s, 2);
            Assert.True(s.CanInsert(i, Dir.West)); Assert.False(s.CanInsert(i, Dir.North)); Assert.False(s.CanInsert(i, Dir.South));
            Assert.False(s.CanInsertCenter(i));
            s.AddBelt(new(1,1), Dir.South); s.TryInsert(new(1,1), Dir.North, 9, 1);
            Ticks(s, 200);
            Assert.Equal(1f, s.ItemsAt(new(1,1)).Single().Progress); Assert.Empty(s.ItemsAt(i));
            Assert.DoesNotContain(s.EndWaiting, e => e.Cell == new Cell(1,1));
        }
        [Fact] public void Exit_TakesOnlyFromItsTunnel() {
            var (s, _) = New(); var (_, o) = Tunnel(s, 2);                  // exit at (4,0)
            Assert.False(s.CanInsert(o, Dir.West)); Assert.False(s.CanInsert(o, Dir.North));
            s.AddBelt(new(3,0), Dir.East); s.TryInsert(new(3,0), Dir.West, 9, 1);   // surface belt above the last buried tile
            s.AddBelt(new(4,1), Dir.South); s.TryInsert(new(4,1), Dir.North, 8, 1); // belt into the exit's side
            Ticks(s, 200);
            Assert.Equal(1f, s.ItemsAt(new(3,0)).Single().Progress); Assert.Equal(1f, s.ItemsAt(new(4,1)).Single().Progress);
            Assert.Empty(s.ItemsAt(o)); Assert.Empty(s.EndWaiting);
        }
        [Fact] public void UnlinkedEntrance_RefusesAndNeverHandsOn() {
            var (s, _) = New();
            s.AddBelt(new(0,0), Dir.East); s.AddBelt(new(1,0), Dir.East); s.AddBelt(new(2,0), Dir.East);
            s.SetTunnelEnd(new(1,0), TunnelEnd.Entrance);
            s.TryInsert(new(0,0), Dir.West, 1, 1);
            Ticks(s, 200);
            Assert.Equal(1f, s.ItemsAt(new(0,0)).Single().Progress); Assert.Empty(s.ItemsAt(new(1,0))); Assert.Empty(s.EndWaiting);
        }
        [Fact] public void Unlink_ReturnsBuriedItemsFrontFirst_AndLeavesTheRestSealed() {
            var (s, _) = New(); var (i, o) = Tunnel(s, 3); s.AddBelt(new(2,0), Dir.East);
            s.TryInsert(i, Dir.West, 1, 1); Ticks(s, 60); s.TryInsert(i, Dir.West, 2, 1); Ticks(s, 30); s.TryInsert(i, Dir.West, 3, 1); Ticks(s, 10);
            var buried = new List<BeltItem>();                              // progress now 2.5, 1.0, 0.25
            s.UnlinkTunnel(o, buried);
            Assert.Equal(new long[] { 1 }, buried.Select(b => b.Handle));
            Assert.Equal(new long[] { 2, 3 }, s.ItemsAt(i).Select(b => b.Handle));
            Assert.Equal(0, s.BuriedTiles(i)); Assert.False(s.TryGetTunnelPartner(i, out _));
            Ticks(s, 200);                                                  // sealed: nothing moves onto the surface belt ahead
            Assert.Equal(2, s.ItemsAt(i).Count); Assert.Empty(s.ItemsAt(new(2,0))); Assert.Empty(s.EndWaiting);
        }
        [Fact] public void RemoveBelt_OnEitherLinkedEnd_DropsTheBuriedItems() {
            foreach (bool removeExit in new[] { false, true }) {
                var (s, _) = New(); var (i, o) = Tunnel(s, 3);
                s.TryInsert(i, Dir.West, 1, 1); Ticks(s, 80);              // progress 2.0
                var dropped = new List<BeltItem>();
                s.RemoveBelt(removeExit ? o : i, dropped);
                Assert.Equal(1, dropped.Single().Handle);
                Assert.Equal(0, s.BuriedTiles(removeExit ? i : o));
            }
        }
        [Fact] public void StoppedRow_KeepsBuriedItemsInPlace() {
            var (s, _) = New(motors: true); var (i, _) = Tunnel(s, 3);
            s.RestoreItem(i, new BeltItem { Handle = 1, Count = 1, Progress = 2.3f, EnteredFrom = Dir.West });
            Ticks(s, 100);
            Near(2.3f, s.ItemsAt(i).Single().Progress);
        }
        [Fact] public void IsVisible_OnlyOnOpenHalves() {
            var (s, _) = New(); var (i, o) = Tunnel(s, 3); s.AddBelt(new(9,9), Dir.East);
            BeltItem At(float p) => new BeltItem { Progress = p };
            Assert.True(s.IsVisible(i, At(0.49f))); Assert.False(s.IsVisible(i, At(0.5f))); Assert.False(s.IsVisible(i, At(2f)));
            Assert.False(s.IsVisible(o, At(0.49f))); Assert.True(s.IsVisible(o, At(0.5f)));
            Assert.True(s.IsVisible(new(9,9), At(0.2f)));
        }
    }
}
