using ConveyorBelts.Sim;
using Xunit;

namespace ConveyorBelts.Tests
{
    public class BeltAnimTests
    {
        [Fact] public void CycleTicks_PerTier() {
            Assert.Equal(20, BeltAnim.CycleTicks(1.5f / 60f)); Assert.Equal(10, BeltAnim.CycleTicks(3f / 60f));
            Assert.Equal(5, BeltAnim.CycleTicks(6f / 60f)); Assert.Equal(1, BeltAnim.CycleTicks(10f));
        }
        [Fact] public void Advance_40StepsPerTile_Wraps() {
            float p = 0f; for (int i = 0; i < 40; i++) p = BeltAnim.Advance(p, 1.5f / 60f, 1, 8);   // one tile of travel
            Assert.True(p < 0.01f || p > 7.99f, $"phase {p}");                                       // 40 steps = 5 loops of 8
            Assert.InRange(BeltAnim.Advance(0f, 1.5f / 60f, 1, 8), 0.999f, 1.001f);
            Assert.InRange(BeltAnim.Advance(0f, 3f / 60f, 1, 8), 1.999f, 2.001f);                    // fast tier: 2 frames/tick
        }
        [Fact] public void Advance_CapsStepAndFreezesWhenPaused() {
            Assert.InRange(BeltAnim.Advance(0f, 6f / 60f, 3, 8), 2.999f, 3.001f);                    // 12 steps capped to 3 (8 frames)
            Assert.InRange(BeltAnim.Advance(0f, 6f / 60f, 3, 4), 0.999f, 1.001f);                    // 6 steps capped to 1 (4 frames)
            Assert.Equal(0f, BeltAnim.Advance(0f, 1.5f / 60f, 0, 8));
            Assert.Equal(5.5f, BeltAnim.Advance(5.5f, 1.5f / 60f, 0, 8));
            Assert.InRange(BeltAnim.Advance(6.5f, 6f / 60f, 1, 8), 1.499f, 1.501f);                  // 6.5 + 3 (capped) = 9.5 -> 1.5
        }
        [Fact] public void Frame_FloorsAndStaysInRange() {
            Assert.Equal(7, BeltAnim.Frame(7.9f, 8)); Assert.Equal(0, BeltAnim.Frame(0f, 8));
            Assert.Equal(0, BeltAnim.Frame(8f, 8)); Assert.Equal(0, BeltAnim.Frame(2.2f, 1));
        }
        [Fact] public void ArmFrame_PlaysOnce() {
            Assert.Equal(0, BeltAnim.ArmFrame(-1, 20, 8)); Assert.Equal(0, BeltAnim.ArmFrame(0, 20, 8));
            Assert.Equal(4, BeltAnim.ArmFrame(10, 20, 8)); Assert.Equal(7, BeltAnim.ArmFrame(19, 20, 8));
            Assert.Equal(0, BeltAnim.ArmFrame(20, 20, 8)); Assert.Equal(0, BeltAnim.ArmFrame(5, 20, 1));
            Assert.Equal(0, BeltAnim.ArmFrame(3, 0, 8));
        }
    }
}
