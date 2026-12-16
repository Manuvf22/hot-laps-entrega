using System.Collections.Generic;
using System.IO;
using HotLaps.Track;
using UnityEditor;
using UnityEngine;

namespace HotLaps.EditorTools
{
    /// <summary>
    /// Carteles de pista generados desde la TrackDefinition, así se reubican solos si cambia el trazado:
    /// frenada a 300/200/100/50 m de cada curva fuerte, número (y nombre) de cada curva, sectores y pórtico de meta.
    /// Ninguno tiene collider salvo las columnas del pórtico.
    /// </summary>
    public static class CircuitSigns
    {
        private const string AtlasPath = "Assets/Art/Signs/SignsAtlas.png";
        private const float Mu = 1.0f;            // coeficiente de agarre lateral supuesto para la velocidad de curva
        private const float G = 9.81f;            // m/s²
        private const float TopSpeed = 52f;       // m/s (~187 km/h, la máxima medida del MX-5)
        private const float Accel = 2.5f;         // m/s², aceleración media supuesta del MX-5 1.6 a media velocidad
        private const float Brake = 9f;           // m/s², frenada (~0,9 g)
        private const float StrongDrop = 30f / 3.6f;   // m/s: curva fuerte si la velocidad posible cae más que esto
        private const float NumberedDrop = 12f / 3.6f; // m/s: en el circuito propio se numeran las curvas que bajan esto
        private static readonly float[] BrakeMarks = { 300f, 200f, 100f, 50f };   // m antes del punto de giro

        /// <summary>Nombre del cartel de cada curva con nombre propio (clave = nombre del landmark).</summary>
        private static readonly Dictionary<string, string> CornerNames = new Dictionary<string, string>
        {
            ["T2"] = "ANDRETTI HAIRPIN", ["corkscrew"] = "CORKSCREW", ["T9"] = "RAINEY CURVE",
        };

        public struct Corner
        {
            public int Apex;          // índice de la línea central
            public float TurnIn;      // m: donde la curvatura pasa del 40 % de la del vértice
            public float VApex, VBefore;   // m/s
            public int Outside;       // −1 izquierda, +1 derecha
        }

        /// <summary>
        /// Curvas por la curvatura de la línea central. Velocidad máxima en curva: v = √(μ·g / |κ|) (m/s, κ en 1/m),
        /// con tope en la máxima del auto. Sobre eso, un perfil de velocidad de vuelta: hacia adelante
        /// v_i ≤ √(v_{i−1}² + 2·a·ds) y hacia atrás v_i ≤ √(v_{i+1}² + 2·b·ds) (MRUV con a = 2,5 y b = 9 m/s²).
        /// Cada mínimo local del perfil es un vértice; VBefore es el pico del perfil en los 400 m anteriores,
        /// así VBefore − VApex es lo que hay que frenar para esa curva.
        /// </summary>
        public static List<Corner> FindCorners(TrackPath path)
        {
            int n = path.Count;
            float step = path.Step;
            int win = Mathf.Max(1, Mathf.RoundToInt(10f / step));
            var k = new float[n];
            var v = new float[n];
            for (int i = 0; i < n; i++)
            {
                float sum = 0f;
                for (int j = -win; j <= win; j++) sum += path.Curvature(i + j);
                k[i] = sum / (2 * win + 1);
                v[i] = Mathf.Abs(k[i]) < 1e-6f ? TopSpeed : Mathf.Min(TopSpeed, Mathf.Sqrt(Mu * G / Mathf.Abs(k[i])));
            }
            // Perfil: dos vueltas en cada sentido para que el cierre del circuito quede resuelto.
            for (int pass = 0; pass < 2 * n; pass++)
            {
                int i = pass % n, prev = path.Wrap(i - 1);
                v[i] = Mathf.Min(v[i], Mathf.Sqrt(v[prev] * v[prev] + 2f * Accel * step));
            }
            for (int pass = 2 * n - 1; pass >= 0; pass--)
            {
                int i = pass % n, next = path.Wrap(i + 1);
                v[i] = Mathf.Min(v[i], Mathf.Sqrt(v[next] * v[next] + 2f * Brake * step));
            }
            int span = Mathf.RoundToInt(40f / step);
            var apexes = new List<int>();
            for (int i = 0; i < n; i++)
            {
                if (v[i] > TopSpeed - 1f) continue;
                bool min = true;
                for (int j = -span; j <= span && min; j++)
                    if (j != 0 && v[path.Wrap(i + j)] < v[i]) min = false;
                if (!min) continue;
                // Mínimos iguales seguidos (meseta): uno solo
                bool dup = false;
                foreach (int a in apexes) if (Mathf.Abs(path.DeltaDistance(a * step, i * step)) < 60f) dup = true;
                if (!dup) apexes.Add(i);
            }
            var corners = new List<Corner>();
            int back = Mathf.RoundToInt(250f / step), peak = Mathf.RoundToInt(400f / step);
            foreach (int a in apexes)
            {
                float before = v[a];
                for (int j = 1; j <= peak; j++) before = Mathf.Max(before, v[path.Wrap(a - j)]);
                int t = a;
                for (int j = 0; j < back && Mathf.Abs(k[path.Wrap(t - 1)]) > 0.4f * Mathf.Abs(k[a]); j++) t = path.Wrap(t - 1);
                // Hacia qué lado gira: el avance después del vértice comparado con la derecha de antes.
                Vector3 f = path.Forward(a + Mathf.RoundToInt(10f / step));
                bool right = Vector3.Dot(f, path.Right(a - Mathf.RoundToInt(10f / step))) > 0f;
                corners.Add(new Corner { Apex = a, TurnIn = t * step, VApex = v[a], VBefore = before, Outside = right ? -1 : 1 });
            }
            corners.Sort((x, y) => x.Apex.CompareTo(y.Apex));
            return corners;
        }

