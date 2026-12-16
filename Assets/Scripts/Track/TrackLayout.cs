using System;
using System.Collections.Generic;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Splines;

namespace HotLaps.Track
{
    /// <summary>Tramo del trazado: recta (Radius = 0) o arco de radio fijo. Ángulo positivo = curva a la derecha.</summary>
    public readonly struct TrackSegment
    {
        public readonly string Name;
        public readonly float Length;       // m (solo rectas)
        public readonly float Radius;       // m (solo arcos)
        public readonly float AngleDeg;     // ° (solo arcos)
        public readonly bool DirtTrap;

        public bool IsArc => Radius > 0f;
        public float ArcLength => IsArc ? Radius * Mathf.Abs(AngleDeg) * Mathf.Deg2Rad : Length;

        private TrackSegment(string name, float length, float radius, float angle, bool dirt)
        {
            Name = name; Length = length; Radius = radius; AngleDeg = angle; DirtTrap = dirt;
        }

        public static TrackSegment Straight(string name, float length) => new TrackSegment(name, length, 0f, 0f, false);
        public static TrackSegment Arc(string name, float radius, float angleDeg, bool dirt = false)
            => new TrackSegment(name, 0f, radius, angleDeg, dirt);
    }

    /// <summary>
    /// Circuito de R5, sentido horario, definido con rectas y arcos en código (radios exactos).
    /// Rumbo h: 0 = norte (+z), 90° = este (+x); doblar a la derecha suma ángulo.
    /// Las rectas "Vuelta" y "Fondo" se calculan para que el trazado cierre (ver Create).
    /// </summary>
    public sealed class TrackLayout
    {
        public const float Width = 10f;                // m
        public const float FinishDistance = 150f;      // m desde el inicio de la recta principal
        public const float Split1Distance = 850f;      // en la recta larga del este
        public const float Split2Distance = 1600f;     // en la recta del fondo

        public IReadOnlyList<TrackSegment> Segments { get; }
        public float Length { get; }

        private TrackLayout(List<TrackSegment> segments)
        {
            Segments = segments;
            float sum = 0f;
            foreach (TrackSegment s in segments) sum += s.ArcLength;
            Length = sum;
        }

        public static TrackLayout Default { get; } = Create();

        private static List<TrackSegment> Build(float back, float bottom) => new List<TrackSegment>
        {
            TrackSegment.Straight("Recta principal", 500f),
            TrackSegment.Arc("Horquilla", 15f, 180f, dirt: true),
            TrackSegment.Straight("Salida horquilla", 80f),
            TrackSegment.Arc("Enlazada 1", 50f, -90f),
            TrackSegment.Straight("Recta este", 300f),
            TrackSegment.Arc("Enlazada 2", 50f, 90f),
            TrackSegment.Straight("Vuelta", back),
            TrackSegment.Arc("Chicana 1", 25f, 40f, dirt: true),
            TrackSegment.Arc("Chicana 2", 25f, -80f, dirt: true),
            TrackSegment.Arc("Chicana 3", 25f, 40f, dirt: true),
            TrackSegment.Straight("Salida chicana", 60f),
            TrackSegment.Arc("Curva 90", 40f, 90f),
            TrackSegment.Straight("Fondo", bottom),
            TrackSegment.Arc("Curva rápida", 120f, 90f),
        };

        /// <summary>
        /// Cierre: con las dos rectas incógnita en 0 el trazado termina en E. Esas rectas apuntan
        /// al sur (u_v) y al oeste (u_f), así que b·u_v + f·u_f = −E da sus largos (regla de Cramer).
        /// </summary>
        private static TrackLayout Create()
        {
            Vector2 end = EndPoint(Build(0f, 0f), out float headingCheck, out Vector2 dirBack, out Vector2 dirBottom);
            float det = dirBack.x * dirBottom.y - dirBack.y * dirBottom.x;
            float back = (-end.x * dirBottom.y + end.y * dirBottom.x) / det;
            float bottom = (dirBack.x * -end.y - dirBack.y * -end.x) / det;
            if (back < 50f || bottom < 50f || Mathf.Abs(headingCheck - 360f) > 0.01f)
                throw new InvalidOperationException("El trazado no cierra con rectas positivas.");
            return new TrackLayout(Build(back, bottom));
        }

        /// <summary>Dirección de avance para un rumbo h (rad): (sen h, cos h) en (x, z).</summary>
        public static Vector2 Direction(float headingRad) => new Vector2(Mathf.Sin(headingRad), Mathf.Cos(headingRad));

        /// <summary>
        /// Desplazamiento exacto de un arco de radio R que lleva el rumbo de h0 a h1 (signo s = +1 derecha):
        /// ∫ dir ds con ds = R·|dh| → R·s·(cos h0 − cos h1, sen h1 − sen h0).
        /// </summary>
        public static Vector2 ArcDisplacement(float radius, float h0, float h1)
        {
            float sign = Mathf.Sign(h1 - h0);
            return radius * sign * new Vector2(Mathf.Cos(h0) - Mathf.Cos(h1), Mathf.Sin(h1) - Mathf.Sin(h0));
        }

        private static Vector2 EndPoint(List<TrackSegment> segments, out float totalHeadingDeg, out Vector2 dirBack, out Vector2 dirBottom)
        {
            Vector2 p = Vector2.zero;
            float h = 0f;
            dirBack = dirBottom = Vector2.zero;
            foreach (TrackSegment s in segments)
            {
                if (s.Name == "Vuelta") dirBack = Direction(h);
                if (s.Name == "Fondo") dirBottom = Direction(h);
                if (s.IsArc)
                {
                    float h1 = h + s.AngleDeg * Mathf.Deg2Rad;
                    p += ArcDisplacement(s.Radius, h, h1);
                    h = h1;
                }
                else p += Direction(h) * s.Length;
            }
            totalHeadingDeg = h * Mathf.Rad2Deg;
            return p;
        }

        /// <summary>
        /// Spline cerrado de Bézier cúbicas. Cada arco se parte en trozos de hasta 45°; un trozo de ángulo φ
        /// usa manijas de largo k = 4/3·tan(φ/4)·R (error de radio &lt; 0,01 %). Una recta usa k = L/3.
        /// </summary>
        public Spline BuildSpline()
        {
            var pieces = new List<(Vector2 start, float heading, float handle)>();
            Vector2 p = Vector2.zero;
            float h = 0f;
            foreach (TrackSegment s in Segments)
            {
                if (!s.IsArc)
                {
                    pieces.Add((p, h, s.Length / 3f));
                    p += Direction(h) * s.Length;
                    continue;
                }
                int n = Mathf.CeilToInt(Mathf.Abs(s.AngleDeg) / 45f);
                float step = s.AngleDeg * Mathf.Deg2Rad / n;
                float handle = 4f / 3f * Mathf.Tan(Mathf.Abs(step) / 4f) * s.Radius;
                for (int i = 0; i < n; i++)
                {
                    pieces.Add((p, h, handle));
                    p += ArcDisplacement(s.Radius, h, h + step);
                    h += step;
                }
            }

            var spline = new Spline { Closed = true };
            for (int i = 0; i < pieces.Count; i++)
            {
                (Vector2 start, float heading, float handleOut) = pieces[i];
                float handleIn = pieces[(i - 1 + pieces.Count) % pieces.Count].handle;
                Vector2 d = Direction(heading);
                var dir = new float3(d.x, 0f, d.y);
                var knot = new BezierKnot(new float3(start.x, 0f, start.y), -dir * handleIn, dir * handleOut, quaternion.identity);
                spline.Add(knot, TangentMode.Broken);
            }
            return spline;
        }
    }
}
