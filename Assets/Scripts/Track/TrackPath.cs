using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Splines;

namespace HotLaps.Track
{
    /// <summary>
    /// Línea central del circuito muestreada cada ~1 m sobre el spline cerrado. La usan la malla,
    /// el cronometraje (distancia recorrida) y el delta. Distancia s en m desde el primer punto.
    /// </summary>
    public sealed class TrackPath
    {
        public int Count { get; private set; }
        public float Length { get; private set; }
        public float Step { get; private set; }

        private Vector3[] points;
        private Vector3[] forwards;
        private float[] curvature;   // 1/m, positiva = curva a la derecha

        public TrackPath(Spline spline, float targetStep = 1f)
        {
            // 1) Muestreo fino en t para medir el largo de arco.
            const int fine = 40000;
            var finePoints = new Vector3[fine + 1];
            for (int i = 0; i <= fine; i++)
            {
                float3 p = spline.EvaluatePosition(i / (float)fine);
                finePoints[i] = new Vector3(p.x, p.y, p.z);
            }
            Init(finePoints, targetStep);
        }

        /// <summary>
        /// Línea central cerrada dada como polilínea con altura (m), sin repetir el primer punto al final.
        /// Se remuestrea a paso constante con interpolación lineal entre vértices.
        /// </summary>
        public TrackPath(Vector3[] closedPolyline, float targetStep = 1f)
        {
            var finePoints = new Vector3[closedPolyline.Length + 1];
            closedPolyline.CopyTo(finePoints, 0);
            finePoints[closedPolyline.Length] = closedPolyline[0];
            Init(finePoints, targetStep);
        }

        /// <summary>finePoints: polilínea densa que termina donde empieza.</summary>
        private void Init(Vector3[] finePoints, float targetStep)
        {
            int fine = finePoints.Length - 1;
            var fineDist = new float[fine + 1];
            for (int i = 1; i <= fine; i++) fineDist[i] = fineDist[i - 1] + Vector3.Distance(finePoints[i], finePoints[i - 1]);
            Length = fineDist[fine];

            // 2) Remuestreo a paso constante en distancia.
            Count = Mathf.RoundToInt(Length / targetStep);
            Step = Length / Count;
            points = new Vector3[Count];
            int j = 0;
            for (int i = 0; i < Count; i++)
            {
                float s = i * Step;
                while (j < fine - 1 && fineDist[j + 1] < s) j++;
                float u = Mathf.InverseLerp(fineDist[j], fineDist[j + 1], s);
                points[i] = Vector3.Lerp(finePoints[j], finePoints[j + 1], u);
            }

            // 3) Dirección y curvatura en planta: κ = Δrumbo/Δs con puntos a ±3 m (la altura no cuenta para el rumbo).
            forwards = new Vector3[Count];
            curvature = new float[Count];
            int k = Mathf.Max(1, Mathf.RoundToInt(3f / Step));
            for (int i = 0; i < Count; i++)
            {
                Vector3 a = points[Wrap(i - 1)], b = points[Wrap(i + 1)];
                forwards[i] = (b - a).normalized;
                Vector3 back = Flat(points[i] - points[Wrap(i - k)]);
                Vector3 ahead = Flat(points[Wrap(i + k)] - points[i]);
                float turn = Vector3.SignedAngle(back, ahead, Vector3.up) * Mathf.Deg2Rad;
                curvature[i] = turn / (back.magnitude * 0.5f + ahead.magnitude * 0.5f);
            }
        }

        public static TrackPath FromLayout(TrackLayout layout) => new TrackPath(layout.BuildSpline());

        public int Wrap(int i) => ((i % Count) + Count) % Count;
        public float WrapDistance(float s) => ((s % Length) + Length) % Length;
        /// <summary>Diferencia b − a llevada a (−L/2, L/2].</summary>
        public float DeltaDistance(float a, float b)
        {
            float d = WrapDistance(b - a);
            return d > Length * 0.5f ? d - Length : d;
        }

        public Vector3 Point(int i) => points[Wrap(i)];
        public Vector3 Forward(int i) => forwards[Wrap(i)];
        /// <summary>Derecha horizontal mirando hacia adelante: arriba × adelante, normalizada (en pendiente el producto mide cos θ).</summary>
        public Vector3 Right(int i) => Vector3.Cross(Vector3.up, forwards[Wrap(i)]).normalized;
        public float Curvature(int i) => curvature[Wrap(i)];

