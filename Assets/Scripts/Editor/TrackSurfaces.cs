using System.Collections.Generic;
using HotLaps.Physics;
using HotLaps.Track;
using UnityEditor;
using UnityEngine;

namespace HotLaps.EditorTools
{
    /// <summary>
    /// Superficies de los circuitos (bloque E): materiales con las texturas CC0 de Assets/Textures, goma y marcas de
    /// frenada sobre el asfalto, franja de tierra junto al asfalto, pianos con relieve y color por curva, y muros.
    /// Todo es visual: los colliders y la física no cambian.
    /// </summary>
    public static class TrackSurfaces
    {
        private const string Root = "Assets/Textures";
        private const float VergeWidth = 2.5f;       // m de transición después del piano
        private const float VergeY = -0.0004f;        // m, sobre el pasto y la tierra y bajo el asfalto
        private const float CurbStripe = 2f;         // m por franja de color

        /// <summary>Normales como NormalMap, suavidad sin sRGB, 2K como máximo (1K los neumáticos).</summary>
        public static void ConfigureImports()
        {
            foreach (string guid in AssetDatabase.FindAssets("t:Texture2D", new[] { Root }))
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                if (!(AssetImporter.GetAtPath(path) is TextureImporter imp)) continue;
                bool changed = false;
                if (path.EndsWith(".hdr"))
                {
                    if (imp.mipmapEnabled || imp.maxTextureSize != 4096 || imp.wrapModeV != TextureWrapMode.Clamp)
                    {
                        imp.mipmapEnabled = false;
                        imp.maxTextureSize = 4096;
                        imp.wrapModeU = TextureWrapMode.Repeat;
                        imp.wrapModeV = TextureWrapMode.Clamp;
                        changed = true;
                    }
                }
                else
                {
                    bool normal = path.Contains("_normal");
                    bool linear = path.Contains("_smooth") || path.Contains("_rough");
                    int max = path.Contains("/Rubber/") || linear ? 1024 : 2048;
                    var type = normal ? TextureImporterType.NormalMap : TextureImporterType.Default;
                    if (imp.textureType != type) { imp.textureType = type; changed = true; }
                    if (linear && imp.sRGBTexture) { imp.sRGBTexture = false; changed = true; }
                    if (imp.maxTextureSize != max) { imp.maxTextureSize = max; changed = true; }
                    if (imp.anisoLevel != 8) { imp.anisoLevel = 8; changed = true; }
                }
                if (changed) imp.SaveAndReimport();
            }
        }

        public static Texture2D Map(string name, string map)
            => AssetDatabase.LoadAssetAtPath<Texture2D>($"{Root}/{name}/{name}_{map}.{(map == "smooth" ? "png" : "jpg")}");

        private static Material Get(string name, string shader)
        {
            string path = $"Assets/Materials/{name}.mat";
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (m == null)
            {
                m = new Material(Shader.Find(shader));
                AssetDatabase.CreateAsset(m, path);
            }
            m.shader = Shader.Find(shader);
            EditorUtility.SetDirty(m);
            return m;
        }

        /// <summary>Laguna: asfalto gris claro y reseco. Propio: asfalto más nuevo, oscuro y azulado.</summary>
        public static Material Asphalt(bool own)
        {
            Material m = Get(own ? "AsphaltOwn" : "AsphaltLaguna", "HotLaps/Asphalt");
            string a = own ? "AsphaltOwn" : "AsphaltNew";
            m.SetTexture("_AlbedoA", Map(a, "albedo"));
            m.SetTexture("_NormalA", Map(a, "normal"));
            m.SetTexture("_SmoothA", Map(a, "smooth"));
            m.SetTexture("_AlbedoB", Map("AsphaltWorn", "albedo"));
            m.SetTexture("_NormalB", Map("AsphaltWorn", "normal"));
            m.SetTexture("_SmoothB", Map("AsphaltWorn", "smooth"));
            // Las fotos de ambientCG tienen brillos muy distintos: se llevan a un albedo lineal de asfalto real
            // (≈0,14 reseco y gris en Laguna, ≈0,07 azulado en el circuito propio)
            m.SetVector("_GainA", own ? new Vector4(0.34f, 0.39f, 0.48f, 1f) : new Vector4(7.6f, 7.4f, 7.2f, 1f));
            m.SetVector("_GainB", own ? new Vector4(2.2f, 2.5f, 3.1f, 1f) : new Vector4(5.0f, 4.9f, 4.8f, 1f));
            m.SetFloat("_Wear", own ? 0.5f : 0.4f);
            m.SetFloat("_MixB", own ? 1f : 0.45f);   // en las fotos de Laguna la pista es pareja, con pocas grietas
            return m;
        }

