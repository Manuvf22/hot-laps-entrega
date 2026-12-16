using System.Collections.Generic;
using HotLaps.Track;
using UnityEditor;
using UnityEngine;

namespace HotLaps.EditorTools
{
    /// <summary>
    /// Decoración del circuito (Fase 9e): texturas de Poly Haven, cielo HDRI y modelos del Racing Kit de Kenney (CC0).
    /// Todo sin colliders y lejos de la línea central: la física no se entera.
    /// </summary>
    public static class CircuitDecoration
    {
        private const string Art = "Assets/Art";
        private const string Kenney = Art + "/Kenney";
        private const string Textures = Art + "/Textures";
        public const float AsphaltTile = 3f;   // m que mide la textura del asfalto
        public const float GrassTile = 5f;     // m que mide la textura del pasto

        /// <summary>Normales como NormalMap y el HDRI con envoltura horizontal, para que el cielo no tenga costura.</summary>
        public static void ConfigureImports()
        {
            foreach (string guid in AssetDatabase.FindAssets("t:Texture2D", new[] { Textures }))
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                if (!(AssetImporter.GetAtPath(path) is TextureImporter imp)) continue;
                bool changed = false;
                if (path.Contains("_nor_") && imp.textureType != TextureImporterType.NormalMap)
                {
                    imp.textureType = TextureImporterType.NormalMap;
                    changed = true;
                }
                if (path.EndsWith(".hdr") && imp.mipmapEnabled)
                {
                    imp.mipmapEnabled = false;
                    imp.wrapModeU = TextureWrapMode.Repeat;
                    imp.wrapModeV = TextureWrapMode.Clamp;
                    changed = true;
                }
                if (changed) imp.SaveAndReimport();
            }
        }

        public static Material AsphaltMaterial() => AsphaltMaterial(TrackLayout.Width);

        /// <summary>La UV del asfalto va de 0 a 1 a lo ancho: cada ancho de pista necesita su propio material.</summary>
        public static Material AsphaltMaterial(float width)
        {
            string name = Mathf.Approximately(width, TrackLayout.Width) ? "TrackAsphalt" : $"TrackAsphalt{width:F0}m";
            Material m = TestSceneBuilder.GetMaterial(name, new Color(0.82f, 0.82f, 0.85f));
            SetMaps(m, "asphalt_02", new Vector2(width / AsphaltTile, 4f / AsphaltTile), 0.25f);
            return m;
        }

        /// <summary>Pasto para mallas con UV en decenas de metros del mundo (franjas y terreno base): 10 m / 5 m = 2 repeticiones.</summary>
        public static Material GrassWorldMaterial()
        {
            Material m = TestSceneBuilder.GetMaterial("TrackGrassWorld", new Color(0.85f, 0.95f, 0.8f));
            SetMaps(m, "leafy_grass", Vector2.one * (10f / GrassTile), 0.1f);
            return m;
        }

        /// <summary>Barrera con franjas rojas y blancas de 2 m (la malla tiene u = distancia / 4 m).</summary>
        public static Material BarrierMaterial()
        {
            string texPath = Textures + "/BarrierStripes.asset";
            var tex = AssetDatabase.LoadAssetAtPath<Texture2D>(texPath);
            if (tex == null)
            {
                tex = new Texture2D(2, 1, TextureFormat.RGBA32, false) { name = "BarrierStripes" };
                tex.SetPixels(new[] { Color.white, Color.white });
                tex.Apply();
                AssetDatabase.CreateAsset(tex, texPath);
            }
            // Muros del circuito propio: franjas azul y blanco (se reescriben siempre, para poder cambiarlas)
            tex.SetPixels(new[] { new Color(0.04f, 0.12f, 0.40f), new Color(0.90f, 0.91f, 0.93f) });
            tex.Apply();
            tex.filterMode = FilterMode.Point;
            tex.wrapMode = TextureWrapMode.Repeat;
            EditorUtility.SetDirty(tex);
            Material m = TestSceneBuilder.GetMaterial("Barrier", Color.white);
            m.SetTexture("_BaseMap", tex);
            m.SetTextureScale("_BaseMap", Vector2.one);
            m.SetFloat("_Smoothness", 0.35f);
            EditorUtility.SetDirty(m);
            return m;
        }