        public static List<Mesh> Build(TrackDefinition def, TrackPath path, Transform brandingRoot, Material brandingMaterial)
        {
            var atlas = Atlas(out Material signs);
            var kit = new MeshKit();
            var frames = new MeshKit();
            var gantry = new MeshKit();
            var brands = new MeshKit();
            float half = def.Width * 0.5f;
            float edge = half + TrackBuilder.CurbWidth;
            List<Corner> corners = FindCorners(path);

            // Frenada: del lado de afuera de cada curva fuerte, sin meterse en la curva anterior.
            float prevApex = float.NaN;
            int strong = 0;
            for (int c = 0; c < corners.Count; c++)
            {
                Corner cn = corners[c];
                Corner prev = corners[(c + corners.Count - 1) % corners.Count];
                prevApex = prev.Apex * path.Step;
                if (cn.VBefore - cn.VApex < StrongDrop) continue;
                strong++;
                foreach (float d in BrakeMarks)
                {
                    float s = cn.TurnIn - d;
                    if (path.DeltaDistance(prevApex + 30f, s) < 0f && corners.Count > 1) continue;
                    Sign(kit, frames, path, s, cn.Outside, edge + 2.5f, 1.3f, 1.3f, 0.5f, atlas["dist_" + d.ToString("0")]);
                }
            }

            // Números de curva: los landmarks T1…T11 (y 8A) si el circuito los trae; si no, numeración por orden.
            var numbered = new List<(float s, string label, int outside)>();
            bool hasLandmarks = def.Landmarks.ContainsKey("T2");
            if (hasLandmarks)
            {
                foreach (var kv in def.Landmarks)
                {
                    if (!kv.Key.StartsWith("T") || kv.Key.Length > 4) continue;
                    numbered.Add((kv.Value, kv.Key.Substring(1), OutsideNear(path, corners, kv.Value)));
                }
                // T1 no viene en los datos: es la curva más cerrada entre la meta y el T2.
                if (!def.Landmarks.ContainsKey("T1"))
                {
                    float t2 = def.Landmarks["T2"];
                    Corner best = default;
                    bool found = false;
                    foreach (Corner cn in corners)
                    {
                        float s = cn.Apex * path.Step;
                        if (path.DeltaDistance(def.FinishDistance, s) <= 0f || path.DeltaDistance(s, t2) <= 40f) continue;
                        if (!found || cn.VApex < best.VApex) { best = cn; found = true; }
                    }
                    if (found) numbered.Add((best.TurnIn, "1", best.Outside));
                }
            }
            else
            {
                var list = new List<Corner>();
                foreach (Corner cn in corners) if (cn.VBefore - cn.VApex >= NumberedDrop) list.Add(cn);
                list.Sort((a, b) => path.WrapDistance(a.Apex * path.Step - def.FinishDistance)
                    .CompareTo(path.WrapDistance(b.Apex * path.Step - def.FinishDistance)));
                for (int i = 0; i < list.Count && i < 20; i++) numbered.Add((list[i].TurnIn, (i + 1).ToString(), list[i].Outside));
            }
            foreach (var (s, label, outside) in numbered)
                if (atlas.TryGetValue("turn_" + label, out Rect r))
                    Sign(kit, frames, path, s, outside, edge + 4f, 1.6f, 1.6f, 0.9f, r);

            // Nombres propios, un poco antes del número y más alto.
            foreach (var kv in CornerNames)
            {
                if (!def.Landmarks.TryGetValue(kv.Key, out float s)) continue;
                Sign(kit, frames, path, s - 25f, OutsideNear(path, corners, s), edge + 6f, 6f, 1.5f, 2.2f, atlas["name_" + kv.Value]);
            }

            // Sectores: en cada línea de cronometraje, a la izquierda.
            Sign(kit, frames, path, def.FinishDistance + 8f, -1, edge + 3f, 3.2f, 0.8f, 1.4f, atlas["sector_1"]);
            Sign(kit, frames, path, def.Split1Distance, -1, edge + 3f, 3.2f, 0.8f, 1.4f, atlas["sector_2"]);
            Sign(kit, frames, path, def.Split2Distance, -1, edge + 3f, 3.2f, 0.8f, 1.4f, atlas["sector_3"]);

            // Pórtico de largada y llegada sobre la línea de meta.
            bool branded = brandingRoot != null;
            Gantry(gantry, kit, brands, path, def.FinishDistance, edge + 2.5f, branded, atlas);

            var root = new GameObject("Signs").transform;
            var meshes = new List<Mesh>
            {
                Emit(root, kit, def.Id + "_Signs", signs, false),
                Emit(root, frames, def.Id + "_SignFrames", LagunaEnvironment.Lit("BoardFrame", new Color(0.25f, 0.26f, 0.28f), 0.3f), false),
                Emit(root, gantry, def.Id + "_Gantry", LagunaEnvironment.Lit("GantrySteel", new Color(0.86f, 0.86f, 0.88f), 0.4f), true),
            };
            if (branded && brands.Count > 0)
                meshes.Add(Emit(brandingRoot, brands, def.Id + "_GantryBrands", brandingMaterial, false));
            Debug.Log($"{def.Name}: {corners.Count} curvas, {strong} fuertes con carteles de frenada, {numbered.Count} numeradas");
            return meshes;
        }

