using System;
using System.Collections.Generic;

namespace HotLaps.Track
{
    /// <summary>
    /// Triangulación de Delaunay en el plano (Bowyer-Watson con vecinos y puntos insertados en orden de Morton).
    /// La usa el piso de los circuitos con relieve. Devuelve ternas de índices en sentido antihorario.
    /// </summary>
    public static class Delaunay
    {
        public static List<int> Triangulate(double[] xs, double[] ys)
        {
            int n = xs.Length;
            double minX = double.MaxValue, minY = double.MaxValue, maxX = double.MinValue, maxY = double.MinValue;
            for (int i = 0; i < n; i++)
            {
                minX = Math.Min(minX, xs[i]); maxX = Math.Max(maxX, xs[i]);
                minY = Math.Min(minY, ys[i]); maxY = Math.Max(maxY, ys[i]);
            }
            // Coordenadas con un desplazamiento determinista de hasta 5 mm: evita puntos exactamente alineados o cocirculares.
            var x = new double[n + 3];
            var y = new double[n + 3];
            var random = new Random(1);
            for (int i = 0; i < n; i++)
            {
                x[i] = xs[i] + (random.NextDouble() - 0.5) * 0.01;
                y[i] = ys[i] + (random.NextDouble() - 0.5) * 0.01;
            }
            double size = Math.Max(maxX - minX, maxY - minY) + 1.0, mx = (minX + maxX) / 2, my = (minY + maxY) / 2;
            x[n] = mx - 30 * size; y[n] = my - 10 * size;
            x[n + 1] = mx + 30 * size; y[n + 1] = my - 10 * size;
            x[n + 2] = mx; y[n + 2] = my + 30 * size;

            // Triángulo t: vértices v[3t..3t+2]; nb[3t+i] es el vecino del otro lado de la arista opuesta al vértice i.
            var v = new List<int> { n, n + 1, n + 2 };
            var nb = new List<int> { -1, -1, -1 };
            var mark = new List<int> { -1 };
            var free = new Stack<int>();

            var order = new int[n];
            var keys = new long[n];
            for (int i = 0; i < n; i++)
            {
                order[i] = i;
                keys[i] = Morton((int)((xs[i] - minX) / size * 65535), (int)((ys[i] - minY) / size * 65535));
            }
            Array.Sort(keys, order);

            var cavity = new List<int>();
            var edges = new List<(int a, int b, int outside)>();
            var startAt = new int[n + 3];
            var endAt = new int[n + 3];
            int last = 0;
            foreach (int p in order)
            {
                // Buscar el triángulo que contiene a p caminando desde el último creado.
                int t = last;
                for (int guard = 0; guard < v.Count; guard++)
                {
                    int next = -1;
                    for (int k = 0; k < 3 && next < 0; k++)
                    {
                        int i = (k + guard) % 3;
                        int a = v[3 * t + (i + 1) % 3], b = v[3 * t + (i + 2) % 3];
                        if (Orient(x, y, a, b, p) < 0) next = nb[3 * t + i];
                    }
                    if (next < 0) break;
                    t = next;
                }

                // Cavidad: los triángulos cuyo círculo circunscripto contiene a p.
                cavity.Clear();
                edges.Clear();
                cavity.Add(t);
                mark[t] = p;
                for (int c = 0; c < cavity.Count; c++)
                {
                    int q = cavity[c];
                    for (int i = 0; i < 3; i++)
                    {
                        int o = nb[3 * q + i];
                        if (o >= 0 && mark[o] == p) continue;
                        if (o >= 0 && InCircle(x, y, v[3 * o], v[3 * o + 1], v[3 * o + 2], p) > 0)
                        {
                            mark[o] = p;
                            cavity.Add(o);
                        }
                        else edges.Add((v[3 * q + (i + 1) % 3], v[3 * q + (i + 2) % 3], o));
                    }
                }
                foreach (int q in cavity) free.Push(q);

                // Un triángulo nuevo (a, b, p) por cada arista del borde de la cavidad.
                foreach ((int a, int b, int outside) in edges)
                {
                    int id;
                    if (free.Count > 0) id = free.Pop();
                    else
                    {
                        id = mark.Count;
                        mark.Add(-1);
                        for (int i = 0; i < 3; i++) { v.Add(0); nb.Add(-1); }
                    }
                    mark[id] = -1;
                    v[3 * id] = a; v[3 * id + 1] = b; v[3 * id + 2] = p;
                    nb[3 * id + 2] = outside;
                    if (outside >= 0)
                        for (int j = 0; j < 3; j++)
                        {
                            int w = v[3 * outside + j];
                            if (w != a && w != b) { nb[3 * outside + j] = id; break; }
                        }
                    startAt[a] = id;
                    endAt[b] = id;
                    last = id;
                }
                foreach ((int a, int b, int _) in edges)
                {
                    int id = startAt[a];
                    nb[3 * id] = startAt[b];    // arista (b, p)
                    nb[3 * id + 1] = endAt[a];  // arista (p, a)
                }
            }

            var result = new List<int>(v.Count);
            var dead = new HashSet<int>(free);
            for (int t = 0; t < mark.Count; t++)
            {
                if (dead.Contains(t) || v[3 * t] >= n || v[3 * t + 1] >= n || v[3 * t + 2] >= n) continue;
                result.Add(v[3 * t]); result.Add(v[3 * t + 1]); result.Add(v[3 * t + 2]);
            }
            return result;
        }

        private static long Morton(int x, int y)
        {
            long r = 0;
            for (int i = 0; i < 16; i++) r |= ((long)((x >> i) & 1) << (2 * i)) | ((long)((y >> i) & 1) << (2 * i + 1));
            return r;
        }

        /// <summary>Positivo si c está a la izquierda de a→b (terna antihoraria).</summary>
        private static double Orient(double[] x, double[] y, int a, int b, int c)
            => (x[b] - x[a]) * (y[c] - y[a]) - (y[b] - y[a]) * (x[c] - x[a]);

        /// <summary>Positivo si d está dentro del círculo que pasa por a, b, c (antihorario).</summary>
        private static double InCircle(double[] x, double[] y, int a, int b, int c, int d)
        {
            double ax = x[a] - x[d], ay = y[a] - y[d], bx = x[b] - x[d], by = y[b] - y[d], cx = x[c] - x[d], cy = y[c] - y[d];
            return (ax * ax + ay * ay) * (bx * cy - cx * by)
                 - (bx * bx + by * by) * (ax * cy - cx * ay)
                 + (cx * cx + cy * cy) * (ax * by - bx * ay);
        }
    }
}
