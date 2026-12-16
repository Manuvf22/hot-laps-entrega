using System.Collections.Generic;
using UnityEngine;

namespace HotLaps.Vehicle
{
    /// <summary>
    /// Detalles del MX-5 sin remodelar (E16): una sombra fina en las separaciones entre paneles, el fondo de las
    /// llantas oscurecido para que se lean los rayos y cuatro tuercas cromadas. Solo mallas y materiales.
    /// </summary>
    public sealed class CarDetails : MonoBehaviour
    {
        private const float GapReach = 0.012f;     // m: dos bordes de pintura más cerca que esto son una junta
        private const float GapWidth = 0.006f;     // m de sombra sobre cada panel
        private const float GapLift = 0.0007f;     // m por encima de la chapa
        private const float GapAlpha = 0.55f;
        private const float RimFace = 0.085f;      // m hacia afuera del centro de rueda: más adentro es fondo

        private readonly List<Object> created = new List<Object>();

        private void Start()
        {
            MeshFilter body = Find("Body");
            if (body == null || Find("PopUp_L") == null) return;   // solo el modelo 3D del MX-5

            var shade = new Material(Resources.Load<Material>("Decal"));
            created.Add(shade);
            foreach (string name in new[] { "Body", "PopUp_L", "PopUp_R" }) ShadeGaps(Find(name), shade);
            foreach (string name in new[] { "Wheel_FL", "Wheel_FR", "Wheel_RL", "Wheel_RR" }) DetailWheel(Find(name));
        }

        private MeshFilter Find(string name)
        {
            foreach (MeshFilter f in GetComponentsInChildren<MeshFilter>(true))
                if (f.name == name) return f;
            return null;
        }

        private static int SubmeshOf(MeshRenderer renderer, string material)
        {
            Material[] mats = renderer.sharedMaterials;
            for (int i = 0; i < mats.Length; i++)
                if (mats[i] != null && mats[i].name.Contains(material)) return i;
            return -1;
        }