        private float[] bank;        // pendiente lateral (adimensional), positiva = lado derecho más alto
        private float bankEdge;      // m: hasta dónde sigue inclinada la sección; más afuera queda a esa altura

        /// <summary>Peralte: pendientes repartidas a lo largo de la vuelta, desde el primer punto.</summary>
        public void SetBank(float[] values, float edge)
        {
            bank = new float[Count];
            for (int i = 0; i < Count; i++)
            {
                float f = i / (float)Count * values.Length;
                int k = Mathf.FloorToInt(f);
                bank[i] = Mathf.Lerp(values[k % values.Length], values[(k + 1) % values.Length], f - k);
            }
            bankEdge = edge;
        }

        public bool Banked => bank != null;
        public float BankEdge => bankEdge;

        /// <summary>Altura (m) sobre la línea central a un desplazamiento lateral: h = pendiente · desplazamiento.</summary>
        public float LateralHeight(int i, float offset)
            => bank == null ? 0f : bank[Wrap(i)] * Mathf.Clamp(offset, -bankEdge, bankEdge);

        public float LateralHeightAt(float s, float offset)
        {
            float f = WrapDistance(s) / Step;
            int i = Mathf.FloorToInt(f);
            return Mathf.Lerp(LateralHeight(i, offset), LateralHeight(i + 1, offset), f - i);
        }

        /// <summary>Punto a un desplazamiento lateral de la línea central (positivo a la derecha), con su peralte.</summary>
        public Vector3 At(int i, float offset) => Point(i) + Right(i) * offset + Vector3.up * LateralHeight(i, offset);

        public Vector3 PositionAt(float s)
        {
            float f = WrapDistance(s) / Step;
            int i = Mathf.FloorToInt(f);
            return Vector3.Lerp(Point(i), Point(i + 1), f - i);
        }

        public Vector3 ForwardAt(float s)
        {
            float f = WrapDistance(s) / Step;
            int i = Mathf.FloorToInt(f);
            return Vector3.Slerp(Forward(i), Forward(i + 1), f - i).normalized;
        }

        /// <summary>
        /// Proyecta una posición sobre la línea central. Con hint ≥ 0 busca solo ±window puntos alrededor
        /// (así la horquilla no salta a la recta vecina); con hint &lt; 0 busca en todo el circuito.
        /// Devuelve la distancia s y el desplazamiento lateral (m, positivo a la derecha).
        /// </summary>
        public float Project(Vector3 position, int hint, int window, out float lateral, out int index)
        {
            int from = hint >= 0 ? hint - window : 0;
            int to = hint >= 0 ? hint + window : Count - 1;
            float best = float.MaxValue;
            index = 0;
            for (int i = from; i <= to; i++)
            {
                Vector3 d = position - points[Wrap(i)];
                float sq = d.x * d.x + d.z * d.z;
                if (sq < best) { best = sq; index = Wrap(i); }
            }

            // Proyección sobre el segmento que va al punto siguiente o al anterior.
            float s = ProjectOnSegment(position, index, out lateral);
            return s;
        }

        private float ProjectOnSegment(Vector3 position, int i, out float lateral)
        {
            Vector3 p = Flat(position);
            Vector3 a = Flat(points[i]);
            Vector3 fwd = Flat(forwards[i]).normalized;
            float along = Vector3.Dot(p - a, fwd);
            lateral = Vector3.Dot(p - a, Vector3.Cross(Vector3.up, fwd));
            return WrapDistance(i * Step + along);
        }

        private static Vector3 Flat(Vector3 v) => new Vector3(v.x, 0f, v.z);

        /// <summary>Altura de la línea central en s (m).</summary>
        public float HeightAt(float s) => PositionAt(s).y;

        /// <summary>
        /// Menor distancia entre dos puntos de la línea central separados más de minArc metros por la pista.
        /// Si es mayor que el ancho más un margen, no hay cruces ni autointersecciones.
        /// </summary>
        public float MinSeparation(float minArc, out float atA, out float atB)
        {
            float best = float.MaxValue;
            atA = atB = 0f;
            int skip = Mathf.CeilToInt(minArc / Step);
            for (int i = 0; i < Count; i++)
            {
                for (int j = i + skip; j < Count; j++)
                {
                    if (Count - (j - i) < skip) break;
                    float d = Vector3.Distance(points[i], points[j]);
                    if (d < best) { best = d; atA = i * Step; atB = j * Step; }
                }
            }
            return best;
        }
    }
}
