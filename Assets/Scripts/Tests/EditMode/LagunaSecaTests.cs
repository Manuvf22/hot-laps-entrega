using HotLaps.Track;
using NUnit.Framework;
using UnityEngine;

namespace HotLaps.Tests
{
    /// <summary>Los mismos números de TrackData/LagunaSeca/validacion.txt, medidos sobre lo que carga el juego.</summary>
    public class LagunaSecaTests
    {
        private static TrackDefinition Def => TrackCatalog.Get(TrackCatalog.LagunaSecaId);
        private static TrackPath Path => Def.Path;

        [Test]
        public void LengthIsWithinTwoPercentOf3602()
        {
            Debug.Log($"[Laguna] largo {Path.Length:F1} m");
            Assert.That(Path.Length, Is.InRange(3602f * 0.98f, 3602f * 1.02f));
        }

        [Test]
        public void IsCounterClockwise()
        {
            // ∮ κ ds = −2π (negativo = a la izquierda = antihorario visto desde arriba).
            float turn = 0f;
            for (int i = 0; i < Path.Count; i++) turn += Path.Curvature(i) * Path.Step;
            Assert.AreEqual(-2f * Mathf.PI, turn, 0.1f);
        }

        [Test]
        public void HasNoSelfIntersections()
        {
            float sep = Path.MinSeparation(60f, out float a, out float b);
            Debug.Log($"[Laguna] separación mínima {sep:F1} m (s = {a:F0} y {b:F0})");
            Assert.Greater(sep, Def.Width);
        }

        [Test]
        public void ElevationMatchesTheRealTrack()
        {
            float min = float.MaxValue, max = float.MinValue, steepest = 0f;
            for (float s = 0f; s < Path.Length; s += 1f)
            {
                float y = Path.HeightAt(s);
                min = Mathf.Min(min, y);
                max = Mathf.Max(max, y);
                // Pendiente con base de 10 m.
                steepest = Mathf.Max(steepest, Mathf.Abs(Path.HeightAt(s + 10f) - y) / 10f);
            }
            float c = Def.Landmarks["corkscrew"];
            float cork = Path.HeightAt(c) - Path.HeightAt(c + 140f);
            Debug.Log($"[Laguna] desnivel {max - min:F1} m, Corkscrew {cork:F1} m en 140 m, pendiente máx {steepest * 100f:F1} %");
            Assert.That(max - min, Is.InRange(47f, 63f));
            Assert.That(cork, Is.InRange(14f, 22f));
            Assert.Less(steepest, 0.20f);
        }

        [Test]
        public void GatesAreInOrder()
        {
            Assert.Less(Def.FinishDistance, Def.Split1Distance);
            Assert.Less(Def.Split1Distance, Def.Split2Distance);
            Assert.Less(Def.Split2Distance, Path.Length);
        }
    }
}
