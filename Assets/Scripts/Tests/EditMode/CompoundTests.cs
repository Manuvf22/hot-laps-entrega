using HotLaps.Physics;
using NUnit.Framework;

namespace HotLaps.Tests
{
    /// <summary>Compuestos, agua en la pista y setups viejos.</summary>
    public class CompoundTests
    {
        [Test]
        public void EachCompoundIsTheBestSomewhere()
        {
            Assert.AreEqual(Compound.Slick, TireCompound.Best(0f));
            Assert.AreEqual(Compound.Intermediate, TireCompound.Best(0.3f));
            Assert.AreEqual(Compound.Rain, TireCompound.Best(0.8f));
            Assert.AreEqual(1f, TireCompound.GripAt(Compound.Slick, 0f), 1e-6f);
        }

        [Test]
        public void SlickTemperatureCurveIsTheCalibratedOne()
        {
            foreach (float t in new[] { 20f, 55f, 70f, 92.5f, 130f })
                Assert.AreEqual(TireThermal.GripFactor(t), TireCompound.TemperatureFactor(Compound.Slick, t), 1e-6f);
        }

        [Test]
        public void RainTiresWearMuchFasterOnADryTrack()
        {
            float dry = TireCompound.Wear(Compound.Rain, 1000f, 45f, 0f);
            float wet = TireCompound.Wear(Compound.Rain, 1000f, 45f, 0.5f);
            Assert.AreEqual(4f * wet, dry, 1e-9f);
        }

        [Test]
        public void AquaplaningNeedsDeepWaterAndSpeed()
        {
            Assert.AreEqual(1f, TireCompound.Aquaplaning(Compound.Slick, 0.3f, 60f), 1e-6f);
            Assert.AreEqual(1f, TireCompound.Aquaplaning(Compound.Slick, 0.9f, 20f), 1e-6f);
            Assert.AreEqual(0.4f, TireCompound.Aquaplaning(Compound.Slick, 0.9f, 40f), 1e-6f);
            Assert.AreEqual(1f, TireCompound.Aquaplaning(Compound.Rain, 0.9f, 35f), 1e-6f);
        }

        [Test]
        public void OldSetupsWithGripLoadAsSlick()
        {
            CarSetup setup = CarSetup.FromJson("{ \"mass\": 1000, \"tireGrip\": 1.3 }");
            Assert.AreEqual(Compound.Slick, setup.Compound);
            Assert.AreEqual(1000f, setup.Mass, 1e-3f);
        }

        [Test]
        public void WaterRisesWithRainFallsWithoutItAndDriesUnderTheWheels()
        {
            var water = new TrackWater(1000f, 10f, new float[100]);
            for (int i = 0; i < 100; i++) water.Step(0.3f, 0.2f);
            Assert.AreEqual(0.3f, water.Level, 1e-5f);
            float before = water.At(500f, 0f);
            for (int i = 0; i < 4; i++) water.Pass(500f, 0f, 10f);
            Assert.Less(water.At(500f, 0f), before - 0.05f, "la huella se seca");
            Assert.AreEqual(before, water.At(500f, 3f), 1e-6f, "al lado sigue igual");
            Assert.Greater(water.At(500f, 4.8f), before, "el borde junta agua");
            water.Step(0f, 10f);
            Assert.AreEqual(0.26f, water.Level, 1e-5f, "sin lluvia baja despacio");
        }

        [Test]
        public void PuddlesFormInTheLowPoints()
        {
            var heights = new float[60];
            for (int i = 0; i < heights.Length; i++) heights[i] = System.Math.Abs(i - 30) * 0.2f;
            float[] puddles = TrackWater.PuddlesFromHeights(heights);
            Assert.Greater(puddles[30], 0.5f);
            Assert.AreEqual(0f, puddles[15], 1e-6f);
        }
    }
}
