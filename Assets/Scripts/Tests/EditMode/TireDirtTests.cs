using HotLaps.Physics;
using NUnit.Framework;

namespace HotLaps.Tests
{
    public class TireDirtTests
    {
        [Test]
        public void GetsDirtyOffTrackAndCleansInAbout400MetresOfAsphalt()
        {
            float dirt = 0f;
            for (int i = 0; i < 30; i++) dirt = TireDirt.Step(dirt, true, 1f);
            Assert.AreEqual(1f, dirt, 1e-4f);
            for (int i = 0; i < 200; i++) dirt = TireDirt.Step(dirt, false, 1f);
            Assert.AreEqual(0.5f, dirt, 1e-3f);
            for (int i = 0; i < 200; i++) dirt = TireDirt.Step(dirt, false, 1f);
            Assert.AreEqual(0f, dirt, 1e-3f);
        }

        [Test]
        public void LosesUpToFifteenPercentOfGrip()
        {
            Assert.AreEqual(1f, TireDirt.GripFactor(0f), 1e-6f);
            Assert.AreEqual(0.85f, TireDirt.GripFactor(1f), 1e-6f);
            Assert.AreEqual(0.85f, TireDirt.GripFactor(2f), 1e-6f);
        }
    }
}
