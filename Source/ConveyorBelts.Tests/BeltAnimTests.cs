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
        [Fact] public void Advance_24StepsPerTile_Wraps() {
            float p = 0f; for (int i = 0; i < 40; i++) p = BeltAnim.Advance(p, 1.5f / 60f, 1, 4);   // one tile of travel
            Assert.True(p < 0.01f || p > 3.99f, $"phase {p}");                                       // 24 steps = 6 loops of 4
            Assert.InRange(BeltAnim.Advance(0f, 1.5f / 60f, 1, 4), 0.599f, 0.601f);
        }
        [Fact] public void Advance_CapsStepAndFreezesWhenPaused() {
            Assert.InRange(BeltAnim.Advance(0f, 6f / 60f, 3, 4), 0.999f, 1.001f);                    // 7.2 steps capped to 1
            Assert.Equal(0f, BeltAnim.Advance(0f, 1.5f / 60f, 0, 4));
            Assert.Equal(2.5f, BeltAnim.Advance(2.5f, 1.5f / 60f, 0, 4));
            Assert.InRange(BeltAnim.Advance(3.5f, 6f / 60f, 1, 4), 0.499f, 0.501f);                  // wraps
        }
        [Fact] public void Frame_FloorsAndStaysInRange() {
            Assert.Equal(3, BeltAnim.Frame(3.9f, 4)); Assert.Equal(0, BeltAnim.Frame(0f, 4));
            Assert.Equal(0, BeltAnim.Frame(4f, 4)); Assert.Equal(0, BeltAnim.Frame(2.2f, 1));
        }
        [Fact] public void ArmFrame_PlaysOnce() {
            Assert.Equal(0, BeltAnim.ArmFrame(-1, 20, 8)); Assert.Equal(0, BeltAnim.ArmFrame(0, 20, 8));
            Assert.Equal(4, BeltAnim.ArmFrame(10, 20, 8)); Assert.Equal(7, BeltAnim.ArmFrame(19, 20, 8));
            Assert.Equal(0, BeltAnim.ArmFrame(20, 20, 8)); Assert.Equal(0, BeltAnim.ArmFrame(5, 20, 1));
            Assert.Equal(0, BeltAnim.ArmFrame(3, 0, 8));
        }
    }
}
