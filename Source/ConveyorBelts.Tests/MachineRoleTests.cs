using System.Linq;
using ConveyorBelts.Sim;
using Xunit;

namespace ConveyorBelts.Tests
{
    public class MachineRoleTests
    {
        static readonly MachineRule[] Rules = {
            new(null, new[] { "Game.Building_Turret" }, null, MachineRole.Consumer),
            new(null, new[] { "Game.Building_WorkTable" }, null, MachineRole.Both, 0, 0),
            new(null, null, new[] { "Game.CompRefuelable" }, MachineRole.Consumer),
            new(new[] { "Mod_Drill" }, null, null, MachineRole.Producer, 0, 2),
            new(null, new[] { "Game.Building_Turret" }, null, MachineRole.None, Priority: 5),
        };
        [Fact] public void Pick_DefNameBeatsCompBeatsClass() {
            Assert.Equal(new RoleInfo(MachineRole.Producer, 0, 2, true), MachineRules.Pick(Rules, "Mod_Drill", new[] { "Game.Building_WorkTable" }, new[] { "Game.CompRefuelable" }));
            Assert.Equal(new RoleInfo(MachineRole.Consumer, 1, 0, true), MachineRules.Pick(Rules, "Stove", new[] { "Game.Building_WorkTable" }, new[] { "Game.CompRefuelable" }));
            Assert.Equal(new RoleInfo(MachineRole.Both, 0, 0), MachineRules.Pick(Rules, "Bench", new[] { "Game.Building_WorkTable", "Game.Building" }, new string[0]));
        }
        [Fact] public void Pick_HigherPriorityWinsWithinAKind() =>
            Assert.Equal(MachineRole.None, MachineRules.Pick(Rules, "Turret", new[] { "Game.Building_Turret" }, new string[0]).Role);
        [Fact] public void Pick_IgnoresUnknownNames_AndReturnsNoneWithoutAMatch() =>
            Assert.Equal(default, MachineRules.Pick(Rules, "Wall", new[] { "Game.Building" }, new[] { "Other.Comp" }));
        [Fact] public void Defaults_PerRole() {
            Assert.Equal(new RoleInfo(MachineRole.Consumer, 1, 0, true), MachineRules.Defaults(MachineRole.Consumer));
            Assert.Equal(new RoleInfo(MachineRole.Producer, 0, 1, true), MachineRules.Defaults(MachineRole.Producer));
            Assert.Equal(new RoleInfo(MachineRole.Both, 1, 1), MachineRules.Defaults(MachineRole.Both));
            Assert.Equal(new RoleInfo(MachineRole.Storage, 1, 0), MachineRules.Defaults(MachineRole.Storage));
        }
        [Fact] public void Effective_NeedsTheAbility() {
            var both = MachineRules.Defaults(MachineRole.Both);
            Assert.Equal(both, MachineRules.Effective(both, true, true, true));
            Assert.Equal(new RoleInfo(MachineRole.Consumer, 1, 0), MachineRules.Effective(both, true, true, false));
            Assert.Equal(new RoleInfo(MachineRole.Producer, 0, 1), MachineRules.Effective(both, true, false, true));
            Assert.Equal(default, MachineRules.Effective(MachineRules.Defaults(MachineRole.Consumer), true, false, true));
            Assert.Equal(default, MachineRules.Effective(new RoleInfo(MachineRole.Both, 0, 0), true, false, false));
            Assert.Equal(new RoleInfo(MachineRole.Both, 0, 0), MachineRules.Effective(new RoleInfo(MachineRole.Both, 0, 0), true, true, true));   // bench-like rule keeps its zero counts
            Assert.Equal(new RoleInfo(MachineRole.Consumer, 1, 0), MachineRules.Effective(default, false, true, false));    // no rule: by ability
            Assert.Equal(new RoleInfo(MachineRole.Both, 1, 1), MachineRules.Effective(default, false, true, true));
            Assert.Equal(new RoleInfo(MachineRole.Storage, 1, 0), MachineRules.Effective(MachineRules.Defaults(MachineRole.Storage), true, true, true));
        }
        [Theory]
        [InlineData(MachineRole.Consumer, 0, 4, PortMode.Output)]
        [InlineData(MachineRole.Consumer, 1, 4, PortMode.Disabled)]
        [InlineData(MachineRole.Producer, 3, 4, PortMode.Input)]
        [InlineData(MachineRole.Producer, 0, 4, PortMode.Disabled)]
        [InlineData(MachineRole.Both, 0, 4, PortMode.Output)]
        [InlineData(MachineRole.Both, 3, 4, PortMode.Input)]
        [InlineData(MachineRole.Both, 1, 4, PortMode.Disabled)]
        [InlineData(MachineRole.Both, 0, 1, PortMode.Output)]
        [InlineData(MachineRole.Storage, 0, 2, PortMode.Output)]
        [InlineData(MachineRole.Storage, 1, 2, PortMode.Disabled)]
        [InlineData(MachineRole.Producer, 0, 1, PortMode.Input)]
        [InlineData(MachineRole.None, 0, 1, PortMode.Disabled)]
        public void AutoSideMode_ByRoleAndPlace(MachineRole role, int index, int count, PortMode want)
            => Assert.Equal(want, PortRules.AutoSideMode(MachineRules.Defaults(role), index, count));
        [Fact] public void AutoSideMode_CustomCounts() {
            var two = new RoleInfo(MachineRole.Both, 2, 2);
            Assert.Equal(new[] { PortMode.Output, PortMode.Output, PortMode.Disabled, PortMode.Input, PortMode.Input },
                Enumerable.Range(0, 5).Select(i => PortRules.AutoSideMode(two, i, 5)).ToArray());
            Assert.Equal(new[] { PortMode.Output, PortMode.Output, PortMode.Input }, Enumerable.Range(0, 3).Select(i => PortRules.AutoSideMode(two, i, 3)).ToArray());
        }
        [Fact] public void AutoAllowsAll_OnlyForPureRoles() {
            Assert.True(PortRules.AutoAllowsAll(MachineRole.Producer)); Assert.True(PortRules.AutoAllowsAll(MachineRole.Consumer));
            Assert.False(PortRules.AutoAllowsAll(MachineRole.Both)); Assert.False(PortRules.AutoAllowsAll(MachineRole.Storage));
        }
        [Fact] public void Pick_HigherPriorityBeatsABetterKind() {
            var rules = new[] {
                new MachineRule(null, null, new[] { "Game.CompRefuelable" }, MachineRole.Consumer, Priority: -10),   // a built-in
                new MachineRule(null, new[] { "Mod.Harvester" }, null, MachineRole.Producer),                         // a compatibility rule
            };
            Assert.Equal(MachineRole.Producer, MachineRules.Pick(rules, "X", new[] { "Mod.Harvester" }, new[] { "Game.CompRefuelable" }).Role);
        }
        [Fact] public void AllowAll_FollowsTheRole_UnlessTheRuleSaysOtherwise() {
            Assert.False(MachineRules.Defaults(MachineRole.Both).AllowAll); Assert.False(MachineRules.Defaults(MachineRole.Storage).AllowAll);
            var rules = new[] {
                new MachineRule(new[] { "Pod" }, null, null, MachineRole.Producer, AllowAll: false),
                new MachineRule(new[] { "Vat" }, null, null, MachineRole.Both, AllowAll: true),
            };
            Assert.False(MachineRules.Pick(rules, "Pod", new string[0], new string[0]).AllowAll);
            Assert.True(MachineRules.Pick(rules, "Vat", new string[0], new string[0]).AllowAll);
        }
        [Fact] public void Effective_WithoutARule_NeverAllowsAll() {
            Assert.Equal(new RoleInfo(MachineRole.Producer, 0, 1), MachineRules.Effective(default, false, false, true));   // e.g. any container
            Assert.False(MachineRules.Effective(default, false, true, false).AllowAll);
            Assert.False(MachineRules.Effective(default, false, true, true).AllowAll);
        }
        [Fact] public void TailOpens_BehindStorageAndBuildingsWhoseRuleOpensAnInput() {
            Assert.True(PortRules.TailOpens(MachineRules.Defaults(MachineRole.Storage), gives: true));
            Assert.True(PortRules.TailOpens(MachineRules.Defaults(MachineRole.Producer), gives: true));
            Assert.True(PortRules.TailOpens(MachineRules.Defaults(MachineRole.Both), gives: true));
            Assert.False(PortRules.TailOpens(new RoleInfo(MachineRole.Producer, 0, 0), gives: true));   // a bench that only gives: its rule opens nothing
            Assert.False(PortRules.TailOpens(new RoleInfo(MachineRole.Both, 0, 0), gives: true));
            Assert.False(PortRules.TailOpens(MachineRules.Defaults(MachineRole.Consumer), gives: true));
            Assert.False(PortRules.TailOpens(MachineRules.Defaults(MachineRole.Producer), gives: false));
            Assert.False(PortRules.TailOpens(default, gives: true));
        }
        [Fact] public void BackSide() => Assert.Equal(Dir.West, PortSide.Back.ToDir(Dir.East));
    }
}
