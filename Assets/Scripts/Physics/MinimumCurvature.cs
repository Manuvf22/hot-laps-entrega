using System;

namespace HotLaps.Physics
{
    /// <summary>
    /// Trazada de mínima curvatura (Fase 9h). La línea es la central corrida n(i) metros hacia la derecha:
    /// Q(i) = P(i) + n(i)·R(i), con |n| ≤ ancho disponible. La segunda diferencia d(i) = Q(i−1) − 2·Q(i) + Q(i+1)
    /// vale κ·Δs² en su parte lateral, así que minimizar la suma de esas partes al cuadrado es minimizar Σ κ²: la línea que menos dobla en total, la que abre en la
    /// entrada, toca el vértice y sale abierta. En una horquilla de 180° reparte el giro en un tramo largo y por eso
    /// recorre un rato el borde de adentro: la κ máxima puede quedar mayor que la de la central aunque la total baje.
    /// Se resuelve con Gauss-Seidel proyectado (cada n(i) óptimo con los demás fijos y recortado a los bordes), primero
    /// con puntos cada 16 m y después cada 8 y 4 m, para que las curvas largas converjan rápido.
    /// </summary>
    public static class MinimumCurvature
    {
        public const float CarMargin = 1.3f;   // m entre la línea y el borde (media trocha + resto)
        private static readonly int[] LevelSteps = { 16, 8, 4 };   // m entre puntos en cada nivel
        private const int Sweeps = 3000;

        /// <param name="px">x de la central en cada punto, separados <paramref name="step"/> m (circuito cerrado).</param>
        /// <param name="rx">x del vector a la derecha (unitario, horizontal).</param>
        /// <param name="halfWidth">Mitad del ancho de pista (m); la línea queda a CarMargin del borde.</param>
        /// <returns>n(i) en metros, positivo a la derecha.</returns>
        public static float[] Solve(float[] px, float[] pz, float[] rx, float[] rz, float step, float halfWidth)
        {
            int count = px.Length;
            float limit = Math.Max(0f, halfWidth - CarMargin);
            float[] offset = null;
            foreach (int levelStep in LevelSteps)
            {
                // Cantidad de puntos del nivel, repartidos parejo en toda la vuelta (sin tramo corto al cerrar).
                int m = (int)Math.Round(count * step / levelStep);
                if (m < 8 || m > count) continue;
                var lx = new float[m]; var lz = new float[m]; var lrx = new float[m]; var lrz = new float[m];
                var n = new float[m];
                for (int j = 0; j < m; j++)
                {
                    float i = (float)j * count / m;
                    lx[j] = At(px, i); lz[j] = At(pz, i); lrx[j] = At(rx, i); lrz[j] = At(rz, i);
                    n[j] = offset == null ? 0f : At(offset, (float)j * offset.Length / m);
                }
                Relax(lx, lz, lrx, lrz, n, limit);
                offset = n;
            }
            var result = new float[count];
            for (int i = 0; i < count; i++) result[i] = offset == null ? 0f : At(offset, (float)i * offset.Length / count);
            return result;
        }

        /// <summary>Valor de una lista cerrada en la posición fraccionaria x (interpolación lineal).</summary>
        private static float At(float[] v, float x)
        {
            int a = (int)Math.Floor(x);
            float t = x - a;
            return v[a % v.Length] * (1f - t) + v[(a + 1) % v.Length] * t;
        }

        /// <summary>
        /// Con n(i) como única incógnita, i aparece en tres segundas diferencias d(j) = c(j) + a(j)·n(i)·R(i), con
        /// a = 1, −2, 1 para j = i−1, i, i+1. De cada d(j) cuenta solo la parte lateral e(j) = d(j)·R(j) (la que
        /// curva; la otra solo dice que los puntos quedaron desparejos). El mínimo de Σ e(j)² es
        /// n(i) = −Σ g(j)·(c(j)·R(j)) / Σ g(j)², con g(j) = a(j)·(R(i)·R(j)). Sobre-relajación ω = 1,7 y recorte a ±limit.
        /// </summary>
        private static void Relax(float[] x, float[] z, float[] rx, float[] rz, float[] n, float limit)
        {
            int m = x.Length;
            var qx = new float[m]; var qz = new float[m];
            for (int i = 0; i < m; i++) { qx[i] = x[i] + n[i] * rx[i]; qz[i] = z[i] + n[i] * rz[i]; }
            const float omega = 1.7f;
            for (int sweep = 0; sweep < Sweeps; sweep++)
            {
                float change = 0f;
                for (int i = 0; i < m; i++)
                {
                    int a = (i - 2 + m) % m, b = (i - 1 + m) % m, c = (i + 1) % m, d = (i + 2) % m;
                    // Q(i) sin su desplazamiento: P(i); las diferencias que tocan a i, con Q(i) = P(i):
                    float c1x = qx[a] - 2f * qx[b] + x[i], c1z = qz[a] - 2f * qz[b] + z[i];   // j = i−1, a = 1
                    float c2x = qx[b] - 2f * x[i] + qx[c], c2z = qz[b] - 2f * z[i] + qz[c];   // j = i,   a = −2
                    float c3x = x[i] - 2f * qx[c] + qx[d], c3z = z[i] - 2f * qz[c] + qz[d];   // j = i+1, a = 1
                    float g1 = rx[i] * rx[b] + rz[i] * rz[b];
                    float g2 = -2f * (rx[i] * rx[i] + rz[i] * rz[i]);
                    float g3 = rx[i] * rx[c] + rz[i] * rz[c];
                    float e1 = c1x * rx[b] + c1z * rz[b];
                    float e2 = c2x * rx[i] + c2z * rz[i];
                    float e3 = c3x * rx[c] + c3z * rz[c];
                    float best = -(g1 * e1 + g2 * e2 + g3 * e3) / (g1 * g1 + g2 * g2 + g3 * g3);
                    float next = Math.Clamp(n[i] + omega * (best - n[i]), -limit, limit);
                    change = Math.Max(change, Math.Abs(next - n[i]));
                    n[i] = next;
                    qx[i] = x[i] + next * rx[i];
                    qz[i] = z[i] + next * rz[i];
                }
                if (change < 1e-4f) break;
            }
        }

        /// <summary>
        /// Curvatura con signo de la polilínea cerrada Q (1/m): ángulo entre los tramos que van a span puntos atrás y
        /// adelante, dividido por el largo medio de esos tramos. Positiva doblando a la derecha, como TrackPath.
        /// </summary>
        public static float[] Curvature(float[] qx, float[] qz, int span = 1)
        {
            int m = qx.Length;
            var k = new float[m];
            for (int i = 0; i < m; i++)
            {
                int a = ((i - span) % m + m) % m, c = (i + span) % m;
                float ux = qx[i] - qx[a], uz = qz[i] - qz[a];
                float vx = qx[c] - qx[i], vz = qz[c] - qz[i];
                float lu = (float)Math.Sqrt(ux * ux + uz * uz), lv = (float)Math.Sqrt(vx * vx + vz * vz);
                if (lu < 1e-6f || lv < 1e-6f) continue;
                // Δθ = atan2(u × v, u · v); en el plano x-z visto desde arriba, doblar a la derecha da u×v < 0,
                // por eso el signo menos.
                float cross = ux * vz - uz * vx, dot = ux * vx + uz * vz;
                k[i] = -(float)Math.Atan2(cross, dot) / (0.5f * (lu + lv));
            }
            return k;
        }
    }
}
