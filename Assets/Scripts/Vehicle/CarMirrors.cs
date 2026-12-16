using System.Collections.Generic;
using HotLaps.Physics;
using HotLaps.Track;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace HotLaps.Vehicle
{
    /// <summary>
    /// Espejos (D12): la propia superficie de espejo del modelo muestra lo que filma una cámara chica mirando atrás,
    /// actualizada cada 2 cuadros; así hay un solo espejo en cada lugar. Si el modelo no trae el espejo (el interior
    /// del MX-5) se dibuja uno con su carcasa. V prende un espejo virtual arriba al centro en las cámaras exteriores.
    /// En calidad Baja quedan como un cromado quieto.
    /// </summary>
    public sealed class CarMirrors : MonoBehaviour
    {
        private struct Spec
        {
            public string Name;
            public Vector3 Position;   // centro del vidrio en el espacio del auto (m)
            public Vector2 Size;       // ancho y alto (m); solo para el espejo dibujado
            public float Yaw;          // grados que la cámara mira hacia afuera respecto de "derecho atrás"
            public float Fov;          // campo de visión vertical de la cámara (grados)
            public string Material;    // material de la malla del modelo que trae el vidrio; null = se dibuja
        }

        // Medidas tomadas sobre las mallas de cada modelo
        private static readonly Spec[] Mx5 =
        {
            new Spec { Name = "MirrorLeft", Position = new Vector3(-0.820f, 0.827f, 0.033f), Yaw = 8f, Fov = 20f, Material = "MX5_Chrome" },
            new Spec { Name = "MirrorRight", Position = new Vector3(0.820f, 0.827f, 0.033f), Yaw = -8f, Fov = 20f, Material = "MX5_Chrome" },
            new Spec { Name = "MirrorInterior", Position = new Vector3(0f, 1.065f, 0.040f), Size = new Vector2(0.21f, 0.065f), Fov = 14f },
        };
        private static readonly Spec[] E30 =
        {
            new Spec { Name = "MirrorLeft", Position = new Vector3(-0.811f, 0.956f, 0.441f), Yaw = 8f, Fov = 22f, Material = "Coloured_Material" },
            new Spec { Name = "MirrorRight", Position = new Vector3(0.811f, 0.956f, 0.441f), Yaw = -8f, Fov = 22f, Material = "Coloured_Material" },
            new Spec { Name = "MirrorInterior", Position = new Vector3(0f, 1.161f, 0.271f), Fov = 14f, Material = "Coloured_Material" },
        };

        private const float Search = 0.13f;    // m: radio alrededor del centro medido donde se busca el vidrio
        private const float Largest = 0.45f;   // m: una pieza más grande que esto no es un espejo
        private const float Planar = 0.9f;     // |Σ n·área| / Σ área de la pieza: 1 = plana
        private const float SameFace = 0.9f;   // coseno máximo entre triángulos vecinos de una misma cara (~25°)
        private const int OutsideFrames = 8;   // con cámara exterior los espejos casi no se ven: se refrescan menos

        public CarController Car;
        /// <summary>Espejo virtual prendido (V).</summary>
        public bool VirtualOn { get; private set; }
        /// <summary>Imagen del espejo virtual, o null si no hay que mostrarlo (cámara interior, calidad Baja o apagado).</summary>
        public RenderTexture VirtualTexture => virtualVisible ? virtualCamera.targetTexture : null;
        /// <summary>Superficies de espejo, en el orden izquierdo, derecho, interior. La usan los tests.</summary>
        public IReadOnlyList<Renderer> Glasses => glasses;

        private Camera[] cameras;
        private Renderer[] glasses;
        private Material[] live;
        private Material idle;
        private readonly List<Object> created = new List<Object>();
        private Camera virtualCamera;
        private bool virtualVisible;
        private CameraRig rig;

        private void Start()
        {
            if (Car == null) Car = GetComponent<CarController>();
            Spec[] specs = CarSpecs.Current.Id == "e30" ? E30 : Mx5;
            cameras = new Camera[specs.Length];
            glasses = new Renderer[specs.Length];
            live = new Material[specs.Length];
            idle = Keep(new Material(Shader.Find("Universal Render Pipeline/Lit")));
            idle.SetColor("_BaseColor", new Color(0.35f, 0.38f, 0.42f));
            idle.SetFloat("_Metallic", 1f);
            idle.SetFloat("_Smoothness", 0.95f);

            for (int i = 0; i < specs.Length; i++)
            {
                Spec s = specs[i];
                Vector3 center = s.Position;
                Vector2 size = s.Size;
                Vector3 normal = Vector3.back;
                GameObject glass = s.Material != null ? TakeFromModel(s, out center, out size, out normal) : CreatePlate(s);
                if (glass == null)
                {
                    Debug.LogWarning($"No se encontró el espejo {s.Name} en el modelo.");
                    size = new Vector2(0.14f, 0.08f);
                    glass = CreatePlate(new Spec { Name = s.Name, Position = center, Size = size });
                }
                var texture = new RenderTexture(Mathf.RoundToInt(180f * size.x / size.y), 180, 16) { name = s.Name };
                created.Add(texture);
                cameras[i] = CreateCamera(s.Name + "Camera", center + normal * 0.02f, s.Yaw, s.Fov, texture);
                live[i] = Keep(new Material(Shader.Find("Universal Render Pipeline/Unlit")));
                live[i].SetTexture("_BaseMap", texture);
                glasses[i] = glass.GetComponent<Renderer>();
                glasses[i].sharedMaterial = idle;
                glasses[i].shadowCastingMode = ShadowCastingMode.Off;
            }
            var wide = new RenderTexture(512, 128, 16) { name = "VirtualMirror" };
            created.Add(wide);
            virtualCamera = CreateCamera("VirtualMirrorCamera", new Vector3(0f, 1.35f, -1.9f), 0f, 18f, wide);
        }

        /// <summary>
        /// Saca de la malla del modelo la pieza plana que mira hacia atrás junto al punto medido y la devuelve como un
        /// objeto aparte, con UV proyectadas sobre su plano, para pintarle la imagen.
        /// </summary>
        private GameObject TakeFromModel(Spec spec, out Vector3 center, out Vector2 size, out Vector3 normal)
        {
            center = spec.Position;
            size = new Vector2(0.14f, 0.08f);
            normal = Vector3.back;
            foreach (MeshFilter filter in GetComponentsInChildren<MeshFilter>())
            {
                var renderer = filter.GetComponent<MeshRenderer>();
                Mesh mesh = filter.sharedMesh;
                if (renderer == null || mesh == null || !mesh.isReadable) continue;
                Material[] materials = renderer.sharedMaterials;
                for (int sub = 0; sub < mesh.subMeshCount && sub < materials.Length; sub++)
                {
                    if (materials[sub] == null || !materials[sub].name.Contains(spec.Material)) continue;
                    Vector3[] local = mesh.vertices;
                    Matrix4x4 toCar = transform.worldToLocalMatrix * filter.transform.localToWorldMatrix;
                    int[] triangles = mesh.GetTriangles(sub);
                    List<int> piece = FlatPiece(local, triangles, toCar, spec.Position, out Vector3 n);
                    if (piece == null) continue;

                    // Se quita de la malla del modelo (una copia: el asset no se toca)
                    var taken = new HashSet<int>(piece);
                    var rest = new List<int>(triangles.Length);
                    for (int t = 0; t < triangles.Length; t += 3)
                        if (!taken.Contains(t)) { rest.Add(triangles[t]); rest.Add(triangles[t + 1]); rest.Add(triangles[t + 2]); }
                    if (!mesh.name.EndsWith(" (sin espejos)"))
                    {
                        mesh = Keep(Instantiate(mesh));
                        mesh.name = filter.sharedMesh.name + " (sin espejos)";
                        filter.sharedMesh = mesh;
                    }
                    mesh.SetTriangles(rest, sub);

                    var vertices = new Vector3[piece.Count * 3];
                    for (int i = 0; i < piece.Count; i++)
                        for (int k = 0; k < 3; k++)
                            vertices[3 * i + k] = toCar.MultiplyPoint3x4(local[triangles[piece[i] + k]]);
                    normal = n;
                    return Surface(spec.Name, vertices, n, out center, out size);
                }
            }
            return null;
        }

        /// <summary>La pieza conexa plana más grande que mira hacia atrás cerca del punto (índices al primer vértice de cada triángulo).</summary>
        private static List<int> FlatPiece(Vector3[] vertices, int[] triangles, Matrix4x4 toCar, Vector3 near, out Vector3 normal)
        {
            normal = Vector3.back;
            // Solo los triángulos cerca del espejo, unidos cuando comparten un vértice y miran casi igual: así el vidrio
            // queda separado de la carcasa aunque estén soldados
            var parent = new Dictionary<int, int>();
            var byPoint = new Dictionary<Vector3Int, List<int>>();
            var facing = new Dictionary<int, Vector3>();
            int Find(int t)
            {
                while (parent[t] != t) t = parent[t] = parent[parent[t]];
                return t;
            }
            var points = new Vector3[3];
            for (int t = 0; t < triangles.Length; t += 3)
            {
                for (int k = 0; k < 3; k++) points[k] = toCar.MultiplyPoint3x4(vertices[triangles[t + k]]);
                if (((points[0] + points[1] + points[2]) / 3f - near).sqrMagnitude > Largest * Largest) continue;
                parent[t] = t;
                facing[t] = Vector3.Cross((points[1] - points[0]) * 1000f, (points[2] - points[0]) * 1000f).normalized;
                for (int k = 0; k < 3; k++)
                {
                    Vector3Int key = Vector3Int.RoundToInt(points[k] * 2000f);   // medio milímetro
                    if (!byPoint.TryGetValue(key, out List<int> others)) byPoint[key] = others = new List<int>();
                    foreach (int other in others)
                        if (Vector3.Dot(facing[t], facing[other]) > SameFace) parent[Find(t)] = Find(other);
                    others.Add(t);
                }
            }
            var pieces = new Dictionary<int, List<int>>();
            foreach (int t in new List<int>(parent.Keys))
            {
                int root = Find(t);
                if (!pieces.TryGetValue(root, out List<int> list)) pieces[root] = list = new List<int>();
                list.Add(t);
            }

            List<int> best = null;
            float bestArea = 0f;
            foreach (List<int> list in pieces.Values)
            {
                Vector3 sum = Vector3.zero, min = Vector3.positiveInfinity, max = Vector3.negativeInfinity;
                float area = 0f;
                foreach (int t in list)
                {
                    Vector3 a = toCar.MultiplyPoint3x4(vertices[triangles[t]]);
                    Vector3 b = toCar.MultiplyPoint3x4(vertices[triangles[t + 1]]);
                    Vector3 c = toCar.MultiplyPoint3x4(vertices[triangles[t + 2]]);
                    Vector3 cross = Vector3.Cross(b - a, c - a) * 0.5f;
                    sum += cross;
                    area += cross.magnitude;
                    min = Vector3.Min(min, Vector3.Min(a, Vector3.Min(b, c)));
                    max = Vector3.Max(max, Vector3.Max(a, Vector3.Max(b, c)));
                }
                Vector3 size = max - min;
                if (area <= bestArea || Mathf.Max(size.x, size.y, size.z) > Largest) continue;
                if (Vector3.Distance((min + max) * 0.5f, near) > Search) continue;
                if (sum.magnitude < Planar * area || sum.normalized.z > -0.6f) continue;
                best = list;
                bestArea = area;
                normal = sum.normalized;
            }
            return best;
        }

        /// <summary>Objeto con los triángulos del vidrio; la imagen va espejada: u crece hacia la izquierda del auto.</summary>
        private GameObject Surface(string name, Vector3[] vertices, Vector3 normal, out Vector3 center, out Vector2 size)
        {
            Vector3 right = Vector3.Cross(Vector3.up, -normal).normalized;
            Vector3 up = Vector3.Cross(-normal, right);
            Vector2 min = Vector2.positiveInfinity, max = Vector2.negativeInfinity;
            Vector3 sum = Vector3.zero;
            foreach (Vector3 v in vertices)
            {
                var p = new Vector2(Vector3.Dot(v, right), Vector3.Dot(v, up));
                min = Vector2.Min(min, p);
                max = Vector2.Max(max, p);
                sum += v;
            }
            size = max - min;
            center = sum / vertices.Length;
            var uv = new Vector2[vertices.Length];
            var indices = new int[vertices.Length];
            for (int i = 0; i < vertices.Length; i++)
            {
                uv[i] = new Vector2((max.x - Vector3.Dot(vertices[i], right)) / size.x, (Vector3.Dot(vertices[i], up) - min.y) / size.y);
                vertices[i] += normal * 0.0005f;
                indices[i] = i;
            }
            var mesh = Keep(new Mesh { name = name, vertices = vertices, uv = uv, triangles = indices });
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            var go = new GameObject(name);
            go.transform.SetParent(transform, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            go.AddComponent<MeshRenderer>();
            return go;
        }

        private Camera CreateCamera(string name, Vector3 position, float yaw, float fov, RenderTexture target)
        {
            var go = new GameObject(name);
            go.transform.SetParent(transform, false);
            go.transform.localPosition = position;
            go.transform.localRotation = Quaternion.Euler(0f, 180f + yaw, 0f);
            var cam = go.AddComponent<Camera>();
            cam.targetTexture = target;
            cam.fieldOfView = fov;
            cam.nearClipPlane = 0.05f;
            cam.farClipPlane = 600f;
            cam.enabled = false;
            UniversalAdditionalCameraData data = cam.GetUniversalAdditionalCameraData();
            data.renderShadows = false;
            data.renderPostProcessing = false;
            return cam;
        }

        /// <summary>Espejo dibujado, con carcasa y brazo al parabrisas, para el que el modelo no trae.</summary>
        private GameObject CreatePlate(Spec spec)
        {
            var glass = new GameObject(spec.Name);
            glass.transform.SetParent(transform, false);
            glass.transform.localPosition = spec.Position;
            glass.AddComponent<MeshFilter>().sharedMesh = Keep(RoundedPlate(spec.Size));
            glass.AddComponent<MeshRenderer>();

            var black = Keep(new Material(Shader.Find("Universal Render Pipeline/Lit")));
            black.SetColor("_BaseColor", new Color(0.02f, 0.02f, 0.02f));
            AddBox(glass.transform, black, new Vector3(0f, 0f, 0.016f), new Vector3(spec.Size.x + 0.016f, spec.Size.y + 0.014f, 0.028f));
            AddBox(glass.transform, black, new Vector3(0f, spec.Size.y * 0.5f + 0.022f, 0.02f), new Vector3(0.016f, 0.045f, 0.016f));
            return glass;
        }

        private static void AddBox(Transform parent, Material material, Vector3 position, Vector3 size)
        {
            GameObject box = GameObject.CreatePrimitive(PrimitiveType.Cube);
            Destroy(box.GetComponent<Collider>());
            box.transform.SetParent(parent, false);
            box.transform.localPosition = position;
            box.transform.localScale = size;
            box.GetComponent<MeshRenderer>().sharedMaterial = material;
        }

        /// <summary>Rectángulo de esquinas redondeadas que mira hacia atrás (−Z), con la imagen espejada.</summary>
        private static Mesh RoundedPlate(Vector2 size)
        {
            const int perCorner = 5;
            float radius = Mathf.Min(size.x, size.y) * 0.28f;
            var vertices = new Vector3[4 * perCorner + 1];
            var uv = new Vector2[vertices.Length];
            for (int c = 0; c < 4; c++)
            {
                // Esquinas en sentido antihorario visto desde +Z: arriba derecha, arriba izquierda, abajo izquierda, abajo derecha
                float sx = c == 0 || c == 3 ? 1f : -1f, sy = c < 2 ? 1f : -1f;
                var center = new Vector3(sx * (size.x * 0.5f - radius), sy * (size.y * 0.5f - radius), 0f);
                for (int k = 0; k < perCorner; k++)
                {
                    float a = (c * 90f + 90f * k / (perCorner - 1)) * Mathf.Deg2Rad;
                    vertices[1 + c * perCorner + k] = center + new Vector3(Mathf.Cos(a), Mathf.Sin(a), 0f) * radius;
                }
            }
            // La lámina se mira desde −Z (desde atrás del vidrio hacia adelante): u crece con +x, al revés que la cámara
            for (int i = 0; i < vertices.Length; i++)
                uv[i] = new Vector2(0.5f - vertices[i].x / size.x, 0.5f + vertices[i].y / size.y);
            int n = vertices.Length - 1;
            var triangles = new int[n * 3];
            for (int i = 0; i < n; i++)
            {
                triangles[3 * i] = 0;
                triangles[3 * i + 1] = 1 + (i + 1) % n;   // horario visto desde −Z: cara del frente
                triangles[3 * i + 2] = 1 + i;
            }
            var mesh = new Mesh { name = "Mirror", vertices = vertices, uv = uv, triangles = triangles };
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }

        private T Keep<T>(T item) where T : Object
        {
            created.Add(item);
            return item;
        }

        private void Update()
        {
            Keyboard kb = Keyboard.current;
            if (kb != null && kb.vKey.wasPressedThisFrame && Time.timeScale > 0f) VirtualOn = !VirtualOn;
        }

        private void LateUpdate()
        {
            if (rig == null && Camera.main != null) rig = Camera.main.GetComponent<CameraRig>();
            bool on = GameSettings.Quality > 0 && !LapReplay.Active;
            bool inside = rig != null && rig.IsInside;
            int interval = inside ? 2 : OutsideFrames;
            for (int i = 0; i < cameras.Length; i++)
            {
                Material wanted = on ? live[i] : idle;
                if (glasses[i].sharedMaterial != wanted) glasses[i].sharedMaterial = wanted;
                // Escalonadas: no filman todas en el mismo cuadro
                cameras[i].enabled = on && (Time.frameCount + i) % interval == 0;
            }
            virtualVisible = on && VirtualOn && !inside;
            virtualCamera.enabled = virtualVisible && Time.frameCount % 2 == 0;
        }

        private void OnDestroy()
        {
            foreach (Object o in created)
            {
                if (o == null) continue;
                if (o is RenderTexture texture) texture.Release();
                Destroy(o);
            }
        }
    }
}
