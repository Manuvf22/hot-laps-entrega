using System;
using HotLaps.Physics;
using NUnit.Framework;

namespace HotLaps.Tests
{
    public class RacingLineTests
    {
        private const float Step = 1f;          // m
        private const int StraightLength = 400; // m
        private const float Radius = 30f;       // m

        /// <summary>Óvalo cerrado: recta de 400 m, media vuelta de 30 m de radio, recta y otra media vuelta.</summary>
        private static float[] Oval(out int firstCorner, out int cornerLength)
        {
            cornerLength = (int)Math.Round(Math.PI * Radius / Step);
            firstCorner = StraightLength;
            int n = 2 * (StraightLength + cornerLength);
            var k = new float[n];
            for (int i = 0; i < n; i++)
            {
                int inLap = i % (StraightLength + cornerLength);
                k[i] = inLap >= StraightLength ? 1f / Radius : 0f;
            }
            return k;
        }

        /// <summary>Primer punto de la frenada que termina en la curva que empieza en <paramref name="corner"/>.</summary>
        private static int BrakeStart(RacingLine line, int corner)
        {
            int i = corner + 15;
            while (line.Phase[i] != LinePhase.Brake) i--;
            while (line.Phase[i - 1] == LinePhase.Brake) i--;
            return i;
        }

        [Test]
        public void ProfileNeverExceedsCornerSpeed()
        {
            var line = new RacingLine(Oval(out _, out _), Step);
            for (int i = 0; i < line.Count; i++)
                Assert.That(line.Speed[i], Is.LessThanOrEqualTo(line.CornerSpeed[i] + 1e-4f), $"punto {i}");
        }

        [Test]
        public void CornerMinimumIsSqrtMuGR()
        {
            var line = new RacingLine(Oval(out int corner, out int length), Step);
            float min = float.MaxValue;
            for (int i = corner; i < corner + length; i++) min = Math.Min(min, line.Speed[i]);
            // v = √(μ·g·R) = √(9,81·30) = 17,15 m/s
            Assert.AreEqual(Math.Sqrt(CarSpecs.Gravity * Radius), min, 0.02 * min);
        }

        [Test]
        public void BrakingFollowsVSquaredLaw()
        {
            var line = new RacingLine(Oval(out _, out _), Step);
            float limit = 2f * line.BrakeDecel * Step;
            int atLimit = 0;
            for (int i = 0; i < line.Count; i++)
            {
                float a = line.Speed[i], b = line.Speed[(i + 1) % line.Count];
                // Nunca se frena más fuerte que μ·g: v₀² − v₁² ≤ 2·a·d
                Assert.That(a * a - b * b, Is.LessThanOrEqualTo(limit + 1e-3f), $"punto {i}");
                if (line.Phase[i] == LinePhase.Brake && Math.Abs(a * a - b * b - limit) < 1e-3f) atLimit++;
            }
            Assert.Greater(atLimit, 50, "las frenadas tienen que usar la desaceleración máxima");
        }

        [Test]
        public void BrakeZoneStartsBeforeThe50mBoard()
        {
            var line = new RacingLine(Oval(out int corner, out _), Step);
            int start = BrakeStart(line, corner);
            float metersBefore = (corner - start) * Step;
            Assert.Greater(metersBefore, 50f);
            Assert.AreEqual(LinePhase.Brake, line.Phase[corner - 50]);
            Assert.Greater(line.BrakeStrength[corner - 50], 0.5f, "frenar de 52 a 17 m/s es una frenada fuerte");
        }

        [Test]
        public void WetTrackBrakesEarlierAndSlower()
        {
            float[] k = Oval(out int corner, out _);
            var dry = new RacingLine(k, Step, 1f);
            var wet = new RacingLine(k, Step, 0.7f);
            Assert.Less(BrakeStart(wet, corner), BrakeStart(dry, corner));
            Assert.Less(wet.Speed[corner + 40], dry.Speed[corner + 40]);
        }

        [Test]
        public void OvalHasTwoCorners()
        {
            Assert.AreEqual(2, new RacingLine(Oval(out _, out _), Step).CountCorners(12f / 3.6f));
        }
    }
}
