using System;
using HotLaps.Physics;
using NUnit.Framework;

namespace HotLaps.Tests
{
    public class BrakeThermalTests
    {
        [Test]
        public void ShortBrakingHeatsByEnergyOverCapacity()
        {
            // 50 kW durante 0,1 s con el auto casi quieto: ΔT ≈ f·P·dt/C = 0,9·50000·0,1/1900 = 2,37 °C
            float t = BrakeThermal.Step(30f, 30f, 50000f, 0f, true, 0.1f);
            Assert.AreEqual(0.9f * 50000f * 0.1f / BrakeThermal.FrontHeatCapacity, t - 30f, 0.02f);
        }

        [Test]
        public void ReachesEquilibriumWithConstantPower()
        {
            // T_eq = T_amb + f·P/h, con h = 3 + 1·30 = 33 W/K
            float t = 30f;
            for (int i = 0; i < 20000; i++) t = BrakeThermal.Step(t, 30f, 5000f, 30f, false, 0.02f);
            Assert.AreEqual(30f + 0.9f * 5000f / 33f, t, 0.5f);
        }

        [Test]
        public void CoolsTowardAmbientWithTimeConstantCOverH()
        {
            // Sin frenar, a 30 m/s: T − T_amb cae a e⁻¹ en τ = C/h = 1900/33 s
            float tau = BrakeThermal.FrontHeatCapacity / BrakeThermal.Cooling(30f);
            float t = BrakeThermal.Step(530f, 30f, 0f, 30f, true, tau);
            Assert.AreEqual(30f + 500f / (float)Math.E, t, 0.1f);
        }

        [Test]
        public void FadeStartsAt500AndHalvesAt700()
        {
            Assert.AreEqual(1f, BrakeThermal.FadeFactor(450f), 1e-6f);
            Assert.AreEqual(0.75f, BrakeThermal.FadeFactor(600f), 1e-6f);
            Assert.AreEqual(0.5f, BrakeThermal.FadeFactor(900f), 1e-6f);
        }

        [Test]
        public void WearIsProportionalToEnergyAndTriplesWhenHot()
        {
            Assert.AreEqual(2f * BrakeThermal.Wear(1e6f, 300f), BrakeThermal.Wear(2e6f, 300f), 1e-6f);
            Assert.AreEqual(3f * BrakeThermal.Wear(1e6f, 300f), BrakeThermal.Wear(1e6f, 650f), 1e-6f);
        }

        [Test]
        public void PowerIsTorqueTimesAngularSpeed()
        {
            Assert.AreEqual(800f * 100f, BrakeThermal.Power(800f, -100f), 1e-3f);
            Assert.AreEqual(0f, BrakeThermal.Power(800f, 0f), 1e-6f);   // rueda bloqueada: el disco no calienta
        }

        [TestCase(20f, BrakeThermal.Band.Cold)]
        [TestCase(149f, BrakeThermal.Band.Cold)]
        [TestCase(150f, BrakeThermal.Band.Normal)]
        [TestCase(400f, BrakeThermal.Band.Hot)]
        [TestCase(550f, BrakeThermal.Band.Hot)]
        [TestCase(551f, BrakeThermal.Band.Glowing)]
        public void DiscBands(float temperature, BrakeThermal.Band band)
            => Assert.AreEqual(band, BrakeThermal.BandOf(temperature));

        [TestCase(float.NaN, 0f)]
        [TestCase(550f, 0f)]
        [TestCase(675f, 0.5f)]
        [TestCase(900f, 1f)]
        public void GlowStartsAt550(float temperature, float level)
            => Assert.AreEqual(level, BrakeThermal.GlowLevel(temperature), 1e-4f);
    }
}
