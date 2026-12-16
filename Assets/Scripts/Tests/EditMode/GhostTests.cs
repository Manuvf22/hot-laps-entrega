using HotLaps.Track;
using HotLaps.Vehicle;
using NUnit.Framework;
using UnityEngine;

namespace HotLaps.Tests
{
    public class GhostTests
    {
        [Test]
        public void SampleInterpolatesBetweenPoses()
        {
            var lap = new GhostLap();
            lap.Add(0f, Vector3.zero, Quaternion.identity);
            lap.Add(1f, new Vector3(10f, 0f, 0f), Quaternion.Euler(0f, 90f, 0f));
            lap.Add(2f, new Vector3(10f, 0f, 20f), Quaternion.Euler(0f, 90f, 0f));

            Assert.IsTrue(lap.Sample(0.5f, out Vector3 p, out Quaternion r));
            Assert.AreEqual(5f, p.x, 1e-4f);
            Assert.AreEqual(45f, r.eulerAngles.y, 1e-2f);
            lap.Sample(1.75f, out p, out _);
            Assert.AreEqual(15f, p.z, 1e-4f);
            lap.Sample(9f, out p, out _);
            Assert.AreEqual(20f, p.z, 1e-4f);
            Assert.AreEqual(2f, lap.Duration, 1e-6f);
        }

        [Test]
        public void SpeedProfileIsDistanceOverTime()
        {
            // 10 m cada 0,5 s en línea recta: 20 m/s en todos los intervalos
            var lap = new GhostLap();
            for (int i = 0; i <= 10; i++) lap.Add(i * 0.5f, new Vector3(0f, 0f, 10f * i), Quaternion.identity);
            lap.SpeedProfile(out float[] t, out float[] v);
            Assert.AreEqual(10, v.Length);
            foreach (float x in v) Assert.AreEqual(20f, x, 1e-4f);
            Assert.AreEqual(0.25f, t[0], 1e-6f);
        }

        [Test]
        public void FiringFrequencyIsTwoPulsesPerRevolution()
        {
            // 4 cilindros, 4 tiempos: 6000 rpm = 100 rev/s → 200 encendidos por segundo
            Assert.AreEqual(200f, EngineSynth.FiringFrequency(6000f), 1e-3f);
        }
    }
}
