using HotLaps.Track;
using NUnit.Framework;
using UnityEngine;

namespace HotLaps.Tests
{
    public class TrackLayoutTests
    {
        private static TrackPath path;
        private static TrackPath Path => path ??= TrackPath.FromLayout(TrackLayout.Default);

        [Test]
        public void LengthIsAboutTwoKilometres()
        {
            Debug.Log($"[Circuito] trazado {TrackLayout.Default.Length:F1} m, spline muestreado {Path.Length:F1} m");
            Assert.AreEqual(2000f, Path.Length, 200f);
            Assert.AreEqual(TrackLayout.Default.Length, Path.Length, 1f, "el spline no reproduce el trazado");
        }

        [Test]
        public void LoopClosesSmoothly()
        {
            // El último punto cae a un paso del primero y la dirección no salta.
            Assert.AreEqual(Path.Step, Vector3.Distance(Path.Point(Path.Count - 1), Path.Point(0)), 0.05f);
            Assert.Less(Vector3.Angle(Path.Forward(Path.Count - 1), Path.Forward(0)), 2f);
        }

        [Test]
        public void IsClockwise()
        {
            // ∮ κ ds = +2π (positivo = a la derecha = horario visto desde arriba).
            float turn = 0f;
            for (int i = 0; i < Path.Count; i++) turn += Path.Curvature(i) * Path.Step;
            Assert.AreEqual(2f * Mathf.PI, turn, 0.05f);
        }

        [Test]
        public void HasNoCrossingsOrSelfIntersections()
        {
            // Dos puntos que están a más de 60 m por la pista tienen que estar a más de 25 m en línea recta:
            // ancho 10 m + pianos 2 × 1,2 m + pasto en el medio. Si hubiera un cruce, la distancia sería 0.
            float min = Path.MinSeparation(60f, out float a, out float b);
            Debug.Log($"[Circuito] separación mínima {min:F1} m entre s = {a:F0} y s = {b:F0}");
            Assert.Greater(min, 25f);
        }

        [Test]
        public void RadiiMatchR5()
        {
            Assert.AreEqual(15f, RadiusAtMiddleOf("Horquilla"), 0.5f, "horquilla");
            Assert.AreEqual(120f, RadiusAtMiddleOf("Curva rápida"), 3f, "curva rápida");
            Assert.AreEqual(500f, Segment("Recta principal").Length, 1e-3f, "recta principal");
        }

        [Test]
        public void SectionsComeInTheR5Order()
        {
            string[] order = { "Recta principal", "Horquilla", "Enlazada 1", "Chicana 1", "Curva rápida" };
            int last = -1;
            foreach (string name in order)
            {
                int i = IndexOf(name);
                Assert.Greater(i, last, name);
                last = i;
            }
        }

        private static float RadiusAtMiddleOf(string name)
        {
            float s = 0f;
            foreach (TrackSegment seg in TrackLayout.Default.Segments)
            {
                if (seg.Name == name) return 1f / Mathf.Abs(Path.Curvature(Mathf.RoundToInt((s + seg.ArcLength * 0.5f) / Path.Step)));
                s += seg.ArcLength;
            }
            throw new AssertionException(name);
        }

        private static TrackSegment Segment(string name)
        {
            foreach (TrackSegment seg in TrackLayout.Default.Segments) if (seg.Name == name) return seg;
            throw new AssertionException(name);
        }

        private static int IndexOf(string name)
        {
            var list = TrackLayout.Default.Segments;
            for (int i = 0; i < list.Count; i++) if (list[i].Name == name) return i;
            return -1;
        }
    }

    /// <summary>Cronometraje con avances sintéticos (sin auto ni escena).</summary>
    public class LapTimerTests
    {
        private const float L = 2000f, Finish = 150f, S1 = 850f, S2 = 1600f;

        /// <summary>Avanza de s0 a s1 (m, puede pasar la meta) a velocidad constante, con paso de 5 ms.</summary>
        private static float Drive(LapTimer timer, float s0, float distance, float speed, float t0)
        {
            const float dt = 0.005f;
            float sign = Mathf.Sign(distance);
            int steps = Mathf.CeilToInt(Mathf.Abs(distance) / (speed * dt));
            // s y t salen del índice del paso (en double) para no acumular error de redondeo de float.
            for (int i = 0; i < steps; i++)
            {
                double sa = s0 + sign * (double)speed * dt * i, sb = s0 + sign * (double)speed * dt * (i + 1);
                double ta = t0 + (double)dt * i, tb = t0 + (double)dt * (i + 1);
                timer.Update(Wrap((float)sa), Wrap((float)sb), (float)ta, (float)tb);
            }
            return (float)(t0 + (double)dt * steps);
        }