        private static void GroundMaps(Material m)
        {
            string[] slots = { "_Dry", "_Green", "_Soil" }, names = { "GrassDry", "GrassGreen", "Dirt" };
            for (int i = 0; i < 3; i++)
            {
                m.SetTexture(slots[i], Map(names[i], "albedo"));
                m.SetTexture(slots[i] + "Normal", Map(names[i], "normal"));
            }
        }

        /// <summary>Suelo del circuito propio: pasto verde con algunas zonas secas y manchones de tierra.</summary>
        public static Material OwnGround(bool verge)
        {
            Material m = Get(verge ? "OwnVerge" : "OwnGround", "HotLaps/Terrain");
            GroundMaps(m);
            m.SetColor("_GreenTint", new Color(0.82f, 1.0f, 0.72f));
            m.SetColor("_DryTint", new Color(0.95f, 0.95f, 0.75f));
            m.SetColor("_SoilTint", new Color(0.9f, 0.82f, 0.72f));
            m.SetVector("_Balance", new Vector4(0.28f, 0.07f, 0f, 0f));
            m.SetFloat("_UseGuide", 0f);
            m.SetFloat("_Fade", verge ? 1f : 0f);
            return m;
        }

        /// <summary>
        /// Suelo de Laguna: pasto dorado, manchas verdes y tierra guiados por la foto aérea. <paramref name="rect"/> es el
        /// rectángulo del mundo que cubre la foto (x0, z0, ancho, alto, en m). Sin foto: el suelo lejano.
        /// </summary>
        public static Material LagunaGround(string name, Texture2D photo, Vector4 rect, bool verge)
        {
            Material m = Get(name, "HotLaps/Terrain");
            GroundMaps(m);
            m.SetColor("_DryTint", new Color(1.25f, 1.12f, 0.85f));
            m.SetColor("_GreenTint", new Color(0.75f, 0.85f, 0.55f));
            m.SetColor("_SoilTint", new Color(1.55f, 1.7f, 1.65f));   // tierra clara arenosa, no rojiza
            m.SetTexture("_Guide", photo);
            m.SetFloat("_UseGuide", photo != null ? 1f : 0f);
            m.SetVector("_GuideRect", rect);
            m.SetColor("_GuideTint", new Color(1.12f, 1.04f, 0.88f));
            m.SetVector("_Balance", new Vector4(0.92f, 0.12f, 0f, 0f));
            m.SetFloat("_Fade", verge ? 1f : 0f);
            return m;
        }

        /// <summary>Material URP Lit con albedo y normal de una carpeta de Assets/Textures.</summary>
        public static Material Lit(string name, string texture, Color tint, Vector2 tiling, float smoothness)
        {
            Material m = TestSceneBuilder.GetMaterial(name, tint);
            m.SetTexture("_BaseMap", Map(texture, "albedo"));
            m.SetTextureScale("_BaseMap", tiling);
            m.SetTexture("_BumpMap", Map(texture, "normal"));
            m.EnableKeyword("_NORMALMAP");
            m.SetFloat("_Smoothness", smoothness);
            EditorUtility.SetDirty(m);
            return m;
        }

        /// <summary>
        /// Cielo HDRI de Poly Haven (despejado en Laguna, con nubes en el propio) y sol puesto donde está en la foto.
        /// En Skybox/Panoramic la columna u de la imagen mira a atan2(z, x) = (0,5 − u)·360°.
        /// </summary>
        public static void Sky(bool own, Transform sun)
        {
            string hdri = own ? "kloofendal_48d_partly_cloudy_puresky" : "kloofendal_43d_clear_puresky";
            (float u, float elevation) = own ? (0.595f, 47.9f) : (0.600f, 43f);   // del sol en la imagen
            Material sky = Get(own ? "Sky" : "LagunaSky", "Skybox/Panoramic");
            sky.SetTexture("_MainTex", AssetDatabase.LoadAssetAtPath<Texture>($"{Root}/HDRI/{hdri}.hdr"));
            sky.SetFloat("_Mapping", 1f);        // latitud-longitud
            sky.SetFloat("_ImageType", 0f);      // 360°
            sky.SetFloat("_Exposure", own ? 0.9f : 1f);
            sky.SetColor("_Tint", new Color(0.5f, 0.5f, 0.5f));
            sky.SetFloat("_Rotation", 0f);
            RenderSettings.skybox = sky;
            float azimuth = (0.5f - u) * 2f * Mathf.PI, high = elevation * Mathf.Deg2Rad;
            var toSun = new Vector3(Mathf.Cos(azimuth) * Mathf.Cos(high), Mathf.Sin(high), Mathf.Sin(azimuth) * Mathf.Cos(high));
            sun.rotation = Quaternion.LookRotation(-toSun);
            // Niebla exponencial casi nula en la escena: así el build conserva las variantes de shader con niebla
            // que usa el clima nublado o con lluvia (WeatherEffects la apaga con sol).
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.Exponential;
            RenderSettings.fogDensity = 0.0001f;
        }