        /// <summary>
        /// Tierra con grava: textura generada de 256 px = 4 m, que se repite sin costura. La malla de tierra tiene
        /// u de 0 a 1 en sus 14 m de ancho y v = distancia / 4 m, así que a lo ancho se repite 14 / 4 veces.
        /// </summary>
        public static Material DirtMaterial()
        {
            string texPath = Textures + "/DirtGravel.asset";
            var tex = AssetDatabase.LoadAssetAtPath<Texture2D>(texPath);
            if (tex == null)
            {
                const int size = 256;
                tex = new Texture2D(size, size, TextureFormat.RGBA32, true) { name = "DirtGravel" };
                var rng = new System.Random(5);
                var px = new Color[size * size];
                for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    float u = (float)x / size, v = (float)y / size;
                    // Ruido de dos escalas que empalma en los bordes: mezcla de la muestra con sus copias corridas
                    // un período, pesadas por la distancia al borde.
                    float n = 0.65f * Tileable(u, v, 6f) + 0.35f * Tileable(u, v, 24f);
                    float speck = (float)rng.NextDouble();
                    float shade = 0.80f + 0.35f * n + (speck > 0.97f ? 0.25f : speck < 0.03f ? -0.25f : 0f);
                    px[y * size + x] = new Color(0.56f * shade, 0.46f * shade, 0.34f * shade);
                }
                tex.SetPixels(px);
                tex.Apply();
                AssetDatabase.CreateAsset(tex, texPath);
            }
            tex.wrapMode = TextureWrapMode.Repeat;
            tex.filterMode = FilterMode.Trilinear;
            EditorUtility.SetDirty(tex);
            Material m = TestSceneBuilder.GetMaterial("Dirt", Color.white);
            m.SetTexture("_BaseMap", tex);
            m.SetTextureScale("_BaseMap", new Vector2(TrackBuilder.DirtWidth / 4f, 1f));
            m.SetFloat("_Smoothness", 0.05f);
            EditorUtility.SetDirty(m);
            return m;
        }

        internal static float Tileable(float u, float v, float freq)
        {
            float N(float a, float b) => Mathf.PerlinNoise(a * freq + 13.7f, b * freq + 71.3f);
            return N(u, v) * (1 - u) * (1 - v) + N(u - 1, v) * u * (1 - v)
                 + N(u, v - 1) * (1 - u) * v + N(u - 1, v - 1) * u * v;
        }

        /// <summary>
        /// Suelo lejano solo visual (sin collider): 6 km de lado, 0,4 m debajo del punto más bajo de la pista,
        /// para que el pasto no termine en un borde contra el cielo. UV en decenas de metros, como el terreno base.
        /// </summary>
        public static Mesh FarGround(Transform trackRoot, TrackPath path, Material grassWorld, float yOverride = float.NaN)
        {
            const float half = 3000f;
            float y = float.MaxValue;
            Vector3 c = Vector3.zero;
            for (int i = 0; i < path.Count; i++)
            {
                y = Mathf.Min(y, path.Point(i).y);
                c += path.Point(i);
            }
            c /= path.Count;
            y = float.IsNaN(yOverride) ? y - 0.4f : yOverride;
            var mesh = new Mesh { name = "FarGround" };
            var v = new Vector3[4];
            var uv = new Vector2[4];
            for (int k = 0; k < 4; k++)
            {
                float x = c.x + (k % 2 == 0 ? -half : half), z = c.z + (k < 2 ? -half : half);
                v[k] = new Vector3(x, y, z);
                uv[k] = new Vector2(x / 10f, z / 10f);
            }
            mesh.vertices = v;
            mesh.uv = uv;
            mesh.triangles = new[] { 0, 2, 1, 1, 2, 3 };
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            var go = new GameObject("FarGround");
            go.transform.SetParent(trackRoot, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var r = go.AddComponent<MeshRenderer>();
            r.sharedMaterial = grassWorld;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            return mesh;
        }

        public static Material GrassMaterial()
        {
            Material m = TestSceneBuilder.GetMaterial("TrackGrass", new Color(0.85f, 0.95f, 0.8f));
            SetMaps(m, "leafy_grass", Vector2.one, 0.1f);
            return m;
        }

        private static void SetMaps(Material m, string name, Vector2 tiling, float smoothness)
        {
            var diff = AssetDatabase.LoadAssetAtPath<Texture2D>($"{Textures}/{name}_diff_1k.jpg");
            var nor = AssetDatabase.LoadAssetAtPath<Texture2D>($"{Textures}/{name}_nor_gl_1k.jpg");
            if (diff != null)
            {
                m.SetTexture("_BaseMap", diff);
                m.SetTextureScale("_BaseMap", tiling);
            }
            if (nor != null)
            {
                m.SetTexture("_BumpMap", nor);
                m.EnableKeyword("_NORMALMAP");
            }
            m.SetFloat("_Smoothness", smoothness);
            EditorUtility.SetDirty(m);
        }

        /// <summary>El pasto es un solo cuadrado con UV 0..1: la escala sale de su tamaño.</summary>
        public static void TileGrass(Transform trackRoot, Material grass)
        {
            Transform g = trackRoot.Find("Grass");
            if (g == null || !g.TryGetComponent(out MeshRenderer r)) return;
            Vector3 size = r.bounds.size;
            grass.SetTextureScale("_BaseMap", new Vector2(size.x / GrassTile, size.z / GrassTile));
            EditorUtility.SetDirty(grass);
        }

        /// <summary>Gradas, boxes, carpas, pórtico, carteles, postes y árboles alrededor del circuito.</summary>
        public static void Place(TrackPath path)
        {
            var root = new GameObject("Decoration").transform;
            var rng = new System.Random(9);
            float half = TrackLayout.Width * 0.5f;
            float finish = TrackLayout.FinishDistance;
            float outside = -(TrackBuilder.BarrierOffset + 3f);                                      // izquierda = afuera
            float inside = half + TrackBuilder.CurbWidth + TrackBuilder.DirtWidth + 6f;              // derecha = adentro

            // El pórtico de largada lo arma CircuitSigns desde la definición del circuito.
            // Gradas del lado de afuera de la recta principal, mirando a la pista.
            for (int k = -1; k <= 1; k++)
                PlaceAt(root, k == 0 ? "grandStandCovered" : "grandStand", path, finish + k * 24f, outside, false, Axis.Width, 22f, 4f, 9f);
            // Boxes y carpas del lado de adentro.
            for (int k = 0; k < 5; k++)
                PlaceAt(root, "pitsGarage", path, finish - 120f + k * 12f, inside, false, Axis.Width, 11f, 4f, 6f);
            for (int k = 0; k < 3; k++)
                PlaceAt(root, k == 1 ? "tentLong" : "tent", path, finish - 50f + k * 14f, inside, false, Axis.Width, 9f, 4f);
            // Banderas a cuadros y torres de banderines junto a la meta.
            PlaceAt(root, "flagCheckers", path, finish, -(half + TrackBuilder.CurbWidth + 6f), false, Axis.Height, 5f, 4f);
            PlaceAt(root, "bannerTowerRed", path, finish + 60f, inside - 4f, false, Axis.Height, 9f, 4f);
            // Postes de luz cada 50 m en la recta y carteles cada 400 m por afuera.
            for (float s = finish - 150f; s <= finish + 150f; s += 50f)
                PlaceAt(root, "lightPostLarge", path, s, -(TrackBuilder.BarrierOffset + 1f), false, Axis.Height, 10f, 4f);
            for (float s = 300f; s < path.Length - 100f; s += 400f)
                PlaceAt(root, "billboard", path, s, -(TrackBuilder.BarrierOffset + 2f), false, Axis.Width, 9f, 18f);

            Poplars(root, path, rng);
        }

        /// <summary>
        /// Vegetación propia del circuito: cortinas de álamos (hileras de 4 a 7, como las del campo argentino), a más
        /// de 45 m de la pista y dibujados con instancing.
        /// </summary>
        private static void Poplars(Transform root, TrackPath path, System.Random rng)
        {
            Bounds area = PathBounds(path);
            area.Expand(new Vector3(220f, 0f, 220f));
            float Rand(float min, float max) => min + (max - min) * (float)rng.NextDouble();
            var list = new List<Vector4>();
            for (int tries = 0; tries < 600 && list.Count < 320; tries++)
            {
                var start = new Vector3(Rand(area.min.x, area.max.x), TrackBuilder.GrassVisualY, Rand(area.min.z, area.max.z));
                Vector3 along = rng.NextDouble() < 0.5 ? Vector3.right : Vector3.forward;
                int count = 4 + rng.Next(4);
                for (int k = 0; k < count; k++)
                {
                    Vector3 p = start + along * (k * 4.5f);
                    if (MinDistance(path, p) < 45f) continue;
                    list.Add(new Vector4(p.x, p.y, p.z, Rand(1.5f, 2.2f)));   // w = escala (m por unidad de malla)
                }
            }

            var go = new GameObject("Poplars");
            go.transform.SetParent(root, false);
            var inst = go.AddComponent<TreeInstancer>();
            inst.Lod0 = PoplarMesh("PoplarLod0", 7, 8, 5);
            inst.Lod1 = PoplarMesh("PoplarLod1", 3, 6, 4);
            inst.Trunk = LagunaEnvironment.Instanced(TestSceneBuilder.GetMaterial("PoplarTrunk", new Color(0.42f, 0.38f, 0.32f)));
            inst.Crown = LagunaEnvironment.Instanced(TestSceneBuilder.GetMaterial("PoplarCrown", new Color(0.24f, 0.36f, 0.12f)));
            inst.CrownAlt = LagunaEnvironment.Instanced(TestSceneBuilder.GetMaterial("PoplarCrownAlt", new Color(0.36f, 0.44f, 0.14f)));
            inst.TrunkDistance = 500f;
            inst.Trees = list.ToArray();
        }

        /// <summary>Álamo de escala 1: tronco (submalla 0) y copa alta y angosta de masas apiladas (submalla 1).</summary>
        internal static Mesh PoplarMesh(string name, int blobs, int segments, int rings)
        {
            string assetPath = $"Assets/Track/{name}.asset";
            var trunk = new MeshKit();
            trunk.Cylinder(Vector3.zero, 0.12f, 1.2f, segments);
            var crown = new MeshKit();
            var rng = new System.Random(11);
            for (int b = 0; b < blobs; b++)
            {
                float u = (b + 0.5f) / blobs;                                 // 0 abajo, 1 arriba
                float r = Mathf.Sin(Mathf.PI * (0.15f + 0.8f * u)) * 0.75f;   // más ancho al medio, punta fina
                var c = new Vector3(0.12f * (float)(rng.NextDouble() - 0.5), 1f + 4.4f * u, 0.12f * (float)(rng.NextDouble() - 0.5));
                // Las masas se estiran en vertical: Blob aplasta a 0,7, así que se arma con radio chico y se escala
                int from = crown.V.Count;
                LagunaEnvironment.Blob(crown, c, r, segments, rings, rng);
                for (int i = from; i < crown.V.Count; i++)
                {
                    Vector3 v = crown.V[i];
                    v.y = c.y + (v.y - c.y) * (blobs > 3 ? 1.7f : 3f);
                    crown.V[i] = v;
                }
            }
            var mesh = AssetDatabase.LoadAssetAtPath<Mesh>(assetPath);
            if (mesh == null)
            {
                mesh = new Mesh();
                AssetDatabase.CreateAsset(mesh, assetPath);
            }
            mesh.Clear();
            mesh.name = name;
            var all = new List<Vector3>(trunk.V);
            all.AddRange(crown.V);
            mesh.SetVertices(all);
            mesh.subMeshCount = 2;
            mesh.SetTriangles(trunk.T, 0);
            var tris = new List<int>();
            foreach (int i in crown.T) tris.Add(i + trunk.Count);
            mesh.SetTriangles(tris, 1);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            EditorUtility.SetDirty(mesh);
            return mesh;
        }

        /// <summary>
        /// Árboles para circuitos medidos (con altura): a más de 45 m de la pista, apoyados en el terreno.
        /// La altura del piso sale de un rayo hacia abajo contra los colliders del pasto y el terreno base;
        /// fuera del terreno, el suelo lejano (0,4 m debajo del punto más bajo de la pista).
        /// </summary>
        public static void PlaceTrees(TrackPath path, int count = 320)
        {
            var root = new GameObject("Decoration").transform;
            var rng = new System.Random(9);
            UnityEngine.Physics.SyncTransforms();
            float farY = float.MaxValue;
            for (int i = 0; i < path.Count; i++) farY = Mathf.Min(farY, path.Point(i).y);
            farY -= 0.4f;
            Bounds area = PathBounds(path);
            area.Expand(new Vector3(400f, 0f, 400f));
            int placed = 0;
            for (int tries = 0; tries < 6000 && placed < count; tries++)
            {
                var p = new Vector3(Mathf.Lerp(area.min.x, area.max.x, (float)rng.NextDouble()), 0f,
                    Mathf.Lerp(area.min.z, area.max.z, (float)rng.NextDouble()));
                if (MinDistance(path, p) < 45f) continue;
                float ground = UnityEngine.Physics.Raycast(new Vector3(p.x, 2000f, p.z), Vector3.down, out RaycastHit hit, 4000f)
                    ? hit.point.y - 0.05f : farY;
                p.y = ground;
                string model = rng.NextDouble() < 0.55 ? "treeLarge" : "treeSmall";
                float height = 7f + 6f * (float)rng.NextDouble();
                Spawn(root, model, p, Quaternion.Euler(0f, (float)rng.NextDouble() * 360f, 0f), Axis.Height, height,
                    groundY: ground);
                placed++;
            }
        }

        private enum Axis { Width, Height }

        /// <summary>
        /// Pone un modelo a la distancia s de la pista y desplazado lateralmente (positivo a la derecha).
        /// Si no cabe sin acercarse a menos de minClearance de la línea central (otra parte del circuito), no lo pone.
        /// </summary>
        private static void PlaceAt(Transform root, string model, TrackPath path, float s, float lateral, bool alongTrack,
            Axis axis, float size, float minClearance, float maxHeight = 12f)
        {
            s = path.WrapDistance(s);
            Vector3 center = path.PositionAt(s);
            Vector3 forward = path.ForwardAt(s);
            Vector3 right = Vector3.Cross(Vector3.up, forward);
            Vector3 p = center + right * lateral;
            // Si otra parte del circuito queda más cerca que la pista de referencia, no entra: se omite.
            if (minClearance > 0f && MinDistance(path, p) < Mathf.Abs(lateral) - 2f) return;
            // Los modelos de Kenney miran a −Z (las gradas tienen la espalda en +Z): +Z apunta afuera de la pista.
            Vector3 face = alongTrack ? forward : (lateral > 0f ? right : -right);
            Vector3 outward = alongTrack ? Vector3.zero : right * Mathf.Sign(lateral);
            Spawn(root, model, p, Quaternion.LookRotation(face, Vector3.up), axis, size, maxHeight, outward);
        }

        /// <summary>
        /// Instancia, escala y centra: los modelos de Kenney tienen el pivote en una esquina, así que se mueve el
        /// centro de sus límites a position. Con outward distinto de cero, position es el borde del lado de la pista
        /// y el objeto crece hacia afuera.
        /// </summary>
        private static void Spawn(Transform root, string model, Vector3 position, Quaternion rotation, Axis axis, float size,
            float maxHeight = 14f, Vector3 outward = default, float groundY = TrackBuilder.GrassVisualY)
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>($"{Kenney}/{model}.fbx");
            if (prefab == null) return;
            var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab, root);
            go.transform.SetPositionAndRotation(position, rotation);
            go.transform.localScale = Vector3.one;
            Bounds b = RendererBounds(go, rotation);
            float current = axis == Axis.Height ? b.size.y : Mathf.Max(b.size.x, b.size.z);
            float scale = current > 1e-3f ? size / current : 1f;
            if (b.size.y * scale > maxHeight && b.size.y > 1e-3f) scale = maxHeight / b.size.y;
            go.transform.localScale = Vector3.one * scale;
            b = RendererBounds(go, rotation);
            float halfDepth = Mathf.Abs(b.extents.x * outward.x) + Mathf.Abs(b.extents.z * outward.z);
            Vector3 target = position + outward * halfDepth;
            Vector3 shift = target - b.center;
            shift.y = groundY - b.min.y;   // apoyado en el piso
            go.transform.position += shift;
            foreach (Collider c in go.GetComponentsInChildren<Collider>()) Object.DestroyImmediate(c);
            go.isStatic = true;
        }

        private static Bounds RendererBounds(GameObject go, Quaternion rotation)
        {
            Renderer[] rs = go.GetComponentsInChildren<Renderer>();
            if (rs.Length == 0) return new Bounds(go.transform.position, Vector3.zero);
            Bounds b = rs[0].bounds;
            foreach (Renderer r in rs) b.Encapsulate(r.bounds);
            return b;
        }

        private static Bounds PathBounds(TrackPath path)
        {
            var b = new Bounds(path.Point(0), Vector3.zero);
            for (int i = 0; i < path.Count; i += 5) b.Encapsulate(path.Point(i));
            return b;
        }

        private static float MinDistance(TrackPath path, Vector3 p)
        {
            float best = float.MaxValue;
            for (int i = 0; i < path.Count; i += 2)
            {
                Vector3 d = path.Point(i) - p;
                d.y = 0f;
                best = Mathf.Min(best, d.sqrMagnitude);
            }
            return Mathf.Sqrt(best);
        }
    }
}
