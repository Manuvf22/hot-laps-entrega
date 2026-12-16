using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace HotLaps.Track
{
    /// <summary>
    /// Piso de un circuito con relieve: una sola superficie triangulada que comparte los bordes del asfalto, sigue la
    /// altura de la pista y, lejos de ella, pasa al relieve real si se le da. Las trampas de grava son triángulos de la
    /// misma superficie (no una cinta encima), así no hay escalones en ningún lado. El collider es la malla que se ve.
    /// </summary>
    public sealed class GroundMesh
    {
        private const float Reach = 80f;       // m: hasta dónde pesa un punto de la pista en la altura
        private const float NearTrack = 25f;   // m: hasta acá el piso es solo el de la pista
        private const float FarTrack = 80f;    // m: de acá en más es solo el relieve real
        private const float Cell = 5f;         // m: grilla de relleno
        private const float Under = 0.015f;    // m: el pasto queda este poco debajo de la sección de la pista
        private const float Bucket = 40f;      // m
        private const float BankFade = 10f;    // m: en cuánto se aplana el peralte fuera del piano
        private const float ChunkSize = 200f;  // m

        private readonly TrackDefinition def;
        private readonly TrackPath path;
        private readonly Rect domain;
        private readonly Func<float, float, float> far;
        private readonly float skirtY;
        private readonly float half, curbEdge;
        private readonly Dictionary<Vector2Int, List<int>> buckets = new Dictionary<Vector2Int, List<int>>();

        /// <summary>
        /// Sin relieve real (tests): el piso llega hasta 60 m de la pista. Con relieve: cubre <paramref name="domain"/>
        /// y el borde baja a <paramref name="skirtY"/> para que no se vea el corte contra el suelo lejano.
        /// </summary>
        public GroundMesh(TrackDefinition def, TrackPath path, Rect domain = default,
            Func<float, float, float> far = null, float skirtY = float.NaN)
        {
            this.def = def;
            this.path = path;
            this.far = far;
            this.skirtY = skirtY;
            half = def.Width * 0.5f;
            curbEdge = half + TrackBuilder.CurbWidth;
            Vector3 min = Vector3.positiveInfinity, max = Vector3.negativeInfinity;
            for (int i = 0; i < path.Count; i++)
            {
                Vector3 p = path.Point(i);
                min = Vector3.Min(min, p);
                max = Vector3.Max(max, p);
                var key = Key(p.x, p.z);
                if (!buckets.TryGetValue(key, out var list)) buckets[key] = list = new List<int>();
                list.Add(i);
            }
            this.domain = domain.width > 0f ? domain : Rect.MinMaxRect(min.x - 60f, min.z - 60f, max.x + 60f, max.z + 60f);
        }

        private static Vector2Int Key(float x, float z) => new Vector2Int(Mathf.FloorToInt(x / Bucket), Mathf.FloorToInt(z / Bucket));

        /// <summary>Distancia en planta (m) al punto más cercano de la línea central y su índice; ∞ si está a más de maxR.</summary>
        private float Nearest(float x, float z, float maxR, out int index)
        {
            index = -1;
            float best = maxR * maxR;
            Vector2Int c = Key(x, z);
            int r = Mathf.CeilToInt(maxR / Bucket);
            for (int bz = c.y - r; bz <= c.y + r; bz++)
            for (int bx = c.x - r; bx <= c.x + r; bx++)
            {
                if (!buckets.TryGetValue(new Vector2Int(bx, bz), out var list)) continue;
                foreach (int i in list)
                {
                    Vector3 p = path.Point(i);
                    float d2 = (p.x - x) * (p.x - x) + (p.z - z) * (p.z - z);
                    if (d2 < best) { best = d2; index = i; }
                }
            }
            return index < 0 ? float.PositiveInfinity : Mathf.Sqrt(best);
        }

        /// <summary>
        /// Altura del piso (m). Cerca de la pista: promedio de la altura que tendría la sección de cada punto de la línea
        /// central, pesado por w = (1 − d/80)² / (d − borde + 0,5)², con d la distancia en planta. El punto de al lado
        /// domina y entre dos tramos a distinta altura queda una rampa continua. Entre 25 y 80 m pasa al relieve real con
        /// la curva suave t²(3 − 2t).
        /// </summary>
        public float Height(float x, float z)
        {
            float sumW = 0f, sumH = 0f, nearest = float.MaxValue;
            Vector2Int c = Key(x, z);
            int r = Mathf.CeilToInt(Reach / Bucket);
            for (int bz = c.y - r; bz <= c.y + r; bz++)
            for (int bx = c.x - r; bx <= c.x + r; bx++)
            {
                if (!buckets.TryGetValue(new Vector2Int(bx, bz), out var list)) continue;
                foreach (int i in list)
                {
                    Vector3 p = path.Point(i);
                    float dx = x - p.x, dz = z - p.z;
                    float d = Mathf.Sqrt(dx * dx + dz * dz);
                    nearest = Mathf.Min(nearest, d);
                    if (d >= Reach) continue;
                    Vector3 right = path.Right(i);
                    float t = Mathf.Max(d - curbEdge, 0f) + 0.5f, taper = 1f - d / Reach;
                    float w = taper * taper / (t * t);
                    sumW += w;
                    sumH += w * (p.y + SectionHeight(i, dx * right.x + dz * right.z));
                }
            }
            if (sumW <= 0f) return far != null ? far(x, z) : path.Point(0).y;
            float h = sumH / sumW;
            if (far == null) return h;
            float blend = Mathf.Clamp01((nearest - NearTrack) / (FarTrack - NearTrack));
            return Mathf.Lerp(h, far(x, z), blend * blend * (3f - 2f * blend));
        }

        /// <summary>
        /// Altura de la sección fuera de la pista. Con peralte no se corta en seco en el borde del piano (quedaba una V que
        /// levantaba una rueda, sobre todo en el Corkscrew): sigue con la misma pendiente y se aplana de a poco,
        /// o' = E + L·(1 − e^(−(|o| − E)/L)), con E el borde del piano y L = 10 m.
        /// </summary>
        private float SectionHeight(int i, float offset)
        {
            float o = Mathf.Abs(offset);
            if (!path.Banked || o <= curbEdge) return path.LateralHeight(i, offset);
            float eased = curbEdge + BankFade * (1f - Mathf.Exp(-(o - curbEdge) / BankFade));
            return path.LateralHeight(i, Mathf.Sign(offset) * curbEdge) * (eased / curbEdge);
        }

        /// <summary>Crea los objetos "Grass" y "Gravel" bajo root (por zonas de 200 m) y devuelve las mallas.</summary>
        public List<Mesh> Build(Transform root, Material grass, Material gravel)
        {
            var points = new List<Vector3>();
            var onAsphaltEdge = new List<bool>();
            var taken = new HashSet<Vector2Int>();   // celdas de 2 m ocupadas por las filas junto a la pista
            void Add(Vector3 p, bool edge, bool ring)
            {
                points.Add(p);
                onAsphaltEdge.Add(edge);
                if (ring) taken.Add(new Vector2Int(Mathf.RoundToInt(p.x / 2f), Mathf.RoundToInt(p.z / 2f)));
            }

            // 1) Filas paralelas a la pista: el borde del asfalto y el del piano (mismos vértices que esas mallas, cada
            // metro) y luego cada vez más abiertas, hasta pasar la trampa de grava. Ninguna entra en otro tramo.
            float[] offsets = { half, curbEdge, curbEdge + 2.5f, curbEdge + 5f, curbEdge + 8f, curbEdge + 11f, curbEdge + 14f, curbEdge + 17f };
            for (int k = 0; k < offsets.Length; k++)
            {
                float o = offsets[k];
                int stride = k < 3 ? 1 : 3;
                foreach (float side in new[] { -1f, 1f })
                    for (int i = 0; i < path.Count; i += stride)
                    {
                        if (!TrackBuilder.Fits(path, i, side * o)) continue;
                        Vector3 p = path.At(i, side * o);
                        if (k > 0 && Nearest(p.x, p.z, 2f * o + 1f, out _) < o - 0.3f) continue;
                        if (k == 1) p.y -= 0.001f;                       // justo bajo el piano
                        else if (k > 1) p.y = Height(p.x, p.z) - Under;
                        Add(p, k == 0, true);
                    }
            }

            // 2) Relleno en grilla: cada 5 m hasta 60 m de la pista, cada 10 hasta 150 y cada 20 más lejos.
            int nx = Mathf.Max(1, Mathf.RoundToInt(domain.width / Cell)), nz = Mathf.Max(1, Mathf.RoundToInt(domain.height / Cell));
            for (int iz = 0; iz <= nz; iz++)
            for (int ix = 0; ix <= nx; ix++)
            {
                float x = domain.xMin + ix * domain.width / nx, z = domain.yMin + iz * domain.height / nz;
                bool border = ix == 0 || iz == 0 || ix == nx || iz == nz;
                float d = Nearest(x, z, 150f, out _);
                int step = d < 60f ? 1 : d < 150f ? 2 : 4;
                if (!border && (ix % step != 0 || iz % step != 0)) continue;
                if (!border && (d < curbEdge + 1.5f || taken.Contains(new Vector2Int(Mathf.RoundToInt(x / 2f), Mathf.RoundToInt(z / 2f)))))
                    continue;
                float y = border && !float.IsNaN(skirtY) ? skirtY : Height(x, z) - Under;
                Add(new Vector3(x, y, z), false, false);
            }

            // 3) Triangular y sacar lo que cae sobre el asfalto.
            var xs = new double[points.Count];
            var zs = new double[points.Count];
            for (int i = 0; i < points.Count; i++) { xs[i] = points[i].x; zs[i] = points[i].z; }
            List<int> all = Delaunay.Triangulate(xs, zs);

            bool[] dirtLeft = TrackBuilder.Dilate(path, i => def.IsDirt(i * path.Step, true), 15);
            bool[] dirtRight = TrackBuilder.Dilate(path, i => def.IsDirt(i * path.Step, false), 15);
            var normals = new Vector3[points.Count];
            var chunks = new SortedDictionary<(int, int, int), List<int>>();   // (0 pasto / 1 grava, zona x, zona z)
            for (int t = 0; t < all.Count; t += 3)
            {
                int a = all[t], b = all[t + 1], c = all[t + 2];
                if (onAsphaltEdge[a] && onAsphaltEdge[b] && onAsphaltEdge[c]) continue;
                Vector3 centre = (points[a] + points[b] + points[c]) / 3f;
                float d = Nearest(centre.x, centre.z, 40f, out int i);
                if (d < half - 0.3f) continue;

                int type = 0;
                if (i >= 0 && d >= curbEdge && d <= curbEdge + TrackBuilder.DirtWidth + 0.5f)
                {
                    bool left = Vector3.Dot(centre - path.Point(i), path.Right(i)) < 0f;
                    if (left ? dirtLeft[i] : dirtRight[i]) type = 1;
                }
                var key = (type, Mathf.FloorToInt(centre.x / ChunkSize), Mathf.FloorToInt(centre.z / ChunkSize));
                if (!chunks.TryGetValue(key, out var list)) chunks[key] = list = new List<int>();
                // Unity dibuja la cara horaria vista desde arriba: (a, c, b). La normal se acumula en toda la superficie,
                // así no hay costura entre zonas.
                list.Add(a); list.Add(c); list.Add(b);
                Vector3 n = Vector3.Cross(points[c] - points[a], points[b] - points[a]);
                normals[a] += n; normals[b] += n; normals[c] += n;
            }

            var meshes = new List<Mesh>();
            var parents = new Transform[2];
            var map = new Dictionary<int, int>();
            foreach (var pair in chunks)
            {
                (int type, int cx, int cz) = pair.Key;
                if (parents[type] == null)
                {
                    parents[type] = new GameObject(type == 0 ? "Grass" : "Gravel").transform;
                    parents[type].SetParent(root, false);
                }
                var v = new List<Vector3>();
                var norm = new List<Vector3>();
                var uv = new List<Vector2>();
                var tri = new List<int>(pair.Value.Count);
                map.Clear();
                foreach (int i in pair.Value)
                {
                    if (!map.TryGetValue(i, out int k))
                    {
                        map[i] = k = v.Count;
                        v.Add(points[i]);
                        norm.Add(normals[i].normalized);
                        // Pasto en decenas de metros; la grava con la misma escala de textura que las cintas de antes.
                        uv.Add(type == 0 ? new Vector2(points[i].x / 10f, points[i].z / 10f)
                                         : new Vector2(points[i].x / TrackBuilder.DirtWidth, points[i].z / 4f));
                    }
                    tri.Add(k);
                }
                var mesh = new Mesh { name = $"Ground_{(type == 0 ? "Grass" : "Gravel")}_{cx}_{cz}", indexFormat = IndexFormat.UInt32 };
                mesh.SetVertices(v);
                mesh.SetNormals(norm);
                mesh.SetUVs(0, uv);
                mesh.SetTriangles(tri, 0);
                mesh.RecalculateBounds();
                var go = new GameObject(mesh.name);
                go.transform.SetParent(parents[type], false);
                go.isStatic = true;
                go.AddComponent<MeshFilter>().sharedMesh = mesh;
                var renderer = go.AddComponent<MeshRenderer>();
                renderer.sharedMaterial = type == 0 ? grass : gravel;
                renderer.shadowCastingMode = ShadowCastingMode.Off;
                go.AddComponent<MeshCollider>().sharedMesh = mesh;
                go.AddComponent<Surface>().Type = type == 0 ? SurfaceType.Grass : SurfaceType.Dirt;
                meshes.Add(mesh);
            }
            return meshes;
        }
    }
}