        // ---------------------------------------------------------------- mallas

        /// <summary>Guarda en la UV2 del asfalto la distancia a la trazada y la intensidad de las frenadas.</summary>
        public static void MarkRacingLine(Transform trackRoot, TrackPath path, float width)
        {
            Transform asphalt = trackRoot.Find("Asphalt");
            if (asphalt == null) return;
            int n = path.Count;
            var px = new float[n]; var pz = new float[n]; var rx = new float[n]; var rz = new float[n];
            for (int i = 0; i < n; i++)
            {
                Vector3 p = path.Point(i), r = path.Right(i);
                px[i] = p.x; pz[i] = p.z; rx[i] = r.x; rz[i] = r.z;
            }
            float[] offset = MinimumCurvature.Solve(px, pz, rx, rz, path.Step, width * 0.5f);
            var qx = new float[n]; var qz = new float[n];
            for (int i = 0; i < n; i++) { qx[i] = px[i] + offset[i] * rx[i]; qz[i] = pz[i] + offset[i] * rz[i]; }
            var line = new RacingLine(MinimumCurvature.Curvature(qx, qz, Mathf.Max(1, Mathf.RoundToInt(3f / path.Step))), path.Step);

            // Solo las frenadas fuertes (caída de más de ~9 m/s) dejan marcas
            var braking = new float[n];
            int half = Mathf.RoundToInt(6f / path.Step);
            for (int i = 0; i < n; i++)
            {
                float sum = 0f;
                for (int k = -half; k <= half; k++)
                {
                    float s = line.BrakeStrength[path.Wrap(i + k)];
                    sum += s > 0.35f ? Mathf.Min(1f, s * 1.6f) : 0f;
                }
                braking[i] = sum / (2 * half + 1);
            }

            Mesh mesh = asphalt.GetComponent<MeshFilter>().sharedMesh;
            float w = width * 0.5f;
            var uv2 = new Vector2[mesh.vertexCount];
            // La cinta del asfalto tiene, por tramo, AsphaltColumns cuadriláteros: izq y der del punto i, izq y der del i + 1
            const int columns = TrackBuilder.AsphaltColumns;
            for (int k = 0; k + 3 < uv2.Length; k += 4)
            {
                int i = k / 4 / columns, j = path.Wrap(i + 1), c = k / 4 % columns;
                float left = -w + width * c / columns, right = -w + width * (c + 1) / columns;
                uv2[k] = new Vector2(left - offset[i], braking[i]);
                uv2[k + 1] = new Vector2(right - offset[i], braking[i]);
                uv2[k + 2] = new Vector2(left - offset[j], braking[j]);
                uv2[k + 3] = new Vector2(right - offset[j], braking[j]);
            }
            mesh.uv2 = uv2;
        }

