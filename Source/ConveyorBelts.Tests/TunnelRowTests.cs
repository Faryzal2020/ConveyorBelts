using System.Collections.Generic;
using ConveyorBelts.Sim;
using Xunit;

namespace ConveyorBelts.Tests
{
    /// <summary>A tunnel is part of its row: one row and one motor through it; click snapping for the placing tool.</summary>
    public class TunnelRowTests
    {
        /// <summary>The design's example: A at x 0..4, entrance at 5, 8 buried, exit at 14, B at 15..19, heading east.</summary>
        static BeltSim Example()
        {
            var s = new BeltSim(new FakeHost());
            for (int x = 0; x <= 5; x++) s.AddBelt(new(x,0), Dir.East);
            for (int x = 14; x <= 19; x++) s.AddBelt(new(x,0), Dir.East);
            s.SetTunnelEnd(new(5,0), TunnelEnd.Entrance); s.SetTunnelEnd(new(14,0), TunnelEnd.Exit);
            Assert.True(s.LinkTunnel(new(5,0), new(14,0)));
            return s;
        }

        [Fact] public void Row_RunsThroughTheTunnel() {
            var s = Example(); int id = s.LineIdAt(new(0,0));
            foreach (int x in new[] { 4, 5, 14, 15, 19 }) Assert.Equal(id, s.LineIdAt(new(x,0)));
            Assert.Equal(12, s.LineCells(id).Count); Assert.Equal(20, s.LineTiles(id));
        }
        [Fact] public void OneMotorOnA_DrivesTunnelAndB() {
            var s = Example();
            s.AddMotor(new(2,1), Dir.South, Tiers.Basic); s.SetMotorPowered(new(2,1), true);
            Assert.Equal(new MotorStatus(MotorState.Driving, 20, 200f), s.GetMotorStatus(new(2,1)));   // 20 + 12×5 + 8×15
            Assert.True(s.IsLineRunning(s.LineIdAt(new(19,0))));
            Assert.True(s.TryInsert(new(0,0), Dir.West, 7, 1));
            for (int t = 0; t < 790; t++) s.Tick();
            Assert.DoesNotContain(s.EndWaiting, e => e.Handle == 7);
            for (int t = 0; t < 20; t++) s.Tick();
            Assert.Contains(s.EndWaiting, e => e.Cell == new Cell(19,0) && e.Handle == 7);            // 20 tiles = 800 ticks
        }
        [Fact] public void MotorOnB_OrFacingAPort_DrivesTheWholeRow() {
            foreach (var pos in new[] { new Cell(17,1), new Cell(5,1), new Cell(14,1) }) {
                var s = Example(); s.AddMotor(pos, Dir.South, Tiers.Fast); s.SetMotorPowered(pos, true);
                Assert.Equal(new MotorStatus(MotorState.Driving, 20, 380f), s.GetMotorStatus(pos));   // 20 + 12×10 + 8×30
                Assert.True(s.IsLineRunning(s.LineIdAt(new(0,0))));
            }
        }
        [Fact] public void BuriedWattsFactor_IsApplied() {
            var s = Example(); s.BuriedWattsFactor = 1f;
            s.AddMotor(new(2,1), Dir.South, Tiers.Basic); s.SetMotorPowered(new(2,1), true);
            Assert.Equal(120f, s.GetMotorStatus(new(2,1)).Watts);                                     // 20 + 20×5
        }
        [Fact] public void SurfaceBeltsAboveTheTunnel_AreTheirOwnRow() {
            var s = Example();
            for (int x = 6; x <= 13; x++) s.AddBelt(new(x,0), Dir.East);
            int tunnelRow = s.LineIdAt(new(5,0)), above = s.LineIdAt(new(6,0));
            Assert.NotEqual(tunnelRow, above); Assert.Equal(above, s.LineIdAt(new(13,0)));
            Assert.Equal(8, s.LineCells(above).Count);
            Assert.Equal(tunnelRow, s.LineIdAt(new(14,0))); Assert.Equal(12, s.LineCells(tunnelRow).Count);
        }
        [Fact] public void UnlinkedPorts_SplitTheRow() {
            var s = Example(); s.UnlinkTunnel(new(5,0), new List<BeltItem>());
            Assert.NotEqual(s.LineIdAt(new(0,0)), s.LineIdAt(new(19,0)));
            Assert.Equal(6, s.LineTiles(s.LineIdAt(new(0,0)))); Assert.Equal(6, s.LineTiles(s.LineIdAt(new(19,0))));
        }
        [Fact] public void Snap_PicksTheLongerAxis() {
            Assert.Equal((new Cell(5,0), Dir.East, 4), TunnelGeom.Snap(new(0,0), new(5,2), Dir.North));
            Assert.Equal((new Cell(-3,0), Dir.West, 2), TunnelGeom.Snap(new(0,0), new(-3,1), Dir.North));
            Assert.Equal((new Cell(0,-7), Dir.South, 6), TunnelGeom.Snap(new(0,0), new(2,-7), Dir.North));
            Assert.Equal((new Cell(3,0), Dir.East, 2), TunnelGeom.Snap(new(0,0), new(3,3), Dir.North));
            Assert.Equal((new Cell(1,0), Dir.East, 0), TunnelGeom.Snap(new(0,0), new(1,0), Dir.North));
            Assert.Equal((new Cell(0,0), Dir.North, -1), TunnelGeom.Snap(new(0,0), new(0,0), Dir.North));
        }
    }
}