        private static int OutsideNear(TrackPath path, List<Corner> corners, float s)
        {
            int best = 1;
            float bestD = float.MaxValue;
            foreach (Corner cn in corners)
            {
                float d = Mathf.Abs(path.DeltaDistance(s, cn.Apex * path.Step));
                if (d < bestD) { bestD = d; best = cn.Outside; }
            }
            return best;
        }

        /// <summary>Cartel en el lado 'side' a 'offset' m del centro, mirando a los autos que llegan (un poco hacia la pista).</summary>
        private static void Sign(MeshKit kit, MeshKit frames, TrackPath path, float s, int side, float offset, float w, float h,
            float elevation, Rect uv)
        {
            s = path.WrapDistance(s);
            Vector3 f = path.ForwardAt(s);
            Vector3 right = Vector3.Cross(Vector3.up, f).normalized;
            Vector3 p = path.PositionAt(s) + right * side * offset + Vector3.up * (path.LateralHeightAt(s, side * offset) - 0.1f);
            Vector3 face = (-f - right * side * 0.3f).normalized;
            BrandingAtlas.Panel(kit, frames, p, face, w, h, uv.min, uv.max, elevation);
        }

        /// <summary>
        /// Pórtico: dos columnas de 7 m a ±'offset' y una viga reticulada de 1,4 m de alto. En Laguna Seca lleva
        /// WeatherTech de frente y Mazda de espalda (marcas reales); en el propio, el cartel HOT LAPS.
        /// Abajo de la viga, una franja a cuadros.
        /// </summary>
        private static void Gantry(MeshKit steel, MeshKit kit, MeshKit brands, TrackPath path, float s, float offset, bool branded,
            Dictionary<string, Rect> atlas)
        {
            s = path.WrapDistance(s);
            Vector3 f = path.ForwardAt(s);
            Vector3 right = Vector3.Cross(Vector3.up, f).normalized;
            Vector3 c = path.PositionAt(s);
            const float top = 7.4f, beamH = 1.4f;
            foreach (int side in new[] { -1, 1 })
                steel.Box(c + right * side * offset + Vector3.up * (top - 0.5f) * 0.5f,
                    new Vector3(0.4f, (top + 0.5f) * 0.5f, 0.4f), right, Vector3.up, f);
            Vector3 beamC = c + Vector3.up * (top - beamH * 0.5f);
            steel.Box(beamC, new Vector3(offset + 0.4f, beamH * 0.5f, 0.5f), right, Vector3.up, f, bottom: true);
            float w = Mathf.Min(2f * offset - 2f, 16f);
            for (int dir = -1; dir <= 1; dir += 2)
            {
                // Cara que mira a los autos que llegan (dir = −1, hacia atrás) y la que se ve al irse.
                Vector3 face = f * dir;
                Vector3 bottom = beamC + face * 0.52f + Vector3.down * beamH * 0.5f;
                if (branded)
                {
                    BrandingAtlas.TileUV(dir < 0 ? BrandingAtlas.WeatherTech : BrandingAtlas.Mazda, out Vector2 a, out Vector2 b);
                    BrandingAtlas.Panel(brands, null, bottom + Vector3.up * 0.1f, face, w, beamH - 0.2f, a, b, 0f, back: false);
                }
                else
                {
                    Rect r = atlas["gantry_HOT LAPS"];
                    BrandingAtlas.Panel(kit, null, bottom + Vector3.up * 0.1f, face, w, beamH - 0.2f, r.min, r.max, 0f, back: false);
                }
                Rect ch = atlas["checker"];
                // Dos filas de cuadros (la baldosa tiene 8 filas): de v mínimo a un cuarto de la altura.
                BrandingAtlas.Panel(kit, null, bottom + Vector3.down * 0.5f, face, 2f * offset, 0.5f, ch.min,
                    new Vector2(ch.xMax, ch.yMin + ch.height * 0.25f), 0f, back: false);
            }
        }