        /// <summary>Franja de tierra que se deshace en el pasto, a los dos lados del asfalto (sin collider).</summary>
        public static Mesh Verge(Transform trackRoot, TrackPath path, float width, Material material, GroundMesh ground = null)
        {
            var v = new List<Vector3>();
            var uv2 = new List<Vector2>();
            var t = new List<int>();
            float inner = width * 0.5f, edge = inner + TrackBuilder.CurbWidth, outer = edge + VergeWidth;
            // Dos cintas por lado (quiebre en el borde del piano, donde termina el peralte). UV2.x = cobertura
            float mid = 1.15f * (outer - edge) / (outer - inner);
            float[] offsets = { inner, edge, outer }, cover = { 1.15f, mid, 0f };
            foreach (float side in new[] { -1f, 1f })
                for (int band = 0; band < 2; band++)
                    for (int i = 0; i < path.Count; i++)
                    {
                        int j = path.Wrap(i + 1), k = v.Count;
                        int low = side < 0f ? band + 1 : band, high = side < 0f ? band : band + 1;
                        Vector3 up = Vector3.up * VergeY;
                        v.Add(path.At(i, side * offsets[low]) + up); v.Add(path.At(i, side * offsets[high]) + up);
                        v.Add(path.At(j, side * offsets[low]) + up); v.Add(path.At(j, side * offsets[high]) + up);
                        // Del piano para afuera se apoya en el piso (que sigue inclinado y se acerca al tramo vecino).
                        if (ground != null)
                            for (int q = k; q < v.Count; q++)
                                if (offsets[((q - k) % 2 == 0) ? low : high] > edge)
                                    v[q] = new Vector3(v[q].x, ground.Height(v[q].x, v[q].z) - 0.009f, v[q].z);
                        var first = new Vector2(cover[low], 0f);
                        var second = new Vector2(cover[high], 0f);
                        uv2.Add(first); uv2.Add(second); uv2.Add(first); uv2.Add(second);
                        t.Add(k); t.Add(k + 2); t.Add(k + 3);
                        t.Add(k); t.Add(k + 3); t.Add(k + 1);
                    }
            var mesh = new Mesh { name = "Verge", indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
            mesh.SetVertices(v);
            mesh.SetUVs(1, uv2);
            mesh.SetTriangles(t, 0);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            Visual(trackRoot, "Verge", mesh, material, shadows: false);
            return mesh;
        }

        /// <summary>
        /// Pinta los pianos con los dos colores que pide <paramref name="colors"/> para cada punto. La geometría es la misma
        /// del collider (TrackBuilder, con su relieve), así lo que se ve es lo que pisa la rueda.
        /// </summary>
        public static List<Mesh> Curbs(Transform trackRoot, TrackPath path, float width, System.Func<int, (Color, Color)> colors)
        {
            var kits = new Dictionary<Color, (List<Vector3> v, List<int> t)>();
            foreach (string name in new[] { "CurbRedLeft", "CurbWhiteLeft", "CurbRedRight", "CurbWhiteRight" })
            {
                Transform source = trackRoot.Find(name);
                if (source == null) continue;
                Mesh mesh = source.GetComponent<MeshFilter>().sharedMesh;
                Vector3[] points = mesh.vertices;
                Vector2[] uv = mesh.uv;                  // uv.y = distancia a lo largo / 4
                int[] triangles = mesh.triangles;
                var seen = new Dictionary<(Color, int), int>();
                for (int k = 0; k < triangles.Length; k += 3)
                {
                    float along = (uv[triangles[k]].y + uv[triangles[k + 1]].y + uv[triangles[k + 2]].y) * 4f / 3f;
                    int i = Mathf.Clamp(Mathf.FloorToInt(along / path.Step), 0, path.Count - 1);
                    (Color a, Color b) = colors(i);
                    Color color = Mathf.FloorToInt(i * path.Step / CurbStripe) % 2 == 0 ? a : b;
                    if (!kits.TryGetValue(color, out var kit)) kits[color] = kit = (new List<Vector3>(), new List<int>());
                    for (int c = 0; c < 3; c++)
                    {
                        int index = triangles[k + c];
                        if (!seen.TryGetValue((color, index), out int at))
                        {
                            seen[(color, index)] = at = kit.v.Count;
                            kit.v.Add(points[index]);
                        }
                        kit.t.Add(at);
                    }
                }
                Object.DestroyImmediate(source.GetComponent<MeshRenderer>());
                Object.DestroyImmediate(source.GetComponent<MeshFilter>(), false);
            }

            var meshes = new List<Mesh>();
            foreach (var pair in kits)
            {
                string hex = ColorUtility.ToHtmlStringRGB(pair.Key);
                var mesh = new Mesh { name = "Curb_" + hex, indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
                mesh.SetVertices(pair.Value.v);
                mesh.SetTriangles(pair.Value.t, 0);
                mesh.RecalculateNormals();
                mesh.RecalculateBounds();
                Material m = TestSceneBuilder.GetMaterial("Curb_" + hex, pair.Key);
                m.SetFloat("_Smoothness", 0.25f);
                Visual(trackRoot, mesh.name, mesh, m, shadows: false);
                meshes.Add(mesh);
            }
            return meshes;
        }

        private static float Ridge(float s) => 0.6f + 0.4f * Mathf.Abs(Mathf.Repeat(s / 0.5f, 1f) * 2f - 1f);

        private static void Visual(Transform root, string name, Mesh mesh, Material material, bool shadows)
        {
            var go = new GameObject(name);
            go.transform.SetParent(root, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var r = go.AddComponent<MeshRenderer>();
            r.sharedMaterial = material;
            if (!shadows) r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            go.isStatic = true;
        }
    }
}
