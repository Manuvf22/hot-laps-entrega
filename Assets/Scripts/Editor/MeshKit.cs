using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace HotLaps.EditorTools
{
    /// <summary>Armado de mallas simples para la decoración: quads, cajas, cilindros y prismas de planta poligonal.</summary>
    public sealed class MeshKit
    {
        public readonly List<Vector3> V = new List<Vector3>();
        public readonly List<Vector2> UV = new List<Vector2>();
        public readonly List<int> T = new List<int>();

        public int Count => V.Count;

        /// <summary>Quad a-b-c-d en sentido horario visto desde el frente (la cara que se ve).</summary>
        public void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector2 ua, Vector2 ub, Vector2 uc, Vector2 ud, bool twoSided = false)
        {
            int k = V.Count;
            V.Add(a); V.Add(b); V.Add(c); V.Add(d);
            UV.Add(ua); UV.Add(ub); UV.Add(uc); UV.Add(ud);
            T.Add(k); T.Add(k + 1); T.Add(k + 2);
            T.Add(k); T.Add(k + 2); T.Add(k + 3);
            if (twoSided) Quad(d, c, b, a, ud, uc, ub, ua);
        }

        public void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, float uScale = 1f, float vScale = 1f, bool twoSided = false)
            => Quad(a, b, c, d, new Vector2(0, 0), new Vector2(0, vScale), new Vector2(uScale, vScale), new Vector2(uScale, 0), twoSided);

        /// <summary>Caja orientada: centro, medias dimensiones y ejes (right, up, forward). UV en metros.</summary>
        public void Box(Vector3 c, Vector3 half, Vector3 right, Vector3 up, Vector3 fwd, bool bottom = false)
        {
            Vector3 X = right * half.x, Y = up * half.y, Z = fwd * half.z;
            Vector3 P(float sx, float sy, float sz) => c + X * sx + Y * sy + Z * sz;
            float w = half.x * 2f, h = half.y * 2f, d = half.z * 2f;
            Quad(P(-1, -1, -1), P(-1, 1, -1), P(1, 1, -1), P(1, -1, -1), w, h);   // −Z
            Quad(P(1, -1, 1), P(1, 1, 1), P(-1, 1, 1), P(-1, -1, 1), w, h);       // +Z
            Quad(P(-1, -1, 1), P(-1, 1, 1), P(-1, 1, -1), P(-1, -1, -1), d, h);   // −X
            Quad(P(1, -1, -1), P(1, 1, -1), P(1, 1, 1), P(1, -1, 1), d, h);       // +X
            Quad(P(-1, 1, -1), P(-1, 1, 1), P(1, 1, 1), P(1, 1, -1), w, d);       // arriba
            if (bottom) Quad(P(-1, -1, 1), P(-1, -1, -1), P(1, -1, -1), P(1, -1, 1), w, d);
        }

        /// <summary>Caja de a hasta b (eje largo), con ancho y alto; up es la vertical.</summary>
        public void Beam(Vector3 a, Vector3 b, float width, float height)
        {
            Vector3 f = b - a;
            float len = f.magnitude;
            if (len < 1e-3f) return;
            f /= len;
            Vector3 r = Vector3.Cross(Vector3.up, f);
            if (r.sqrMagnitude < 1e-6f) r = Vector3.right;
            r.Normalize();
            Vector3 u = Vector3.Cross(f, r);
            Box((a + b) * 0.5f, new Vector3(width * 0.5f, height * 0.5f, len * 0.5f), r, u, f);
        }

        /// <summary>Cilindro vertical de n lados con tapa.</summary>
        public void Cylinder(Vector3 bottom, float radius, float height, int n)
        {
            int k0 = V.Count;
            for (int i = 0; i <= n; i++)
            {
                float a = i * Mathf.PI * 2f / n;
                var o = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)) * radius;
                V.Add(bottom + o); UV.Add(new Vector2(i / (float)n, 0f));
                V.Add(bottom + o + Vector3.up * height); UV.Add(new Vector2(i / (float)n, 1f));
            }
            for (int i = 0; i < n; i++)
            {
                int a = k0 + i * 2;
                T.Add(a); T.Add(a + 1); T.Add(a + 3);
                T.Add(a); T.Add(a + 3); T.Add(a + 2);
            }
            int c = V.Count;
            V.Add(bottom + Vector3.up * height); UV.Add(new Vector2(0.5f, 0.5f));
            for (int i = 0; i < n; i++)
            {
                float a = i * Mathf.PI * 2f / n;
                V.Add(bottom + Vector3.up * height + new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)) * radius);
                UV.Add(new Vector2(0.5f, 0.5f));
            }
            for (int i = 0; i < n; i++)
            {
                T.Add(c); T.Add(c + 1 + (i + 1) % n); T.Add(c + 1 + i);
            }
        }

        /// <summary>
        /// Prisma de planta poligonal (x, z) entre y0 e y1: paredes con UV en metros (perímetro, altura) y techo
        /// triangulado por orejas.
        /// </summary>
        public void Prism(IList<Vector2> poly, float y0, float y1)
        {
            var p = new List<Vector2>(poly);
            if (p.Count > 2 && (p[0] - p[p.Count - 1]).sqrMagnitude < 1e-4f) p.RemoveAt(p.Count - 1);
            if (p.Count < 3) return;
            if (SignedArea(p) < 0f) p.Reverse();   // antihorario visto desde arriba (x este, z norte)
            float u = 0f;
            for (int i = 0; i < p.Count; i++)
            {
                Vector2 a = p[i], b = p[(i + 1) % p.Count];
                float len = (b - a).magnitude;
                // Pared exterior: con la planta antihoraria, desde afuera a queda a la izquierda y b a la derecha.
                Quad(new Vector3(a.x, y0, a.y), new Vector3(a.x, y1, a.y), new Vector3(b.x, y1, b.y), new Vector3(b.x, y0, b.y),
                    new Vector2(u, y0), new Vector2(u, y1), new Vector2(u + len, y1), new Vector2(u + len, y0));
                u += len;
            }
            int k0 = V.Count;
            foreach (Vector2 q in p)
            {
                V.Add(new Vector3(q.x, y1, q.y));
                UV.Add(new Vector2(0.4f, 0.1f));   // techo liso: un punto de la fachada sin ventanas
            }
            foreach (int idx in EarClip(p))
                T.Add(k0 + idx);
        }

        public static float SignedArea(IList<Vector2> p)
        {
            float a = 0f;
            for (int i = 0; i < p.Count; i++)
            {
                Vector2 u = p[i], w = p[(i + 1) % p.Count];
                a += u.x * w.y - w.x * u.y;
            }
            return a * 0.5f;
        }

        /// <summary>Triángulos de un polígono simple antihorario, devueltos en el orden que Unity ve desde arriba.</summary>
        private static List<int> EarClip(List<Vector2> p)
        {
            var idx = new List<int>();
            for (int i = 0; i < p.Count; i++) idx.Add(i);
            var tris = new List<int>();
            int guard = 0;
            while (idx.Count > 3 && guard++ < 10000)
            {
                bool clipped = false;
                for (int i = 0; i < idx.Count; i++)
                {
                    int ia = idx[(i + idx.Count - 1) % idx.Count], ib = idx[i], ic = idx[(i + 1) % idx.Count];
                    Vector2 a = p[ia], b = p[ib], c = p[ic];
                    if (Cross(b - a, c - b) <= 0f) continue;   // vértice cóncavo
                    bool inside = false;
                    foreach (int j in idx)
                    {
                        if (j == ia || j == ib || j == ic) continue;
                        if (InTriangle(p[j], a, b, c)) { inside = true; break; }
                    }
                    if (inside) continue;
                    tris.Add(ia); tris.Add(ic); tris.Add(ib);
                    idx.RemoveAt(i);
                    clipped = true;
                    break;
                }
                if (!clipped) break;
            }
            if (idx.Count == 3) { tris.Add(idx[0]); tris.Add(idx[2]); tris.Add(idx[1]); }
            return tris;
        }

        private static float Cross(Vector2 a, Vector2 b) => a.x * b.y - a.y * b.x;

        private static bool InTriangle(Vector2 p, Vector2 a, Vector2 b, Vector2 c)
            => Cross(b - a, p - a) >= 0f && Cross(c - b, p - b) >= 0f && Cross(a - c, p - c) >= 0f;

        public Mesh ToMesh(string name)
        {
            var m = new Mesh { name = name };
            if (V.Count > 65000) m.indexFormat = IndexFormat.UInt32;
            m.SetVertices(V);
            m.SetUVs(0, UV);
            m.SetTriangles(T, 0);
            m.RecalculateNormals();
            m.RecalculateBounds();
            return m;
        }
    }
}