        private static Dictionary<string, Rect> Atlas(out Material material)
        {
            var json = JsonUtility.FromJson<AtlasJson>(File.ReadAllText(Path.ChangeExtension(AtlasPath, ".json")));
            var dict = new Dictionary<string, Rect>();
            for (int i = 0; i < json.names.Length; i++)
            {
                float[] r = json.rects;
                dict[json.names[i]] = Rect.MinMaxRect(r[4 * i], r[4 * i + 1], r[4 * i + 2], r[4 * i + 3]);
            }
            if (AssetImporter.GetAtPath(AtlasPath) is TextureImporter imp && imp.anisoLevel != 8)
            {
                imp.anisoLevel = 8;
                imp.wrapMode = TextureWrapMode.Clamp;
                imp.SaveAndReimport();
            }
            material = LagunaEnvironment.Lit("TrackSigns", Color.white, 0.2f);
            material.SetTexture("_BaseMap", AssetDatabase.LoadAssetAtPath<Texture2D>(AtlasPath));
            EditorUtility.SetDirty(material);
            return dict;
        }

        [System.Serializable] private class AtlasJson { public string[] names; public float[] rects; }

        private static Mesh Emit(Transform parent, MeshKit k, string name, Material material, bool collider)
        {
            Mesh mesh = k.ToMesh(name);
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var r = go.AddComponent<MeshRenderer>();
            r.sharedMaterial = material;
            if (collider && k.Count > 0) go.AddComponent<MeshCollider>().sharedMesh = mesh;
            go.isStatic = true;
            return mesh;
        }
    }
}