        private static float Wrap(float s) => ((s % L) + L) % L;

        [Test]
        public void FullLapTimesAndSectorsAddUp()
        {
            var timer = new LapTimer(L, Finish, S1, S2);
            float t = Drive(timer, 100f, 100f, 40f, 0f);               // vuelta de salida: pasa la meta
            Assert.IsTrue(timer.Running);
            Assert.AreEqual(1, timer.LapNumber);
            t = Drive(timer, 200f, L, 40f, t);                          // una vuelta completa
            Assert.IsTrue(timer.LastLap.HasValue, "no completó la vuelta");
            LapResult lap = timer.LastLap.Value;
            float sum = lap.Sectors[0] + lap.Sectors[1] + lap.Sectors[2];
            Debug.Log($"[Crono] vuelta {lap.Time:F3} s = {lap.Sectors[0]:F3} + {lap.Sectors[1]:F3} + {lap.Sectors[2]:F3}");
            Assert.IsTrue(lap.Valid);
            Assert.AreEqual(lap.Time, sum, 1e-3f, "los sectores no suman el total");
            // A 40 m/s: 2000 m = 50 s, y sectores de 700, 750 y 550 m. El cruce interpolado da la milésima.
            Assert.AreEqual(50f, lap.Time, 1e-3f);
            Assert.AreEqual(17.5f, lap.Sectors[0], 1e-3f);
            Assert.AreEqual(18.75f, lap.Sectors[1], 1e-3f);
            Assert.AreEqual(13.75f, lap.Sectors[2], 1e-3f);
            Assert.AreEqual(50f, timer.BestLap.Value.Time, 1e-3f);
        }

        [Test]
        public void CrossingFinishTheWrongWayDoesNotCount()
        {
            var timer = new LapTimer(L, Finish, S1, S2);
            // Desde atrás de los intermedios hacia la meta en contramano: no arranca el crono.
            Drive(timer, 300f, -300f, 30f, 0f);
            Assert.IsFalse(timer.Running, "contramano arrancó el crono");

            // Arranca bien, vuelve en contramano por la meta y sigue: la vuelta no vale.
            float t = Drive(timer, 100f, 100f, 30f, 0f);
            t = Drive(timer, 200f, -100f, 10f, t);
            t = Drive(timer, 100f, L + 100f, 40f, t);
            Assert.IsTrue(timer.LastLap.HasValue);
            Assert.IsFalse(timer.LastLap.Value.Valid, "una vuelta con contramano contó como válida");
            Assert.IsFalse(timer.BestLap.HasValue);
        }

        [Test]
        public void InvalidatedLapIsNotBestAndNextLapIsClean()
        {
            var timer = new LapTimer(L, Finish, S1, S2);
            float t = Drive(timer, 100f, 100f, 40f, 0f);
            timer.Invalidate("4 ruedas afuera");
            t = Drive(timer, 200f, L, 40f, t);
            Assert.IsFalse(timer.LastLap.Value.Valid);
            Assert.AreEqual("4 ruedas afuera", timer.LastLap.Value.InvalidReason);
            Assert.IsFalse(timer.BestLap.HasValue);
            Assert.IsFalse(timer.CurrentInvalid, "la vuelta siguiente arrancó inválida");
        }

        [Test]
        public void DeltaAgainstBestLap()
        {
            var timer = new LapTimer(L, Finish, S1, S2);
            float t = Drive(timer, 100f, 100f, 40f, 0f);
            t = Drive(timer, 200f, L, 40f, t);                           // mejor: 50 s
            t = Drive(timer, 200f, 1000f, 20f, t);                       // mitad de vuelta a 20 m/s
            // A 1050 m de la meta: la mejor iba en 1050/40 = 26,25 s; ésta en 50/40 + 1000/20 = 51,25 s.
            Assert.AreEqual(25f, timer.Delta(t), 0.05f);
        }

        [Test]
        public void TeleportInvalidates()
        {
            var timer = new LapTimer(L, Finish, S1, S2);
            float t = Drive(timer, 100f, 100f, 40f, 0f);
            timer.Update(200f, 900f, t, t + 0.005f);
            Assert.IsTrue(timer.CurrentInvalid);
        }
    }
}
