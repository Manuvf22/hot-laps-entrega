using System.Collections.Generic;
using UnityEngine;

namespace HotLaps.Track
{
    /// <summary>Poses del auto a lo largo de una vuelta, con su tiempo de vuelta (Fase 9c).</summary>
    public sealed class GhostLap
    {
        private readonly List<float> times = new List<float>();
        private readonly List<Vector3> positions = new List<Vector3>();
        private readonly List<Quaternion> rotations = new List<Quaternion>();

        public int Count => times.Count;
        public float Duration => times.Count > 0 ? times[times.Count - 1] : 0f;

        /// <summary>Agrega una muestra; los tiempos tienen que crecer.</summary>
        public void Add(float time, Vector3 position, Quaternion rotation)
        {
            if (times.Count > 0 && time <= times[times.Count - 1]) return;
            times.Add(time);
            positions.Add(position);
            rotations.Add(rotation);
        }

        /// <summary>
        /// Pose en el tiempo t (s): busca las muestras vecinas t0 ≤ t ≤ t1 e interpola con u = (t − t0)/(t1 − t0),
        /// lineal en la posición y esférica en la rotación. Fuera del rango devuelve el extremo.
        /// </summary>
        public bool Sample(float t, out Vector3 position, out Quaternion rotation)
        {
            position = Vector3.zero;
            rotation = Quaternion.identity;
            int n = times.Count;
            if (n == 0) return false;
            if (t <= times[0]) { position = positions[0]; rotation = rotations[0]; return true; }
            if (t >= times[n - 1]) { position = positions[n - 1]; rotation = rotations[n - 1]; return true; }

            int lo = 0, hi = n - 1;   // búsqueda binaria: times[lo] ≤ t < times[hi]
            while (hi - lo > 1)
            {
                int mid = (lo + hi) / 2;
                if (times[mid] <= t) lo = mid; else hi = mid;
            }
            float u = (t - times[lo]) / (times[hi] - times[lo]);
            position = Vector3.Lerp(positions[lo], positions[hi], u);
            rotation = Quaternion.Slerp(rotations[lo], rotations[hi], u);
            return true;
        }
    
        /// <summary>Velocidad entre muestras, v = |Δp| / Δt (m/s), en el tiempo medio de cada intervalo.</summary>
        public void SpeedProfile(out float[] time, out float[] speed)
        {
            int n = Mathf.Max(0, times.Count - 1);
            time = new float[n];
            speed = new float[n];
            for (int i = 0; i < n; i++)
            {
                float dt = times[i + 1] - times[i];
                time[i] = 0.5f * (times[i] + times[i + 1]);
                speed[i] = dt > 0f ? (positions[i + 1] - positions[i]).magnitude / dt : 0f;
            }
        }

        /// <summary>Distancia recorrida desde la largada en cada muestra: s(i) = Σ |Δp| (m).</summary>
        public float[] Distances()
        {
            var s = new float[times.Count];
            for (int i = 1; i < s.Length; i++) s[i] = s[i - 1] + (positions[i] - positions[i - 1]).magnitude;
            return s;
        }

        /// <summary>
        /// Delta contra otra vuelta en cada muestra de esta: Δ(i) = t(i) − t_ref(s(i)), con t_ref interpolado en la
        /// misma distancia recorrida. Negativo = esta vuelta va adelante. Las distancias se escalan para que las dos
        /// vueltas midan lo mismo (la línea de cada una puede ser algo más larga o más corta).
        /// </summary>
        public float[] DeltaTo(GhostLap reference)
        {
            float[] s = Distances(), sr = reference.Distances();
            var delta = new float[s.Length];
            if (s.Length < 2 || sr.Length < 2) return delta;
            float scale = sr[sr.Length - 1] / Mathf.Max(s[s.Length - 1], 1f);
            int j = 0;
            for (int i = 0; i < s.Length; i++)
            {
                float d = s[i] * scale;
                while (j < sr.Length - 2 && sr[j + 1] < d) j++;
                float u = Mathf.InverseLerp(sr[j], sr[j + 1], d);
                delta[i] = times[i] - Mathf.Lerp(reference.times[j], reference.times[j + 1], u);
            }
            return delta;
        }

        public float TimeAt(int i) => times[i];
}
}
