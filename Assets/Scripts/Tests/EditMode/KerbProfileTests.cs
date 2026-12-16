using HotLaps.Physics;
using NUnit.Framework;

namespace HotLaps.Tests
{
    public class KerbProfileTests
    {
        [TestCase(Kerb.Rounded)]
        [TestCase(Kerb.Teeth)]
        public void ReliefIsTwoToThreeCentimetresWithoutSteps(Kerb kerb)
        {
            float max = 0f;
            for (float s = 0f; s < 2f; s += 0.005f)
            {
                Assert.AreEqual(0f, KerbProfile.Height(kerb, s, 0f, 10f), 1e-6f, "escalón contra el asfalto");
                Assert.AreEqual(0f, KerbProfile.Height(kerb, s, KerbProfile.Width, 10f), 1e-6f, "escalón afuera");
                Assert.AreEqual(0f, KerbProfile.Height(kerb, s, 0.8f, 0f), 1e-6f, "escalón en la punta");
                float h = KerbProfile.Height(kerb, s, 0.8f, 10f);
                Assert.Less(System.Math.Abs(KerbProfile.Height(kerb, s + 0.005f, 0.8f, 10f) - h), 0.003f, "pared vertical");
                max = System.Math.Max(max, h);
            }
            Assert.That(max, Is.InRange(0.02f, 0.03f));
        }
    }
}
