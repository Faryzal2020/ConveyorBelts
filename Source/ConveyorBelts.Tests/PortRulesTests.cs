using System.Collections.Generic;
using ConveyorBelts.Sim;
using Xunit;

namespace ConveyorBelts.Tests
{
    public class PortRulesTests
    {
        static readonly ExitState Off = default, Ready = new(true, true, true, true), Full = new(true, true, false, true),
            Busy = new(true, true, true, false), Deny = new(true, false, false, true), FrontOk = new(false, true, true, true),
            FrontDeny = new(false, false, false, true), FrontFull = new(false, true, false, true), FrontBusy = new(false, true, true, false);

        public static IEnumerable<object[]> Cases() => new[]
        {
            new object[] { Ready, Off,   false, FrontOk,   false, GateDecision.TakeLeft },
            new object[] { Off,   Ready, false, FrontOk,   false, GateDecision.TakeRight },
            new object[] { Ready, Ready, false, FrontOk,   false, GateDecision.TakeLeft },
            new object[] { Ready, Ready, false, FrontOk,   true,  GateDecision.TakeRight },
            new object[] { Busy,  Ready, false, FrontOk,   false, GateDecision.TakeRight },   // other side free
            new object[] { Ready, Busy,  false, FrontOk,   true,  GateDecision.TakeLeft },
            new object[] { Busy,  Off,   false, FrontOk,   false, GateDecision.Wait },
            new object[] { Busy,  Busy,  false, FrontOk,   false, GateDecision.Wait },
            new object[] { Full,  Off,   false, FrontOk,   false, GateDecision.Release },     // overflow passes on
            new object[] { Deny,  Off,   false, FrontOk,   false, GateDecision.Release },
            new object[] { Off,   Off,   false, FrontOk,   false, GateDecision.Release },
            new object[] { Off,   Off,   true,  FrontOk,   false, GateDecision.TakeFront },
            new object[] { Off,   Off,   true,  FrontFull, false, GateDecision.Wait },        // machine full
            new object[] { Off,   Off,   true,  FrontBusy, false, GateDecision.Wait },        // front arm busy
            new object[] { Full,  Off,   true,  FrontOk,   false, GateDecision.TakeFront },
            new object[] { Ready, Off,   true,  FrontOk,   false, GateDecision.TakeLeft },     // sides before front
            new object[] { Full,  Off,   false, FrontDeny, false, GateDecision.Wait },        // front refuses, side allows
            new object[] { Deny,  Off,   false, FrontDeny, false, GateDecision.Release },     // no exit allows it
            new object[] { Off,   Off,   true,  FrontDeny, false, GateDecision.Release },
            new object[] { Full,  Off,   true,  FrontDeny, false, GateDecision.Wait },
        };

        [Theory]
        [MemberData(nameof(Cases))]
        public void Decide_FollowsSpec(ExitState l, ExitState r, bool frontPort, ExitState f, bool preferRight, GateDecision want)
            => Assert.Equal(want, PortRules.Decide(l, r, frontPort, f, preferRight));

        [Fact] public void NextInputTry_BlockedRetriesNextTick_IdleBacksOff() {
            Assert.Equal(101, PortRules.NextInputTry(100, InputState.Blocked, 30));   // the tile is busy: look again at once
            Assert.Equal(130, PortRules.NextInputTry(100, InputState.Idle, 30));      // nothing to pull: back off
            Assert.Equal(100, PortRules.NextInputTry(100, InputState.Ready, 30));
        }
        [Fact] public void AutoMode_Table() {
            Assert.Equal(PortMode.Output, PortRules.AutoMode(true, true));
            Assert.Equal(PortMode.Output, PortRules.AutoMode(true, false));
            Assert.Equal(PortMode.Input, PortRules.AutoMode(false, true));
            Assert.Equal(PortMode.Disabled, PortRules.AutoMode(false, false));
        }
        [Fact] public void Sides() {
            Assert.Equal(Dir.West, PortSide.Left.ToDir(Dir.North)); Assert.Equal(Dir.East, PortSide.Right.ToDir(Dir.North));
            Assert.Equal(Dir.North, PortSide.Left.ToDir(Dir.East)); Assert.Equal(Dir.East, PortSide.Front.ToDir(Dir.East));
            Assert.Equal(Dir.South, PortSide.Right.ToDir(Dir.East));
        }
    }
}