        /// <summary>
        /// Junta entre paneles = borde libre de la pintura con otro borde libre a menos de GapReach. Sobre cada uno
        /// se pone una tira oscura hacia adentro del panel: la oclusión que se ve en una junta real.
        /// </summary>
        private void ShadeGaps(MeshFilter part, Material shade)
        {
            if (part == null || !part.sharedMesh.isReadable) return;
            int paint = SubmeshOf(part.GetComponent<MeshRenderer>(), "Paint");
            if (paint < 0 || paint >= part.sharedMesh.subMeshCount) return;

            Vector3[] vertices = part.sharedMesh.vertices, normals = part.sharedMesh.normals;
            int[] triangles = part.sharedMesh.GetTriangles(paint);
            var car = new Vector3[vertices.Length];
            var welded = new Dictionary<Vector3Int, int>();
            var id = new int[vertices.Length];
            for (int i = 0; i < vertices.Length; i++)
            {
                car[i] = transform.InverseTransformPoint(part.transform.TransformPoint(vertices[i]));
                Vector3Int key = Vector3Int.RoundToInt(car[i] * 2000f);   // se unen vértices a menos de 0,5 mm
                if (!welded.TryGetValue(key, out id[i])) welded[key] = id[i] = welded.Count;
            }

            // Borde libre = arista que pertenece a un solo triángulo
            var edges = new Dictionary<(int, int), (int a, int b, int c, int uses)>();
            for (int t = 0; t < triangles.Length; t += 3)
                for (int k = 0; k < 3; k++)
                {
                    int a = triangles[t + k], b = triangles[t + (k + 1) % 3], c = triangles[t + (k + 2) % 3];
                    var key = (Mathf.Min(id[a], id[b]), Mathf.Max(id[a], id[b]));
                    edges[key] = edges.TryGetValue(key, out var e) ? (e.a, e.b, e.c, e.uses + 1) : (a, b, c, 1);
                }
            var free = new List<(int a, int b, int c)>();
            foreach (var e in edges.Values)
                if (e.uses == 1 && id[e.a] != id[e.b]) free.Add((e.a, e.b, e.c));

            var points = new List<Vector3>();
            var indices = new List<int>();
            foreach ((int a, int b, int c) in free)
            {
                Vector3 middle = (car[a] + car[b]) * 0.5f;
                bool gap = false;
                foreach ((int oa, int ob, int _) in free)
                {
                    if (id[oa] == id[a] || id[oa] == id[b] || id[ob] == id[a] || id[ob] == id[b]) continue;
                    if (DistanceToSegment(middle, car[oa], car[ob]) < GapReach) { gap = true; break; }
                }
                if (!gap) continue;

                Vector3 along = (car[b] - car[a]).normalized;
                Vector3 inward = Vector3.ProjectOnPlane(car[c] - car[a], along).normalized;
                Vector3 up = Vector3.Cross(along, inward).normalized;
                Vector3 surface = transform.InverseTransformDirection(part.transform.TransformDirection(normals[a]));
                if (Vector3.Dot(up, surface) < 0f) up = -up;
                Vector3 lift = up * GapLift;
                int first = points.Count;
                foreach (Vector3 p in new[] { car[a], car[b], car[b] + inward * GapWidth, car[a] + inward * GapWidth })
                    points.Add(part.transform.InverseTransformPoint(transform.TransformPoint(p + lift)));
                indices.AddRange(new[] { first, first + 1, first + 2, first, first + 2, first + 3 });
            }
            if (points.Count == 0) return;

            var colors = new Color32[points.Count];
            var uv = new Vector2[points.Count];
            for (int i = 0; i < points.Count; i++)
                colors[i] = new Color(0f, 0f, 0f, i % 4 < 2 ? GapAlpha : 0.1f);   // más oscura en el borde
            var mesh = new Mesh { name = part.name + "_Gaps", indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
            mesh.SetVertices(points);
            mesh.colors32 = colors;
            mesh.uv = uv;
            mesh.SetTriangles(indices, 0);
            mesh.RecalculateBounds();
            created.Add(mesh);

            var go = new GameObject("PanelGaps");
            go.transform.SetParent(part.transform, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = go.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = shade;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        }

        private static float DistanceToSegment(Vector3 p, Vector3 a, Vector3 b)
        {
            Vector3 ab = b - a;
            float t = Mathf.Clamp01(Vector3.Dot(p - a, ab) / Mathf.Max(1e-9f, ab.sqrMagnitude));
            return (p - a - ab * t).magnitude;
        }

        private void DetailWheel(MeshFilter wheel)
        {
            if (wheel == null || !wheel.sharedMesh.isReadable) return;
            var renderer = wheel.GetComponent<MeshRenderer>();
            int rim = SubmeshOf(renderer, "Rim");
            if (rim < 0) return;

            Mesh mesh = Instantiate(wheel.sharedMesh);
            created.Add(mesh);
            Vector3 center = transform.InverseTransformPoint(wheel.transform.TransformPoint(mesh.bounds.center));
            float side = Mathf.Sign(center.x);
            Vector3[] vertices = mesh.vertices;
            int[] triangles = mesh.GetTriangles(rim);
            var face = new List<int>();
            var back = new List<int>();
            for (int t = 0; t < triangles.Length; t += 3)
            {
                Vector3 p = (vertices[triangles[t]] + vertices[triangles[t + 1]] + vertices[triangles[t + 2]]) / 3f;
                float outward = (transform.InverseTransformPoint(wheel.transform.TransformPoint(p)).x - center.x) * side;
                List<int> list = outward < RimFace ? back : face;
                list.Add(triangles[t]);
                list.Add(triangles[t + 1]);
                list.Add(triangles[t + 2]);
            }
            int extra = mesh.subMeshCount;
            mesh.subMeshCount = extra + 1;
            mesh.SetTriangles(face, rim);
            mesh.SetTriangles(back, extra);
            wheel.sharedMesh = mesh;

            Material[] mats = renderer.sharedMaterials;
            var dark = new Material(mats[rim]) { name = "MX5_RimShadow" };
            dark.SetColor("_BaseColor", new Color(0.2f, 0.2f, 0.21f));
            dark.SetFloat("_Smoothness", 0.4f);
            created.Add(dark);
            var all = new Material[extra + 1];
            for (int i = 0; i < extra; i++) all[i] = i < mats.Length ? mats[i] : null;
            all[extra] = dark;
            renderer.sharedMaterials = all;

            // Tuercas (el NA usa 4 × 100 mm: 50 mm de radio desde el eje quedan bajo la tapa, van a 66 mm)
            var chrome = mats[rim];
            for (int i = 0; i < 4; i++)
            {
                float angle = (45f + 90f * i) * Mathf.Deg2Rad;
                Vector3 at = center + new Vector3(side * 0.082f, Mathf.Sin(angle) * 0.066f, Mathf.Cos(angle) * 0.066f);
                GameObject nut = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                Destroy(nut.GetComponent<Collider>());
                nut.name = "LugNut";
                nut.transform.SetPositionAndRotation(transform.TransformPoint(at),
                    transform.rotation * Quaternion.Euler(0f, 0f, 90f));
                nut.transform.localScale = new Vector3(0.018f, 0.008f, 0.018f);   // ø 18 mm × 16 mm
                nut.transform.SetParent(wheel.transform, true);
                nut.GetComponent<MeshRenderer>().sharedMaterial = chrome;
            }
        }

        private void OnDestroy()
        {
            foreach (Object o in created)
                if (o != null) Destroy(o);
        }
    }
}
