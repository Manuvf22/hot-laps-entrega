using HotLaps.Logging;
using HotLaps.Physics;
using NUnit.Framework;

namespace HotLaps.Tests
{
    public sealed class WeatherAndTireTests
    {
        [Test]
        public void GripIsBestAtOptimalTemperatureAndLimitedWhenCold()
        {
            Assert.AreEqual(1f, TireThermal.GripFactor(70f), 1e-6f);
            // 25 °C: 1 − 0,15·((25 − 70)/45)² = 0,85 → se limita a 0,88
            Assert.AreEqual(0.88f, TireThermal.GripFactor(25f), 1e-6f);
            // 92,5 °C: x = 0,5 → 1 − 0,15·0,25 = 0,9625
            Assert.AreEqual(0.9625f, TireThermal.GripFactor(92.5f), 1e-5f);
        }

        [Test]
        public void TireSettlesAtHeatOverCooling()
        {
            // 1000 W de deslizamiento a 20 m/s, seco: T_eq = 20 + 0,3·1000/(5 + 0,35·20) = 20 + 300/12 = 45 °C
            float t = 20f;
            // Constante de tiempo C/h = 2000/12 ≈ 167 s: 2000 s simulados son 12 constantes. Pasos de 1 s: el paso es
            // exacto con cualquier dt, y con pasos chicos el cambio final queda por debajo de la resolución del float.
            for (int i = 0; i < 2000; i++) t = TireThermal.Step(t, 20f, 1000f, 0f, 20f, false, 1f);
            Assert.AreEqual(45f, t, 0.01f);
        }

        [Test]
        public void WetTrackCoolsTiresFaster()
        {
            float dry = TireThermal.Step(80f, 14f, 0f, 0f, 30f, false, 1f);
            float wet = TireThermal.Step(80f, 14f, 0f, 0f, 30f, true, 1f);
            Assert.Less(wet, dry);
            Assert.Greater(wet, 14f);
        }

        [Test]
        public void RainMakesTheTrackWet()
        {
            var setup = new CarSetup();
            Assert.AreEqual(1f, setup.ConditionFactor, 1e-6f);
            setup.Set(ParamId.Weather, (float)Weather.Rain);
            Assert.IsTrue(setup.WetTrack);
            Assert.AreEqual(0.7f, setup.ConditionFactor, 1e-6f);
            Assert.AreEqual(14f, setup.AmbientTemperature, 1e-6f);
            setup.Set(ParamId.TrackCondition, (float)TrackCondition.Dirt);
            Assert.AreEqual(0.6f, setup.ConditionFactor, 1e-6f);
        }

        [Test]
        public void HistoryKeepsLapsSortedAndSummarizesChanges()
        {
            var h = new LapHistory();
            h.Add(new LapHistoryEntry { Time = 92f });
            h.Add(new LapHistoryEntry { Time = 88f });
            h.Add(new LapHistoryEntry { Time = 90f });
            Assert.AreEqual(new[] { 88f, 90f, 92f }, h.Laps.ConvertAll(e => e.Time).ToArray());

            var setup = new CarSetup();
            Assert.AreEqual("Fábrica", LapHistory.SetupSummary(setup));
            setup.Set(ParamId.Weather, (float)Weather.Rain);
            setup.Set(ParamId.Abs, 1f);
            Assert.AreEqual("ABS SÍ · Clima Lluvia", LapHistory.SetupSummary(setup));
        }

        [Test]
        public void IdealLapAddsTheBestSectorsEvenFromDroppedLaps()
        {
            var h = new LapHistory();
            Assert.IsTrue(float.IsNaN(LapHistory.IdealLap(h.BestSectorTimes())));
            h.Add(new LapHistoryEntry { Time = 90f, S1 = 30f, S2 = 31f, S3 = 29f });
            for (int i = 0; i < LapHistory.MaxEntries; i++)
                h.Add(new LapHistoryEntry { Time = 89f, S1 = 29.5f, S2 = 30.5f, S3 = 29f });
            h.Add(new LapHistoryEntry { Time = 95f, S1 = 28f, S2 = 36f, S3 = 31f });   // lenta: no queda entre las 200
            Assert.AreEqual(28f + 30.5f + 29f, LapHistory.IdealLap(h.BestSectorTimes()), 1e-4f);
            float[] session = { float.NaN, 30f, float.NaN };
            Assert.AreEqual(28f + 30f + 29f, LapHistory.IdealLap(h.BestSectorTimes(), session), 1e-4f);
        }
    }
}
