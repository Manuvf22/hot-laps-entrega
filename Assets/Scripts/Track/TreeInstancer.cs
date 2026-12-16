using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace HotLaps.Track
{
    /// <summary>
    /// Árboles decorativos dibujados con instancing, sin GameObjects ni colliders. Se agrupan en zonas de 100 m:
    /// cerca de la cámara usan el LOD0 con sombra, lejos el LOD1 sin sombra, y más allá de MaxDistance no se dibujan.
    /// La malla tiene dos submallas: 0 = tronco, 1 = copa. Fase 9h: solo se dibujan las zonas que entran en el campo
    /// de visión de la cámara (con un margen para las sombras cercanas) y lejos de TrunkDistance se omiten los troncos,
    /// que a esa distancia quedan tapados por la copa.
    /// </summary>
    [ExecuteAlways]
    public sealed class TreeInstancer : MonoBehaviour
    {
        public Mesh Lod0, Lod1;
        public Material Trunk, Crown, CrownAlt;
        public Mesh Billboard;              // láminas cruzadas para los árboles lejanos
        public Material BillboardMaterial;
        public float BillboardDistance = 450f;   // m
        public static float DistanceScale = 1f;  // según la calidad gráfica
        public float Lod0Distance = 90f;    // m (Fase 9h: era 160; el LOD0 con sombra es lo que más cuesta)
        public float MaxDistance = 2500f;   // m
        public bool Lod0Shadows = true;
        public float TrunkDistance = 300f;   // m
        [HideInInspector] public Vector4[] Trees = new Vector4[0];   // x, y, z (m) y escala (radio de copa, m)

        private const float ChunkSize = 100f;   // m
        private const int Batch = 1023;

        private struct Chunk
        {
            public Vector3 Center;
            public float Radius;
            public Matrix4x4[] A, B;   // dos variantes de color de copa
        }

        private readonly List<Chunk> chunks = new List<Chunk>();
        private readonly List<Matrix4x4> nearA = new List<Matrix4x4>(), nearB = new List<Matrix4x4>();
        private readonly List<Matrix4x4> farA = new List<Matrix4x4>(), farB = new List<Matrix4x4>();
        private readonly List<Matrix4x4> crownA = new List<Matrix4x4>(), crownB = new List<Matrix4x4>();
        private readonly List<Matrix4x4> flat = new List<Matrix4x4>();
        private readonly Plane[] planes = new Plane[6];
        private int builtFor = -1;

        public int Count => Trees != null ? Trees.Length : 0;

        private void Rebuild()
        {
            chunks.Clear();
            var groups = new Dictionary<Vector2Int, (List<Matrix4x4> a, List<Matrix4x4> b, Vector3 min, Vector3 max)>();
            for (int i = 0; i < Count; i++)
            {
                Vector4 t = Trees[i];
                var p = new Vector3(t.x, t.y, t.z);
                var key = new Vector2Int(Mathf.FloorToInt(p.x / ChunkSize), Mathf.FloorToInt(p.z / ChunkSize));
                if (!groups.TryGetValue(key, out var g)) g = (new List<Matrix4x4>(), new List<Matrix4x4>(), p, p);
                // Giro de cada árbol con el ángulo áureo (137,5°): no se repite la orientación entre vecinos.
                Matrix4x4 m = Matrix4x4.TRS(p, Quaternion.Euler(0f, i * 137.508f, 0f), Vector3.one * t.w);
                (i % 2 == 0 ? g.a : g.b).Add(m);
                g.min = Vector3.Min(g.min, p);
                g.max = Vector3.Max(g.max, p);
                groups[key] = g;
            }
            foreach (var g in groups.Values)
                chunks.Add(new Chunk
                {
                    Center = (g.min + g.max) * 0.5f,
                    Radius = (g.max - g.min).magnitude * 0.5f + 10f,
                    A = g.a.ToArray(),
                    B = g.b.ToArray()
                });
            builtFor = Count;
        }

        private void Update()
        {
            if (builtFor != Count) Rebuild();
            if (Lod0 == null || Lod1 == null || Trunk == null || Crown == null) return;
            nearA.Clear(); nearB.Clear(); farA.Clear(); farB.Clear(); crownA.Clear(); crownB.Clear(); flat.Clear();
            Camera cam = Camera.main;
            bool hasEye = Application.isPlaying && cam != null;
            Vector3 eye = hasEye ? cam.transform.position : Vector3.zero;
            if (hasEye) GeometryUtility.CalculateFrustumPlanes(cam, planes);
            foreach (Chunk c in chunks)
            {
                float d = hasEye ? Mathf.Max(0f, Vector3.Distance(eye, c.Center) - c.Radius) : float.MaxValue;
                if (hasEye && d > MaxDistance * DistanceScale) continue;
                bool near = d < Lod0Distance * DistanceScale;
                // Fuera del campo de visión no se dibuja; las zonas cercanas quedan siempre (su sombra puede verse).
                if (hasEye && !near && !GeometryUtility.TestPlanesAABB(planes, new Bounds(c.Center, Vector3.one * (2f * c.Radius + 30f))))
                    continue;
                if (near) { nearA.AddRange(c.A); nearB.AddRange(c.B); }
                else if (hasEye && d > BillboardDistance * DistanceScale && Billboard != null && BillboardMaterial != null)
                { flat.AddRange(c.A); flat.AddRange(c.B); }
                else if (d < TrunkDistance || !hasEye) { farA.AddRange(c.A); farB.AddRange(c.B); }
                else { crownA.AddRange(c.A); crownB.AddRange(c.B); }
            }
            Draw(Lod0, nearA, nearB, Lod0Shadows);
            Draw(Lod1, farA, farB, false);
            Draw(Lod1, 1, Crown, crownA, false);
            Draw(Lod1, 1, CrownAlt != null ? CrownAlt : Crown, crownB, false);
            if (Billboard != null && BillboardMaterial != null) Draw(Billboard, 0, BillboardMaterial, flat, false);
        }

        private void Draw(Mesh mesh, List<Matrix4x4> a, List<Matrix4x4> b, bool shadows)
        {
            Draw(mesh, 0, Trunk, a, shadows);
            Draw(mesh, 0, Trunk, b, shadows);
            Draw(mesh, 1, Crown, a, shadows);
            Draw(mesh, 1, CrownAlt != null ? CrownAlt : Crown, b, shadows);
        }

        private void Draw(Mesh mesh, int submesh, Material material, List<Matrix4x4> list, bool shadows)
        {
            if (list.Count == 0) return;
            var rp = new RenderParams(material)
            {
                shadowCastingMode = shadows ? ShadowCastingMode.On : ShadowCastingMode.Off,
                receiveShadows = true,
                layer = gameObject.layer,
                worldBounds = new Bounds(Vector3.zero, Vector3.one * 20000f)
            };
            for (int s = 0; s < list.Count; s += Batch)
                Graphics.RenderMeshInstanced(rp, mesh, submesh, list, Mathf.Min(Batch, list.Count - s), s);
        }
    }
}
