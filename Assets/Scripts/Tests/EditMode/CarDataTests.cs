using HotLaps.Physics;
using NUnit.Framework;
using UnityEngine;

namespace HotLaps.Tests
{
    /// <summary>Fase 9i: datos por auto.</summary>
    public class CarDataTests
    {
        [TearDown]
        public void Restore() => CarSpecs.Current = CarData.Mx5;

        [Test]
        public void E30MakesItsRatedPowerAt7000Rpm()
        {
            // P = T·ω, ω = rpm·2π/60; 175 kW = 238 PS
            float watts = CarData.E30M3.FullLoadTorque(7000f) * 7000f * 2f * Mathf.PI / 60f;
            Assert.That(watts, Is.EqualTo(175000f).Within(175000f * 0.03f));
        }

        [Test]
        public void E30PeakTorqueIs240NmAt4750Rpm()
        {
            Assert.That(CarData.E30M3.FullLoadTorque(4750f), Is.EqualTo(240f).Within(1f));
        }

        [Test]
        public void ChoosingACarChangesSpecs()
        {
            CarSpecs.Current = CarData.E30M3;
            Assert.AreEqual(1200f, CarSpecs.Mass);
            Assert.AreEqual(3.25f, CarSpecs.FinalDrive);
            Assert.AreEqual(1200f * CarSpecs.Gravity / 4f, CarSpecs.NominalWheelLoad, 1e-3f);
            CarSpecs.Current = CarData.Mx5;
            Assert.AreEqual(955f, CarSpecs.Mass);
        }

        [Test]
        public void FactorySetupFollowsTheCar()
        {
            CarSpecs.Current = CarData.E30M3;
            var setup = new CarSetup();
            Assert.AreEqual(1200f, setup.Get(ParamId.Mass));
            Assert.AreEqual(3.25f, setup.Get(ParamId.FinalDrive));
            Assert.AreEqual(1f, setup.Get(ParamId.DifferentialType));
            foreach (ParamDef d in CarSetup.Definitions)
                Assert.That(CarSetup.FactoryValue(d), Is.InRange(d.Min, d.Max), d.Key);
        }

        [Test]
        public void E30ZeroTo100IsLikeTheRealCar()
        {
            // Real: 0–100 km/h en unos 6,5 s (0–60 mph 6,2 s); se acepta ±1 s.
            CarSpecs.Current = CarData.E30M3;
            var r = AccelerationBench.Run(new CarSetup(), 15f);
            UnityEngine.Debug.Log($"E30 0-100: {r.ZeroTo100:0.00} s, final {r.TopSpeed * 3.6f:0} km/h");
            Assert.That(r.ZeroTo100, Is.InRange(5.5f, 7.5f));
        }

        [Test]
        public void ById_FallsBackToMx5()
        {
            Assert.AreSame(CarData.E30M3, CarData.ById("e30"));
            Assert.AreSame(CarData.Mx5, CarData.ById("nada"));
        }
    }
}
