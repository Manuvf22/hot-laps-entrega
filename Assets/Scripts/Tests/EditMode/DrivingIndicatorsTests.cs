using HotLaps.Physics;
using NUnit.Framework;

namespace HotLaps.Tests
{
    public class DrivingIndicatorsTests
    {
        private static readonly float R = CarSpecs.WheelRadius;

        [Test]
        public void LockedWheelIsDetected()
        {
            float peak = TireModel.Default.PeakSlipRatio;
            Assert.AreEqual(WheelCondition.Locked, DrivingIndicators.Classify(true, 0f, 15f, -1f, peak));
            Assert.AreEqual(WheelCondition.Normal, DrivingIndicators.Classify(true, 15f / R, 15f, 0f, peak));
            // Quieto no es bloqueo.
            Assert.AreEqual(WheelCondition.Normal, DrivingIndicators.Classify(true, 0f, 0f, 0f, peak));
        }

        [Test]
        public void SpinningWheelIsDetected()
        {
            float peak = TireModel.Default.PeakSlipRatio;
            Assert.AreEqual(WheelCondition.Spinning, DrivingIndicators.Classify(true, 20f / R, 10f, 0.9f, peak));
            Assert.AreEqual(WheelCondition.Normal, DrivingIndicators.Classify(true, 10.5f / R, 10f, 0.05f, peak));
            Assert.AreEqual(WheelCondition.Normal, DrivingIndicators.Classify(false, 20f / R, 10f, 0.9f, peak));
        }

        [Test]
        public void CombinedSlipIsOneAtThePeak()
        {
            TireModel t = TireModel.Default;
            Assert.AreEqual(1f, t.CombinedSlip(t.PeakSlipRatio, 0f), 1e-4f);
            Assert.AreEqual(1f, t.CombinedSlip(0f, UnityEngine.Mathf.Tan(t.PeakSlipAngle)), 1e-4f);
            Assert.AreEqual(0f, t.CombinedSlip(0f, 0f), 1e-6f);
        }

        [Test]
        public void BalanceNeedsSpeedAndDuration()
        {
            var d = new BalanceDetector();
            const float dt = 0.005f;
            float fast = 25f;   // m/s

            // Subviraje sostenido: recién aparece después de la duración mínima.
            for (float t = 0f; t < BalanceDetector.MinDuration * 0.5f; t += dt) d.Update(6f, 2f, fast, dt);
            Assert.AreEqual(Balance.Neutral, d.Current, "apareció antes de tiempo");
            for (float t = 0f; t < BalanceDetector.MinDuration; t += dt) d.Update(6f, 2f, fast, dt);
            Assert.AreEqual(Balance.Understeer, d.Current);

            // Un pico corto de sobreviraje no lo cambia (no titila).
            for (float t = 0f; t < 0.05f; t += dt) d.Update(2f, 7f, fast, dt);
            Assert.AreEqual(Balance.Understeer, d.Current);
            for (float t = 0f; t < BalanceDetector.MinDuration * 1.2f; t += dt) d.Update(2f, 7f, fast, dt);
            Assert.AreEqual(Balance.Oversteer, d.Current);

            // Debajo de 20 km/h no hay aviso.
            Assert.AreEqual(Balance.Neutral, BalanceDetector.Instant(6f, 1f, 4f));
        }

        [Test]
        public void SlipSpeedCombinesLongitudinalAndLateralSliding()
        {
            // Rueda bloqueada (ω = 0) a 20 m/s: arrastra 20 m/s
            Assert.AreEqual(20f, DrivingIndicators.SlipSpeed(0f, 20f, 0f), 1e-4f);
            // Rodando sin deslizar: ω·R = Vx → 0
            Assert.AreEqual(0f, DrivingIndicators.SlipSpeed(20f / CarSpecs.WheelRadius, 20f, 0f), 1e-4f);
            // Rodando bien pero con 3 m/s de costado y 4 m/s de patinada: √(4² + 3²) = 5
            Assert.AreEqual(5f, DrivingIndicators.SlipSpeed(24f / CarSpecs.WheelRadius, 20f, 3f), 1e-4f);
        }
    }
}
