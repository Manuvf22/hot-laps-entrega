using HotLaps.Physics;
using NUnit.Framework;

namespace HotLaps.Tests
{
    public class AssistTests
    {
        [Test]
        public void CalmWheelsDoNotRumble()
        {
            float low = 0f, high = 0f;
            for (int i = 0; i < 4; i++) PadRumble.AddWheel(ref low, ref high, false, false, 30f, 0.8f);
            Assert.AreEqual(0f, low);
            Assert.AreEqual(0f, high);
        }

        [Test]
        public void KerbsShakeTheHeavyMotorAndSlidingTheLightOne()
        {
            float low = 0f, high = 0f;
            PadRumble.AddWheel(ref low, ref high, true, false, 30f, 0.5f);
            Assert.AreEqual(PadRumble.KerbGain, low, 1e-4f);
            Assert.AreEqual(0f, high);

            PadRumble.AddWheel(ref low, ref high, false, false, 30f, 3f);
            Assert.AreEqual(PadRumble.SlideGain, high, 1e-4f);
            for (int i = 0; i < 10; i++) PadRumble.AddWheel(ref low, ref high, true, true, 30f, 3f);
            Assert.AreEqual(1f, low, 1e-4f, "no pasa del máximo");
        }

        [Test]
        public void StandingStillDoesNotRumble()
        {
            float low = 0f, high = 0f;
            PadRumble.AddWheel(ref low, ref high, true, true, 0f, 3f);
            Assert.AreEqual(0f, low);
            Assert.AreEqual(0f, high);
        }

        [Test]
        public void EveryAdviceChangesSomethingFromFactoryAndFromTrack()
        {
            foreach (SetupPreset preset in new[] { SetupPreset.Factory, SetupPreset.Track })
                foreach (SetupAdvice advice in SetupAdvisor.All)
                {
                    var setup = new CarSetup();
                    setup.ApplyPreset(preset);
                    string before = setup.ToJson();
                    advice.Apply(setup);
                    Assert.AreNotEqual(before, setup.ToJson(), advice.Symptom);
                }
        }

        [Test]
        public void BrakingAdviceMovesBiasForward()
        {
            var setup = new CarSetup();
            float before = setup.Get(ParamId.BrakeBias);
            SetupAdvisor.All[0].Apply(setup);
            Assert.AreEqual(before + 3f, setup.Get(ParamId.BrakeBias), 1e-3f);
        }
    }
}
