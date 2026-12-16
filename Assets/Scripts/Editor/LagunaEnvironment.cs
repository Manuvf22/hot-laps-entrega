using System;
using System.Collections.Generic;
using System.IO;
using HotLaps.Track;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace HotLaps.EditorTools
{
    /// <summary>
    /// Entorno de Laguna Seca desde TrackData/LagunaSeca/entorno.py: relieve real (USGS 3DEP) con la foto aérea NAIP
    /// encima, robles en las copas que se ven en la foto, muros y alambrados, neumáticos, puentes y edificios de OSM,
    /// y carteles con marcas (interruptor useRealBranding). Solo tienen collider el terreno cercano, los muros,
    /// las pilas de los puentes y los edificios junto a la pista.
    /// </summary>
    public static class LagunaEnvironment
    {
        private const string DataPath = "Assets/Track/LagunaSeca/Entorno/entorno.json";
        private const string NaipPath = "Assets/Art/LagunaSeca/naip_local.jpg";
        private const string ArtFolder = "Assets/Art/LagunaSeca";
        private const string BrandingFolder = "Assets/Art/Branding";

        private const float TreeClearance = 30f;  // m mínimos de un árbol a la línea central

        [Serializable]
        private class Way
        {
            public long id;
            public bool closed;
            public string kind, name;
            public float height;
            public float[] xz;
        }

        [Serializable]
        private class Data
        {
            public float cell, x0, z0;
            public int nx, nz;
            public float[] heights;
            public float texX0, texZ0, texX1, texZ1;
            public float[] treeX, treeZ, treeRadius;
            public int bigOak;
            public Way[] walls, bridges, buildings;
        }

        private static Data data;
        private static GroundMesh ground;
        private static TrackPath path;
        private static Dictionary<Vector2Int, List<int>> buckets;
        private const float BucketSize = 50f;

        public static Material GroundMaterial() => TrackSurfaces.LagunaGround("LagunaGround", Photo(), PhotoRect(), false);

        public static Material VergeMaterial() => TrackSurfaces.LagunaGround("LagunaVerge", Photo(), PhotoRect(), true);

        /// <summary>Suelo lejano, fuera de la foto aérea: pasto seco.</summary>
        public static Material FarMaterial() => TrackSurfaces.LagunaGround("LagunaFarGround", null, new Vector4(0f, 0f, 1f, 1f), false);

        /// <summary>La foto cubre [texX0, texX1] × [texZ0, texZ1] del mundo (m).</summary>
        private static Vector4 PhotoRect()
        {
            Data d = Load();
            return new Vector4(d.texX0, d.texZ0, d.texX1 - d.texX0, d.texZ1 - d.texZ0);
        }

        private static Texture2D Photo()
        {
            var tex = AssetDatabase.LoadAssetAtPath<Texture2D>(NaipPath);
            if (AssetImporter.GetAtPath(NaipPath) is TextureImporter imp &&
                (imp.wrapMode != TextureWrapMode.Clamp || imp.anisoLevel != 8 || imp.maxTextureSize != 2048))
            {
                imp.wrapMode = TextureWrapMode.Clamp;
                imp.anisoLevel = 8;
                imp.maxTextureSize = 2048;
                imp.SaveAndReimport();
                tex = AssetDatabase.LoadAssetAtPath<Texture2D>(NaipPath);
            }
            return tex;
        }

        public static Material Concrete() => TrackSurfaces.Lit("LagunaConcrete", "Concrete", new Color(1.05f, 1.04f, 1.0f), Vector2.one, 0.12f);

        public static float LowestGround()
        {
            Data d = Load();
            float min = float.MaxValue;
            foreach (float v in d.heights) min = Mathf.Min(min, v);
            return min - 2f;
        }

        /// <summary>Piso del circuito: sigue la pista y lejos de ella pasa al relieve del USGS.</summary>
        public static GroundMesh CreateGround(TrackDefinition def, TrackPath trackPath)
        {
            data = null;
            data = Load();
            var domain = new Rect(data.x0, data.z0, (data.nx - 1) * data.cell, (data.nz - 1) * data.cell);
            return ground = new GroundMesh(def, trackPath, domain, Dem, LowestGround());
        }

        /// <summary>Arma todo bajo un objeto "Environment" y devuelve las mallas para guardarlas como assets.</summary>
        public static List<Mesh> Build(TrackDefinition def, TrackPath trackPath)
        {
            data = Load();
            path = trackPath;
            brands = new MeshKit();
            frames = new MeshKit();
            BuildBuckets();
            UnityEngine.Physics.SyncTransforms();
            var meshes = new List<Mesh>();
            var root = new GameObject("Environment").transform;
            meshes.AddRange(Trees(root));
            meshes.AddRange(Walls(root, def));
            meshes.AddRange(Bridges(root));
            meshes.AddRange(Buildings(root));
            meshes.Add(EdgeLines(root, def));
            meshes.AddRange(Brands(root, def));
            meshes.Add(FarHills(root));
            return meshes;
        }

        /// <summary>
        /// Anillo de lomas lejanas (de 1,6 a 2,45 km del centro del circuito): tapa la franja del horizonte del cielo HDRI,
        /// que muestra árboles de un parque y no las lomas secas de Laguna Seca. La altura de cada cresta sale de una
        /// suma de senos (determinista); el color ya trae la bruma de la distancia porque con sol no hay niebla.
        /// </summary>
        private static Mesh FarHills(Transform root)
        {
            Vector3 c = Vector3.zero;
            for (int i = 0; i < path.Count; i++) c += path.Point(i);
            c /= path.Count;
            float low = LowestGround();
            const int seg = 160;
            float[] radii = { 1600f, 2100f, 2450f };
            float[] frac = { 0f, 0.55f, 1f };
            var k = new MeshKit();
            for (int j = 0; j <= seg; j++)
            {
                float a = j * Mathf.PI * 2f / seg;
                // Cresta de 70 a 290 m sobre el piso del valle: tres ondas de distinta frecuencia.
                float peak = 180f + 70f * Mathf.Sin(3f * a + 0.7f) + 35f * Mathf.Sin(7f * a + 2.1f) + 15f * Mathf.Sin(17f * a + 4.0f);
                for (int q = 0; q < radii.Length; q++)
                {
                    var p = new Vector3(c.x + Mathf.Cos(a) * radii[q], low + peak * frac[q] * frac[q] * (3f - 2f * frac[q]), c.z + Mathf.Sin(a) * radii[q]);
                    k.V.Add(p);
                    k.UV.Add(new Vector2(j / 8f, frac[q]));
                }
            }
            int rows = radii.Length;
            for (int j = 0; j < seg; j++)
            for (int q = 0; q < rows - 1; q++)
            {
                int a0 = j * rows + q, a1 = a0 + 1, b0 = a0 + rows, b1 = b0 + 1;
                // Cara hacia el centro (y hacia arriba): se ve desde el circuito.
                k.T.Add(a0); k.T.Add(b1); k.T.Add(a1);
                k.T.Add(a0); k.T.Add(b0); k.T.Add(b1);
            }
            Material m = Lit("LagunaFarHills", Color.white, 0f);
            m.SetTexture("_BaseMap", FarHillsTexture());
            EditorUtility.SetDirty(m);
            Mesh mesh = Emit(root, k, "LagunaFarHills", m, shadows: false);
            return mesh;
        }

        /// <summary>
        /// Fachada en gris claro (el color lo pone el material): ventanas oscuras con parantes en cada piso, o filas de
        /// asientos para las tribunas.
        /// </summary>
        private static Texture2D FacadeTexture(bool stand)
        {
            string texPath = ArtFolder + (stand ? "/FacadeStand.asset" : "/FacadeWindows.asset");
            var tex = AssetDatabase.LoadAssetAtPath<Texture2D>(texPath);
            if (tex != null) return tex;
            const int size = 128;
            tex = new Texture2D(size, size, TextureFormat.RGBA32, true) { name = Path.GetFileNameWithoutExtension(texPath) };
            var px = new Color[size * size];
            var wall = new Color(0.95f, 0.95f, 0.95f);
            var glass = new Color(0.20f, 0.25f, 0.30f);
            var seat = new Color(0.45f, 0.55f, 0.80f);
            var step = new Color(0.70f, 0.70f, 0.70f);
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                float u = (float)x / size, v = (float)y / size;
                Color c;
                if (stand) c = v > 0.35f && v < 0.85f && (x % 16) > 1 ? seat : step;
                else
                {
                    // Piso de 3,2 m: vidrio de 0,9 a 2,6 m (v 0,28 a 0,81) y parante de 0,15 m cada 2 m.
                    bool band = v > 0.28f && v < 0.81f;
                    bool mullion = (u * 4f) % 2f < 0.075f;
                    c = band && !mullion ? glass : wall;
                }
                px[y * size + x] = c;
            }
            tex.SetPixels(px);
            tex.Apply();
            tex.wrapMode = TextureWrapMode.Repeat;
            tex.filterMode = FilterMode.Trilinear;
            tex.anisoLevel = 4;
            AssetDatabase.CreateAsset(tex, texPath);
            return tex;
        }

        public static readonly Color SkyHorizon = new Color(0.74f, 0.81f, 0.89f);

        /// <summary>Manchas dorado y oliva, mezcladas un 28 % con el celeste de la bruma.</summary>
        private static Texture2D FarHillsTexture()
        {
            string texPath = ArtFolder + "/FarHills.asset";
            var tex = AssetDatabase.LoadAssetAtPath<Texture2D>(texPath);
            if (tex != null) return tex;
            const int w = 256, h = 64;
            tex = new Texture2D(w, h, TextureFormat.RGBA32, true) { name = "FarHills" };
            var px = new Color[w * h];
            var gold = new Color(0.56f, 0.47f, 0.31f);
            var olive = new Color(0.25f, 0.28f, 0.18f);
            var haze = new Color(0.60f, 0.66f, 0.74f);
            for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                float n = CircuitDecoration.Tileable((float)x / w, (float)y / h, 6f);
                Color col = Color.Lerp(gold, olive, Mathf.SmoothStep(0.45f, 0.75f, n));
                px[y * w + x] = Color.Lerp(col, haze, 0.28f);
            }
            tex.SetPixels(px);
            tex.Apply();
            tex.wrapMode = TextureWrapMode.Repeat;
            AssetDatabase.CreateAsset(tex, texPath);
            return tex;
        }

        // ---------------------------------------------------------------- datos

        private static Data Load()
        {
            if (data != null) return data;
            return data = JsonUtility.FromJson<Data>(File.ReadAllText(DataPath));
        }

        private static void BuildBuckets()
        {
            buckets = new Dictionary<Vector2Int, List<int>>();
            for (int i = 0; i < path.Count; i += 2)
            {
                Vector3 p = path.Point(i);
                var key = new Vector2Int(Mathf.FloorToInt(p.x / BucketSize), Mathf.FloorToInt(p.z / BucketSize));
                if (!buckets.TryGetValue(key, out var list)) buckets[key] = list = new List<int>();
                list.Add(i);
            }
        }

        /// <summary>Distancia en planta (m) al punto más cercano de la línea central y su índice; ∞ si está a más de maxR.</summary>
        private static float Nearest(float x, float z, float maxR, out int index)
        {
            index = -1;
            float best = maxR * maxR;
            int r = Mathf.CeilToInt(maxR / BucketSize);
            int cx = Mathf.FloorToInt(x / BucketSize), cz = Mathf.FloorToInt(z / BucketSize);
            for (int bz = cz - r; bz <= cz + r; bz++)
            for (int bx = cx - r; bx <= cx + r; bx++)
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

        /// <summary>Altura del relieve del USGS (m) por interpolación bilineal de la grilla.</summary>
        private static float Dem(float x, float z)
        {
            float fx = Mathf.Clamp((x - data.x0) / data.cell, 0f, data.nx - 1.001f);
            float fz = Mathf.Clamp((z - data.z0) / data.cell, 0f, data.nz - 1.001f);
            int ix = (int)fx, iz = (int)fz;
            float u = fx - ix, v = fz - iz;
            int row = iz * data.nx + ix;
            return Mathf.Lerp(Mathf.Lerp(data.heights[row], data.heights[row + 1], u),
                Mathf.Lerp(data.heights[row + data.nx], data.heights[row + data.nx + 1], u), v);
        }

        /// <summary>Altura del piso final (m).</summary>
        private static float Ground(float x, float z) => ground.Height(x, z);

        private static int SideOf(Vector3 p, int i) => Vector3.Dot(p - path.Point(i), path.Right(i)) >= 0f ? 1 : -1;

        // ---------------------------------------------------------------- robles

        private static List<Mesh> Trees(Transform root)
        {
            var list = new List<Vector4>();
            for (int k = 0; k < data.treeX.Length; k++)
            {
                float x = data.treeX[k], z = data.treeZ[k], r = data.treeRadius[k];
                bool big = k == data.bigOak;
                if (Nearest(x, z, TreeClearance, out _) < (big ? 16f : TreeClearance)) continue;
                if (big) r *= 1.4f;
                list.Add(new Vector4(x, Ground(x, z) - 0.2f, z, r));
            }
            Mesh lod0 = Oak("OakLod0", 9, 8, 5, 7);
            Mesh lod1 = Oak("OakLod1", 3, 6, 4, 4);
            Mesh billboard = Billboard("OakBillboard");
            var go = new GameObject("Oaks");
            go.transform.SetParent(root, false);
            var inst = go.AddComponent<TreeInstancer>();
            inst.Lod0 = lod0;
            inst.Lod1 = lod1;
            inst.Trunk = Instanced(Lit("OakTrunk", new Color(0.33f, 0.30f, 0.26f), 0.05f));
            inst.Crown = Instanced(Lit("OakCrown", new Color(0.22f, 0.27f, 0.14f), 0.02f));
            inst.CrownAlt = Instanced(Lit("OakCrownAlt", new Color(0.27f, 0.31f, 0.17f), 0.02f));
            inst.Billboard = billboard;
            inst.BillboardMaterial = BillboardMaterial();
            inst.Trees = list.ToArray();
            Debug.Log($"Laguna Seca: {list.Count} robles");
            return new List<Mesh> { lod0, lod1, billboard };
        }

        internal static Material Instanced(Material m)
        {
            m.enableInstancing = true;
            EditorUtility.SetDirty(m);
            return m;
        }

        /// <summary>
        /// Roble de escala 1 (copa de ~1 m de radio, más ancha que alta, como los robles de California): tronco visible
        /// con ramas (submalla 0) y copa despareja de 'blobs' masas de hojas (submalla 1). La instancia escala por el radio.
        /// </summary>
        private static Mesh Oak(string name, int blobs, int segments, int rings, int trunkSides)
        {
            var trunk = new MeshKit();
            trunk.Cylinder(Vector3.zero, 0.11f, 0.35f, trunkSides);
            trunk.Cylinder(Vector3.up * 0.33f, 0.075f, 0.55f, trunkSides);
            var crown = new MeshKit();
            var rng = new System.Random(3);
            float Rand(float min, float max) => min + (max - min) * (float)rng.NextDouble();
            for (int b = 0; b < blobs; b++)
            {
                Vector3 c;
                float r;
                if (b == 0) { c = new Vector3(0.05f, 1.28f, -0.04f); r = blobs <= 3 ? 0.72f : 0.55f; }
                else
                {
                    // Masas alrededor del centro, a distinta distancia y altura: la silueta queda irregular
                    float a = b * 2.39996f + Rand(-0.3f, 0.3f);   // ángulo áureo (rad)
                    float out_ = Rand(0.35f, 0.72f);
                    c = new Vector3(Mathf.Cos(a) * out_, Rand(0.92f, 1.32f), Mathf.Sin(a) * out_);
                    r = blobs <= 3 ? Rand(0.55f, 0.65f) : Rand(0.27f, 0.45f);
                    if (blobs > 3 && b <= 4)
                        trunk.Beam(new Vector3(0f, 0.55f, 0f), Vector3.Lerp(new Vector3(0f, 0.55f, 0f), c, 0.9f), 0.07f, 0.07f);
                }
                Blob(crown, c, r, segments, rings, rng);
            }
            var mesh = new Mesh { name = name };
            var v = new List<Vector3>(trunk.V);
            v.AddRange(crown.V);
            mesh.SetVertices(v);
            mesh.subMeshCount = 2;
            mesh.SetTriangles(trunk.T, 0);
            var ct = new List<int>();
            foreach (int i in crown.T) ct.Add(i + trunk.Count);
            mesh.SetTriangles(ct, 1);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }

        /// <summary>Roble de lejos: dos láminas cruzadas de 2,4 × 1,9 (unidades de radio de copa) con la silueta pintada.</summary>
        private static Mesh Billboard(string name)
        {
            var v = new List<Vector3>();
            var uv = new List<Vector2>();
            var n = new List<Vector3>();
            var t = new List<int>();
            foreach (Vector3 side in new[] { Vector3.right, Vector3.forward })
            {
                int k = v.Count;
                v.Add(-side * 1.2f); v.Add(side * 1.2f); v.Add(-side * 1.2f + Vector3.up * 1.9f); v.Add(side * 1.2f + Vector3.up * 1.9f);
                uv.Add(new Vector2(0f, 0f)); uv.Add(new Vector2(1f, 0f)); uv.Add(new Vector2(0f, 1f)); uv.Add(new Vector2(1f, 1f));
                for (int q = 0; q < 4; q++) n.Add(Vector3.up);   // luz pareja desde los dos lados
                t.Add(k); t.Add(k + 2); t.Add(k + 3); t.Add(k); t.Add(k + 3); t.Add(k + 1);
            }
            var mesh = new Mesh { name = name };
            mesh.SetVertices(v);
            mesh.SetUVs(0, uv);
            mesh.SetNormals(n);
            mesh.SetTriangles(t, 0);
            mesh.RecalculateBounds();
            return mesh;
        }

        /// <summary>Silueta del roble pintada por código (transparente alrededor), recortada por alfa.</summary>
        private static Material BillboardMaterial()
        {
            const string texPath = "Assets/Art/Textures/OakBillboard.asset";
            var tex = AssetDatabase.LoadAssetAtPath<Texture2D>(texPath);
            if (tex == null)
            {
                tex = new Texture2D(128, 128, TextureFormat.RGBA32, true) { name = "OakBillboard", wrapMode = TextureWrapMode.Clamp };
                AssetDatabase.CreateAsset(tex, texPath);
            }
            var rng = new System.Random(5);
            // Centro (x, y) y radio de cada masa de hojas, en las unidades de la malla
            float[,] blobs = { { 0f, 1.3f, 0.55f }, { -0.55f, 1.1f, 0.42f }, { 0.58f, 1.16f, 0.4f }, { -0.25f, 1.46f, 0.36f },
                               { 0.3f, 1.47f, 0.38f }, { -0.85f, 1.04f, 0.27f }, { 0.86f, 1.02f, 0.28f }, { 0.05f, 0.98f, 0.4f } };
            var pixels = new Color32[128 * 128];
            var leaf = new Color(0.23f, 0.28f, 0.15f);
            for (int y = 0; y < 128; y++)
            for (int x = 0; x < 128; x++)
            {
                float wx = (x + 0.5f) / 128f * 2.4f - 1.2f, wy = (y + 0.5f) / 128f * 1.9f;
                float noise = Mathf.PerlinNoise(wx * 9f + 7f, wy * 9f + 3f);
                Color c = new Color(leaf.r, leaf.g, leaf.b, 0f);
                if (Mathf.Abs(wx) < 0.09f - wy * 0.02f && wy < 1.0f) c = new Color(0.30f, 0.27f, 0.22f, 1f);
                for (int b = 0; b < blobs.GetLength(0); b++)
                {
                    float dx = wx - blobs[b, 0], dy = (wy - blobs[b, 1]) / 0.75f;
                    if (Mathf.Sqrt(dx * dx + dy * dy) > blobs[b, 2] * (0.75f + 0.5f * noise)) continue;
                    float shade = 0.75f + 0.5f * Mathf.PerlinNoise(wx * 5f, wy * 5f) + 0.25f * (wy - 1.2f) + 0.1f * (float)rng.NextDouble();
                    c = new Color(leaf.r * shade, leaf.g * shade, leaf.b * shade, 1f);
                }
                pixels[y * 128 + x] = c;
            }
            tex.SetPixels32(pixels);
            tex.Apply(true);
            EditorUtility.SetDirty(tex);

            Material m = Lit("OakBillboard", Color.white, 0.02f);
            m.SetTexture("_BaseMap", tex);
            m.SetFloat("_AlphaClip", 1f);
            m.SetFloat("_Cutoff", 0.5f);
            m.SetFloat("_Cull", 0f);
            m.EnableKeyword("_ALPHATEST_ON");
            m.renderQueue = (int)UnityEngine.Rendering.RenderQueue.AlphaTest;
            return Instanced(m);
        }

        /// <summary>Esfera de latitud y longitud aplastada (alto 0,7 del ancho) con el radio de cada vértice ±24 %.</summary>
        internal static void Blob(MeshKit k, Vector3 c, float r, int seg, int rings, System.Random rng)
        {
            int k0 = k.Count;
            for (int i = 0; i <= rings; i++)
            {
                float lat = Mathf.PI * i / rings;
                for (int j = 0; j < seg; j++)
                {
                    float lon = Mathf.PI * 2f * j / seg;
                    float jitter = (i == 0 || i == rings) ? 1f : 0.76f + 0.48f * (float)rng.NextDouble();
                    var dir = new Vector3(Mathf.Sin(lat) * Mathf.Cos(lon), Mathf.Cos(lat) * 0.7f, Mathf.Sin(lat) * Mathf.Sin(lon));
                    k.V.Add(c + dir * r * jitter);
                    k.UV.Add(Vector2.zero);
                }
            }
            for (int i = 0; i < rings; i++)
            for (int j = 0; j < seg; j++)
            {
                int a = k0 + i * seg + j, b = k0 + i * seg + (j + 1) % seg;
                int c2 = a + seg, d = b + seg;
                k.T.Add(a); k.T.Add(b); k.T.Add(d);
                k.T.Add(a); k.T.Add(d); k.T.Add(c2);
            }
        }

        // ---------------------------------------------------------------- muros, alambrados y neumáticos

        private static List<Mesh> Walls(Transform root, TrackDefinition def)
        {
            var wall = new MeshKit();
            var fence = new MeshKit();
            var posts = new MeshKit();
            var tires = new MeshKit();
            const float piece = 3f;
            foreach (Way w in data.walls)
            {
                var pts = Points(w.xz);
                if (w.closed && pts.Count > 2) pts.Add(pts[0]);
                for (int s = 0; s + 1 < pts.Count; s++)
                {
                    Vector2 a = pts[s], b = pts[s + 1];
                    int steps = Mathf.Max(1, Mathf.CeilToInt((b - a).magnitude / piece));
                    for (int q = 0; q < steps; q++)
                    {
                        Vector2 p0 = Vector2.Lerp(a, b, q / (float)steps), p1 = Vector2.Lerp(a, b, (q + 1f) / steps);
                        float d0 = Nearest(p0.x, p0.y, 60f, out int i0), d1 = Nearest(p1.x, p1.y, 60f, out int i1);
                        // Un muro de OSM a menos de 10 m del centro pisaría la pista o el piano: ese tramo no va.
                        if (d0 < 10f || d1 < 10f) continue;
                        float g0 = Ground(p0.x, p0.y), g1 = Ground(p1.x, p1.y);
                        float y0 = Mathf.Min(g0, g1), y1 = Mathf.Max(g0, g1);
                        if (i0 >= 0) { y0 = Mathf.Min(y0, path.Point(i0).y); y1 = Mathf.Max(y1, path.Point(i0).y); }
                        float bottom = y0 - 0.6f, top = y1 + 1.1f;
                        var A = new Vector3(p0.x, 0f, p0.y);
                        var B = new Vector3(p1.x, 0f, p1.y);
                        Vector3 f = (B - A).normalized;
                        Vector3 r = Vector3.Cross(Vector3.up, f);
                        Vector3 mid = (A + B) * 0.5f + Vector3.up * (bottom + top) * 0.5f;
                        wall.Box(mid, new Vector3(0.15f, (top - bottom) * 0.5f, (B - A).magnitude * 0.5f), r, Vector3.up, f);
                        if (Mathf.Min(d0, d1) < 45f) Fence(fence, posts, A + Vector3.up * top, B + Vector3.up * top);
                    }
                }
            }

            // Alambrado sobre la barrera de la recta principal (de la salida del T11 al T1).
            float L = path.Length;
            for (int side = -1; side <= 1; side += 2)
            for (float s = 0f; s < L; s += piece)
            {
                if (s > 280f && s < 3440f) continue;
                if (!BarrierAt(s, side) || !BarrierAt(s + piece, side)) continue;
                Vector3 a = BarrierTop(s, side), b = BarrierTop(s + piece, side);
                Fence(fence, posts, a, b);
            }

            // Neumáticos apilados (de a 4) contra la barrera detrás de cada trampa de tierra.
            foreach (TrackZone z in def.DirtZones)
            for (int side = -1; side <= 1; side += 2)
            {
                if ((side < 0 && !z.Left) || (side > 0 && !z.Right)) continue;
                for (float s = z.Start - 20f; s < z.End + 20f; s += 0.62f)
                {
                    if (!BarrierAt(s, side)) continue;
                    float ws = path.WrapDistance(s);
                    Vector3 c = path.PositionAt(ws);
                    Vector3 right = Vector3.Cross(Vector3.up, path.ForwardAt(ws)).normalized;
                    Vector3 p = c + right * side * (TrackBuilder.BarrierOffset - 0.32f)
                                + Vector3.up * path.LateralHeightAt(ws, side * TrackBuilder.BarrierOffset);
                    tires.Cylinder(p + Vector3.down * 0.05f, 0.3f, 0.85f, 8);
                }
            }

            var meshes = new List<Mesh>();
            var parent = new GameObject("Walls").transform;
            parent.SetParent(root, false);
            meshes.Add(Emit(parent, wall, "LagunaWalls", Concrete(), collider: true));
            meshes.Add(Emit(parent, fence, "LagunaFence", FenceMaterial(), shadows: false));
            meshes.Add(Emit(parent, posts, "LagunaFencePosts", Lit("FenceSteel", new Color(0.55f, 0.57f, 0.58f), 0.4f), shadows: false));
            meshes.Add(Emit(parent, tires, "LagunaTires", TrackSurfaces.Lit("Tires", "Rubber", new Color(0.55f, 0.55f, 0.55f), new Vector2(2f, 2f), 0.2f)));
            return meshes;
        }

        /// <summary>Alambrado de 2,4 m entre a y b (base), con poste en a. UV: la textura mide 0,5 m.</summary>
        private static void Fence(MeshKit fence, MeshKit posts, Vector3 a, Vector3 b)
        {
            const float h = 2.4f;
            float len = (b - a).magnitude;
            fence.Quad(a, a + Vector3.up * h, b + Vector3.up * h, b, new Vector2(0, 0), new Vector2(0, h / 0.5f),
                new Vector2(len / 0.5f, h / 0.5f), new Vector2(len / 0.5f, 0), twoSided: true);
            posts.Cylinder(a, 0.04f, h, 4);
        }

        /// <summary>¿Hay barrera del circuito a la distancia s, de ese lado? Se pregunta con un rayo desde el centro.</summary>
        private static bool BarrierAt(float s, int side)
        {
            s = path.WrapDistance(s);
            Vector3 c = path.PositionAt(s) + Vector3.up * 0.5f;
            Vector3 right = Vector3.Cross(Vector3.up, path.ForwardAt(s)).normalized;
            return UnityEngine.Physics.Raycast(c, right * side, out RaycastHit hit, TrackBuilder.BarrierOffset + 0.6f)
                   && hit.distance > TrackBuilder.BarrierOffset - 0.6f && hit.collider.name.StartsWith("Barrier");
        }

        private static Vector3 BarrierTop(float s, int side)
        {
            s = path.WrapDistance(s);
            Vector3 right = Vector3.Cross(Vector3.up, path.ForwardAt(s)).normalized;
            return path.PositionAt(s) + right * side * TrackBuilder.BarrierOffset
                   + Vector3.up * (TrackBuilder.BarrierHeight + path.LateralHeightAt(s, side * TrackBuilder.BarrierOffset));
        }

        // ---------------------------------------------------------------- puentes

        private static List<Mesh> Bridges(Transform root)
        {
            var deck = new MeshKit();
            var red = new MeshKit();
            var white = new MeshKit();
            var pillars = new MeshKit();
            float cork = 2724f;
            int idx = 0;
            foreach (Way w in data.bridges)
            {
                var pts = Points(w.xz);
                var A = new Vector3(pts[0].x, 0f, pts[0].y);
                var B = new Vector3(pts[pts.Count - 1].x, 0f, pts[pts.Count - 1].y);
                Vector3 dir = (B - A).normalized;
                // Se alarga hasta que las dos puntas queden a 14 m o más de la línea central (las pilas van afuera).
                for (int e = 0; e < 40 && Nearest(A.x, A.z, 14f, out _) < 14f; e++) A -= dir;
                for (int e = 0; e < 40 && Nearest(B.x, B.z, 14f, out _) < 14f; e++) B += dir;
                // Altura: 6 m libres sobre el punto más alto de la pista debajo.
                float top = float.MinValue;
                int cross = -1;
                float crossD = float.MaxValue;
                for (float t = 0f; t <= 1f; t += 0.02f)
                {
                    Vector3 p = Vector3.Lerp(A, B, t);
                    float d = Nearest(p.x, p.z, 20f, out int i);
                    if (i < 0) continue;
                    top = Mathf.Max(top, path.Point(i).y);
                    if (d < crossD) { crossD = d; cross = i; }
                }
                if (cross < 0) continue;
                bool road = w.kind != "footway";
                float width = road ? 8f : 3f;
                float deckY = top + 6f;
                Vector3 r = Vector3.Cross(Vector3.up, dir);
                float len = (B - A).magnitude;
                Vector3 mid = (A + B) * 0.5f;
                deck.Box(mid + Vector3.up * (deckY + 0.4f), new Vector3(width * 0.5f, 0.4f, len * 0.5f), r, Vector3.up, dir, bottom: true);
                foreach (Vector3 end in new[] { A, B })
                {
                    float g = Ground(end.x, end.z) - 1f;
                    float ps = road ? 0.7f : 0.45f;
                    pillars.Box(end + Vector3.up * (g + deckY) * 0.5f, new Vector3(ps, (deckY - g) * 0.5f, ps), r, Vector3.up, dir);
                }
                // Reticulado rojo (cordones) y blanco (montantes y diagonales) a los dos lados.
                for (int side = -1; side <= 1; side += 2)
                {
                    Vector3 o = r * side * (width * 0.5f - 0.1f);
                    Vector3 a0 = A + o + Vector3.up * (deckY + 0.8f), b0 = B + o + Vector3.up * (deckY + 0.8f);
                    const float th = 1.5f;
                    red.Beam(a0, b0, 0.18f, 0.22f);
                    red.Beam(a0 + Vector3.up * th, b0 + Vector3.up * th, 0.18f, 0.22f);
                    int bays = Mathf.Max(2, Mathf.RoundToInt(len / 2.5f));
                    for (int k = 0; k <= bays; k++)
                    {
                        Vector3 p = Vector3.Lerp(a0, b0, k / (float)bays);
                        white.Beam(p, p + Vector3.up * th, 0.1f, 0.1f);
                        if (k < bays)
                        {
                            Vector3 q = Vector3.Lerp(a0, b0, (k + 1f) / bays);
                            white.Beam(k % 2 == 0 ? p : p + Vector3.up * th, k % 2 == 0 ? q + Vector3.up * th : q, 0.08f, 0.08f);
                        }
                    }
                }
                // Cartel en las dos caras que miran a la pista: GoPro en el del Corkscrew, el resto alternado.
                float sCross = cross * path.Step;
                bool isCork = Mathf.Abs(path.DeltaDistance(sCross, cork)) < 60f;
                int tile = isCork ? BrandingAtlas.GoPro : idx % 2 == 0 ? BrandingAtlas.Mazda : BrandingAtlas.WeatherTech;
                Vector3 c = path.Point(cross);
                Vector3 onDeck = A + Vector3.Project(new Vector3(c.x, 0f, c.z) - A, dir);
                float bw = Mathf.Min(12f, len - 4f);
                for (int side = -1; side <= 1; side += 2)
                    BrandingAtlas.Board(brands, frames, onDeck + r * side * (width * 0.5f + 0.06f) + Vector3.up * (deckY - 0.2f),
                        r * side, bw, 1.3f, tile, 0f);
                idx++;
            }
            var parent = new GameObject("Bridges").transform;
            parent.SetParent(root, false);
            return new List<Mesh>
            {
                Emit(parent, deck, "LagunaBridgeDecks", Concrete()),
                Emit(parent, red, "LagunaBridgeRed", Lit("BridgeRed", new Color(0.72f, 0.07f, 0.06f), 0.3f)),
                Emit(parent, white, "LagunaBridgeWhite", Lit("BridgeWhite", new Color(0.92f, 0.92f, 0.9f), 0.3f)),
                Emit(parent, pillars, "LagunaBridgePillars", Concrete(), collider: true),
            };
        }

        // ---------------------------------------------------------------- edificios

        private static List<Mesh> Buildings(Transform root)
        {
            var kits = new Dictionary<string, MeshKit>();
            foreach (Way b in data.buildings)
            {
                var pts = Points(b.xz);
                if (pts.Count < 3) continue;
                float gMin = float.MaxValue, gMax = float.MinValue, dMin = float.MaxValue;
                Vector2 centroid = Vector2.zero;
                foreach (Vector2 p in pts)
                {
                    float g = Ground(p.x, p.y);
                    gMin = Mathf.Min(gMin, g);
                    gMax = Mathf.Max(gMax, g);
                    dMin = Mathf.Min(dMin, Nearest(p.x, p.y, 300f, out _));
                    centroid += p;
                }
                centroid /= pts.Count;
                if (dMin < 12f) continue;   // nada encima de la pista
                string kind = b.kind == "grandstand" ? "Grandstand" : b.kind == "garage" ? "Garage"
                    : b.kind == "terrace" ? "Tower" : "Building";
                bool near = dMin < 45f;
                string key = kind + (near ? "Near" : "");
                if (!kits.TryGetValue(key, out MeshKit k)) kits[key] = k = new MeshKit();
                float top = gMax + b.height;
                k.Prism(pts, gMin - 1f, top);

                // Marcas: WeatherTech sobre el edificio de boxes y Mazda en el frente de las tribunas, mirando a la pista.
                if (b.kind != "garage" && b.kind != "grandstand") continue;
                Nearest(centroid.x, centroid.y, 400f, out int i);
                Vector3 c = new Vector3(centroid.x, 0f, centroid.y);
                Vector3 toTrack = path.Point(i) - c;
                toTrack.y = 0f;
                toTrack.Normalize();
                float extent = 0f;
                foreach (Vector2 p in pts) extent = Mathf.Max(extent, Vector2.Dot(p - centroid, new Vector2(toTrack.x, toTrack.z)));
                Vector3 front = c + toTrack * (extent + 0.1f);
                if (b.kind == "garage")
                    BrandingAtlas.Board(brands, frames, front + Vector3.up * top, toTrack, 24f, 4f, BrandingAtlas.WeatherTech, 0.5f);
                else
                    BrandingAtlas.Board(brands, frames, front + Vector3.up * (top - 1.6f), toTrack, 12f, 1.5f, BrandingAtlas.Mazda, 0f);
            }
            var parent = new GameObject("Buildings").transform;
            parent.SetParent(root, false);
            var meshes = new List<Mesh>();
            foreach (var kv in kits)
            {
                bool near = kv.Key.EndsWith("Near");
                string kind = near ? kv.Key.Substring(0, kv.Key.Length - 4) : kv.Key;
                Color col = kind == "Grandstand" ? new Color(0.36f, 0.42f, 0.52f) : kind == "Building" ? new Color(0.80f, 0.75f, 0.64f)
                    : new Color(0.90f, 0.90f, 0.88f);
                Material m = Lit("Laguna" + kind, col, 0.15f);
                bool stand = kind == "Grandstand";
                m.SetTexture("_BaseMap", FacadeTexture(stand));
                // Ventanas: una baldosa = 4 m de ancho × 3,2 m (un piso); gradas: 1 m × 0,8 m (una fila de asientos).
                m.SetTextureScale("_BaseMap", stand ? new Vector2(1f, 1f / 0.8f) : new Vector2(1f / 4f, 1f / 3.2f));
                EditorUtility.SetDirty(m);
                meshes.Add(Emit(parent, kv.Value, "Laguna" + kv.Key, m, collider: near));
            }
            return meshes;
        }

        // ---------------------------------------------------------------- líneas y marcas

        /// <summary>Línea blanca de 12 cm a 20 cm de cada borde del asfalto, como en las fotos (sin collider).</summary>
        private static Mesh EdgeLines(Transform root, TrackDefinition def)
        {
            var k = new MeshKit();
            float half = def.Width * 0.5f;
            for (int i = 0; i < path.Count; i++)
            {
                int j = path.Wrap(i + 1);
                Vector3 up = Vector3.up * TrackBuilder.LineY;
                for (int side = -1; side <= 1; side += 2)
                {
                    float o0 = side * (half - 0.2f), o1 = side * (half - 0.32f);
                    Vector3 a0 = path.At(i, o0) + up, a1 = path.At(i, o1) + up;
                    Vector3 b0 = path.At(j, o0) + up, b1 = path.At(j, o1) + up;
                    if (side > 0) k.Quad(a1, b1, b0, a0);
                    else k.Quad(a0, b0, b1, a1);
                }
            }
            return Emit(root, k, "LagunaEdgeLines", TestSceneBuilder.GetMaterial("Line", Color.white), shadows: false);
        }

        private static MeshKit brands, frames;

        private static List<Mesh> Brands(Transform root, TrackDefinition def)
        {
            // Pancartas sobre la cara interna de la barrera: recta principal, T5-T6 y Rainey.
            int[] straightTiles = { BrandingAtlas.WeatherTech, BrandingAtlas.Mazda, BrandingAtlas.Yokohama, BrandingAtlas.Bosch };
            int[] hillTiles = { BrandingAtlas.Yokohama, BrandingAtlas.Yamaha };
            int n = 0;
            for (int side = -1; side <= 1; side += 2)
            for (float s = 0f; s < path.Length; s += 6f)
            {
                bool straight = s < 260f || s > 3450f;
                bool hill = s > 1760f && s < 2040f;
                bool rainey = s > 2740f && s < 2900f;
                if (!(straight || hill || rainey) || !BarrierAt(s, side) || !BarrierAt(s + 4f, side)) continue;
                float ws = path.WrapDistance(s + 2f);
                Vector3 right = Vector3.Cross(Vector3.up, path.ForwardAt(ws)).normalized;
                Vector3 p = path.PositionAt(ws) + right * side * (TrackBuilder.BarrierOffset - 0.03f)
                            + Vector3.up * (0.1f + path.LateralHeightAt(ws, side * TrackBuilder.BarrierOffset));
                int tile = straight ? straightTiles[n % straightTiles.Length] : hillTiles[n % hillTiles.Length];
                BrandingAtlas.Board(brands, frames, p, -right * side, 3.6f, 0.8f, tile, 0f, back: false);
                n++;
            }

            // Carteles grandes del lado de afuera, como en las fotos: R&T, Mazda y Yamaha subiendo al T6, Bosch,
            // Mazda y WeatherTech en la cima del Corkscrew.
            (float s, int tile)[] big =
            {
                (600f, BrandingAtlas.Mazda), (880f, BrandingAtlas.RoadTrack), (1600f, BrandingAtlas.Yamaha),
                (1955f, BrandingAtlas.RoadTrack), (1985f, BrandingAtlas.Mazda), (2015f, BrandingAtlas.Yamaha),
                (2530f, BrandingAtlas.Bosch), (2548f, BrandingAtlas.Mazda), (2566f, BrandingAtlas.WeatherTech),
                (2800f, BrandingAtlas.Yokohama), (3360f, BrandingAtlas.WeatherTech),
            };
            foreach (var (s, tile) in big) BigBoard(s, tile);

            var parent = new GameObject("Branding");
            parent.transform.SetParent(root, false);
            var sw = parent.AddComponent<BrandingSwitch>();
            sw.Real = BrandingAtlas.RealMaterial();
            sw.Neutral = BrandingAtlas.NeutralMaterial();
            var meshes = new List<Mesh>
            {
                Emit(parent.transform, brands, "LagunaBrandBoards", sw.Real, shadows: false),
                Emit(root, frames, "LagunaBoardFrames", Lit("BoardFrame", new Color(0.25f, 0.26f, 0.28f), 0.3f)),
            };
            brands = frames = null;
            sw.Apply();
            return meshes;
        }

        /// <summary>Cartel de 9 × 2,2 m sobre patas, del lado de afuera de la curva que viene, mirando a los autos.</summary>
        private static void BigBoard(float s, int tile)
        {
            s = path.WrapDistance(s);
            Vector3 f0 = path.ForwardAt(s), f1 = path.ForwardAt(path.WrapDistance(s + 30f));
            Vector3 right = Vector3.Cross(Vector3.up, f0).normalized;
            int outside = Vector3.Dot(f1, right) > 0f ? -1 : 1;   // curva a la derecha: afuera es la izquierda
            foreach (float off in new[] { 32f, 38f, 44f, 29f })
            {
                Vector3 p = path.PositionAt(s) + right * outside * off;
                if (Nearest(p.x, p.z, off + 5f, out int i) < off - 3f) continue;   // otro tramo más cerca: probar otro
                float g = Mathf.Max(Ground(p.x, p.z), path.PositionAt(s).y - 0.5f);
                Vector3 face = (-right * outside - f0 * 0.6f).normalized;
                BrandingAtlas.Board(brands, frames, new Vector3(p.x, g, p.z), face, 9f, 2.25f, tile, 1.6f);
                return;
            }
        }

        // ---------------------------------------------------------------- utilidades

        private static List<Vector2> Points(float[] xz)
        {
            var list = new List<Vector2>();
            for (int i = 0; i + 1 < xz.Length; i += 2) list.Add(new Vector2(xz[i], xz[i + 1]));
            return list;
        }

        private static Mesh Emit(Transform parent, MeshKit k, string name, Material material, bool collider = false, bool shadows = true)
        {
            Mesh mesh = k.ToMesh(name);
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var r = go.AddComponent<MeshRenderer>();
            r.sharedMaterial = material;
            r.shadowCastingMode = shadows ? ShadowCastingMode.On : ShadowCastingMode.Off;
            if (collider && k.Count > 0) go.AddComponent<MeshCollider>().sharedMesh = mesh;
            go.isStatic = true;
            return mesh;
        }

        internal static Material Lit(string name, Color color, float smoothness)
        {
            Material m = TestSceneBuilder.GetMaterial(name, color);
            m.SetFloat("_Smoothness", smoothness);
            EditorUtility.SetDirty(m);
            return m;
        }

        /// <summary>Alambrado: rombos de 6 cm (textura de 0,5 m) con recorte alfa, visible de los dos lados.</summary>
        private static Material FenceMaterial()
        {
            string texPath = ArtFolder + "/ChainLink.asset";
            var tex = AssetDatabase.LoadAssetAtPath<Texture2D>(texPath);
            if (tex == null)
            {
                const int size = 128;
                tex = new Texture2D(size, size, TextureFormat.RGBA32, true) { name = "ChainLink" };
                var px = new Color[size * size];
                const int cell = 16;   // 128 px = 0,5 m → rombos de 6,25 cm
                for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    int a = ((x + y) % cell + cell) % cell, b = ((x - y) % cell + cell) % cell;
                    bool wire = a < 2 || b < 2;
                    px[y * size + x] = wire ? new Color(0.62f, 0.64f, 0.65f, 1f) : new Color(0.62f, 0.64f, 0.65f, 0f);
                }
                tex.SetPixels(px);
                tex.Apply();
                AssetDatabase.CreateAsset(tex, texPath);
            }
            tex.wrapMode = TextureWrapMode.Repeat;
            tex.filterMode = FilterMode.Trilinear;
            Material m = Lit("ChainLink", Color.white, 0.3f);
            m.SetTexture("_BaseMap", tex);
            m.SetFloat("_AlphaClip", 1f);
            m.SetFloat("_Cutoff", 0.4f);
            m.EnableKeyword("_ALPHATEST_ON");
            m.SetFloat("_Cull", (float)CullMode.Off);
            m.renderQueue = (int)RenderQueue.AlphaTest;
            EditorUtility.SetDirty(m);
            return m;
        }

    }
}
