using System;
using System.Collections.Generic;
using HotLaps.Physics;
using UnityEngine;

namespace HotLaps.Track
{
    public struct TrackMaterials
    {
        public Material Asphalt, CurbRed, CurbWhite, Dirt, Grass, Barrier, Line, SplitLine;
    }

    /// <summary>
    /// Arma la geometría del circuito a partir de la línea central (R5): asfalto, pianos en las curvas,
    /// trampas de tierra donde lo pide la definición, pasto alrededor, barreras y líneas de meta e intermedios.
    /// Cada superficie lleva su collider y su componente Surface. Lo usan el menú del editor y los tests.
    /// </summary>
    public static class TrackBuilder
    {
        public const float CurbWidth = 1.2f;            // m
        public const int AsphaltColumns = 12;           // tiras del asfalto a lo ancho
        public const float CurbMinCurvature = 1f / 200f; // 1/m: hay piano donde el radio es menor que 200 m
        public const int CurbExtension = 8;             // puntos (≈ m) antes y después de la curva
        public const float StripeLength = 2f;           // m, franjas rojo/blanco
        public const float DirtWidth = 14f;             // m después del piano
        public const float BarrierOffset = 26f;         // m desde el centro, del lado exterior (izquierda en sentido horario)
        public const float BarrierHeight = 1.0f;        // m
        public const float BarrierClearance = 14f;      // m mínimos a cualquier punto de la línea central
        public const float GrassMargin = 250f;          // m alrededor del circuito

        // Alturas de los colliders (m). Las ruedas son rayos: un escalón de 6 mm en un paso de 5 ms son 1,2 m/s en el amortiguador,
        // así que entre superficies vecinas hay como mucho 1,5 mm.
        public const float AsphaltY = 0f, CurbY = 0f, DirtY = -0.0007f, GrassY = -0.0015f, LineY = 0.015f;
        public const float GrassVisualY = -0.03f; // m: el pasto se dibuja más abajo que su collider para no pelear con la tierra

        public const float GrassStripMax = 40f;          // m: tope del ancho libre a cada lado (circuitos con altura)

        /// <summary>Circuito propio desde su trazado (lo usan los tests de siempre).</summary>
        public static List<Mesh> Build(Transform root, TrackLayout layout, TrackPath path, TrackMaterials m)
            => Build(root, TrackCatalog.FromLayout(layout), path, m);

        /// <summary>
        /// Crea todo bajo root y devuelve las mallas generadas (el editor las guarda como assets). ground: el piso de los
        /// circuitos con relieve (con su relieve real); sin él se arma uno que solo sigue la pista.
        /// </summary>
        public static List<Mesh> Build(Transform root, TrackDefinition def, TrackPath path, TrackMaterials m, GroundMesh ground = null)
        {
            var meshes = new List<Mesh>();
            float half = def.Width * 0.5f;
            int n = path.Count;

            // Asfalto: cinta cerrada del ancho del circuito, partida a lo ancho en tiras de ~1 m. Con una sola, donde cambia
            // el peralte (Corkscrew: de +10 % a −10 %) los dos triángulos de 12 m hacían subir y bajar el centro 2 cm por metro.
            meshes.Add(AddSurface(root, "Asphalt", Strip(path, i => true, -half, half, AsphaltY, AsphaltColumns), m.Asphalt, SurfaceType.Asphalt));

            // Pianos: donde |κ| > 1/200, extendidos unos metros; franjas alternadas cada 2 m.
            bool[] curve = Dilate(path, i => Mathf.Abs(path.Curvature(i)) > CurbMinCurvature, CurbExtension);
            Func<int, bool> red = i => curve[i] && Mathf.FloorToInt(i * path.Step / StripeLength) % 2 == 0;
            Func<int, bool> white = i => curve[i] && !red(i);
            Kerb kerb = def.Id == TrackCatalog.LagunaSecaId ? Kerb.Teeth : Kerb.Rounded;
            float[] toStart = RunDistance(path, curve, -1), toEnd = RunDistance(path, curve, 1);
            // En el Corkscrew el auto baja apoyado en los topes: ahí los pianos quedan lisos (los dientes pegaban 4× la carga)
            float smoothFrom = def.Landmarks.TryGetValue("corkscrew", out float cork) ? cork - 20f : -1000f;
            float smoothTo = smoothFrom + 140f;
            Mesh KerbMesh(Func<int, bool> include, float side)
                => KerbStrip(path, include, half, side, kerb, toStart, toEnd, smoothFrom, smoothTo);
            meshes.Add(AddSurface(root, "CurbRedLeft", KerbMesh(red, -1f), m.CurbRed, SurfaceType.Curb));
            meshes.Add(AddSurface(root, "CurbWhiteLeft", KerbMesh(white, -1f), m.CurbWhite, SurfaceType.Curb));
            meshes.Add(AddSurface(root, "CurbRedRight", KerbMesh(red, 1f), m.CurbRed, SurfaceType.Curb));
            meshes.Add(AddSurface(root, "CurbWhiteRight", KerbMesh(white, 1f), m.CurbWhite, SurfaceType.Curb));

            // Pasto y trampas de tierra. Con altura: una sola malla que sigue la pista (GroundMesh). Plano: caja en y = 0
            // y las trampas como cintas encima.
            float[] grassLeft = null, grassRight = null;
            if (def.FollowsTerrain)
            {
                grassLeft = FreeWidth(path, -1f);
                grassRight = FreeWidth(path, 1f);
                ground ??= new GroundMesh(def, path);
                meshes.AddRange(ground.Build(root, m.Grass, m.Dirt));
            }
            else
            {
                ground = null;
                bool[] dirtLeft = Dilate(path, i => def.IsDirt(i * path.Step, true), 15);
                bool[] dirtRight = Dilate(path, i => def.IsDirt(i * path.Step, false), 15);
                float d0 = half + CurbWidth, d1 = d0 + DirtWidth;
                meshes.Add(AddSurface(root, "DirtLeft", Strip(path, i => dirtLeft[i] && Fits(path, i, -d1), -d1, -d0, DirtY),
                    m.Dirt, SurfaceType.Dirt));
                meshes.Add(AddSurface(root, "DirtRight", Strip(path, i => dirtRight[i] && Fits(path, i, d1), d0, d1, DirtY),
                    m.Dirt, SurfaceType.Dirt));
                meshes.Add(AddGrass(root, path, m.Grass));
            }

            // Barreras, salvo donde el desplazamiento se pliega, queda cerca de otro tramo o fuera del pasto.
            if (def.BarrierLeft) meshes.Add(AddBarrier(root, "Barrier", path, -BarrierOffset, grassLeft, m.Barrier, ground));
            if (def.BarrierRight) meshes.Add(AddBarrier(root, def.BarrierLeft ? "BarrierRight" : "Barrier", path, BarrierOffset, grassRight, m.Barrier, ground));

            // Líneas de meta e intermedios (sin collider).
            meshes.Add(AddLine(root, "FinishLine", path, def.FinishDistance, 1.0f, def.Width, m.Line));
            meshes.Add(AddLine(root, "Split1Line", path, def.Split1Distance, 0.5f, def.Width, m.SplitLine));
            meshes.Add(AddLine(root, "Split2Line", path, def.Split2Distance, 0.5f, def.Width, m.SplitLine));
            return meshes;
        }

        private static Mesh AddBarrier(Transform root, string name, TrackPath path, float offset, float[] free, Material material,
            GroundMesh ground)
        {
            int n = path.Count;
            bool[] wall = new bool[n];
            for (int i = 0; i < n; i++)
            {
                Vector3 p = path.At(i, offset);
                wall[i] = Fits(path, i, offset) && ClearOfTrack(path, p, BarrierClearance)
                          && (free == null || free[i] >= Mathf.Abs(offset));
            }
            return AddWall(root, name, path, i => wall[i] && wall[path.Wrap(i + 1)], offset, material, ground);
        }

        /// <summary>
        /// Ancho libre de cada punto hacia un lado (signo −1 izquierda, +1 derecha): la mitad de la distancia en planta
        /// al tramo de pista más cercano de ese lado (separado más de 60 m por la pista), con tope GrassStripMax.
        /// Lo usan las barreras: no se ponen donde el hueco entre dos tramos es angosto.
        /// </summary>
        public static float[] FreeWidth(TrackPath path, float side)
        {
            int n = path.Count;
            var result = new float[n];
            int skip = Mathf.CeilToInt(60f / path.Step);
            for (int i = 0; i < n; i++)
            {
                Vector3 p = path.Point(i), r = path.Right(i) * side;
                float best = 2f * GrassStripMax;
                for (int j = 0; j < n; j += 2)
                {
                    int gap = Mathf.Abs(i - j);
                    if (Mathf.Min(gap, n - gap) < skip) continue;
                    Vector3 d = path.Point(j) - p;
                    d.y = 0f;
                    if (Vector3.Dot(d, r) <= 0f) continue;
                    best = Mathf.Min(best, d.magnitude);
                }
                float w = Mathf.Min(GrassStripMax, best * 0.5f - 1f);
                // Tampoco más allá de donde la franja se pliega sobre sí misma en una curva cerrada.
                while (w > 0f && !Fits(path, i, side * w)) w -= 1f;
                result[i] = Mathf.Max(0f, w);
            }
            return result;
        }

        public static TrackSegment SegmentAt(TrackLayout layout, float s)
        {
            float acc = 0f;
            foreach (TrackSegment seg in layout.Segments)
            {
                acc += seg.ArcLength;
                if (s < acc) return seg;
            }
            return layout.Segments[layout.Segments.Count - 1];
        }

        /// <summary>
        /// Un desplazamiento lateral o es válido si la curva no se pliega: el radio local escala con
        /// 1 − o·κ (o positivo a la derecha, κ positiva a la derecha); se pide que quede por encima de 0,3.
        /// </summary>
        internal static bool Fits(TrackPath path, int i, float offset) => 1f - offset * path.Curvature(i) > 0.3f;

        private static bool ClearOfTrack(TrackPath path, Vector3 p, float clearance)
        {
            float sq = clearance * clearance;
            for (int i = 0; i < path.Count; i++)
            {
                Vector3 d = path.Point(i) - p;
                if (d.x * d.x + d.z * d.z < sq) return false;
            }
            return true;
        }

        internal static bool[] Dilate(TrackPath path, Func<int, bool> predicate, int extension)
        {
            int n = path.Count;
            var raw = new bool[n];
            for (int i = 0; i < n; i++) raw[i] = predicate(i);
            var result = new bool[n];
            for (int i = 0; i < n; i++)
            {
                if (!raw[i]) continue;
                for (int k = -extension; k <= extension; k++) result[path.Wrap(i + k)] = true;
            }
            return result;
        }

        /// <summary>Cinta entre los desplazamientos a y b (a &lt; b); por cada tramo i → i+1, "columns" cuadriláteros a lo ancho.</summary>
        private static Mesh Strip(TrackPath path, Func<int, bool> include, float a, float b, float y, int columns = 1)
        {
            var v = new List<Vector3>();
            var uv = new List<Vector2>();
            var t = new List<int>();
            for (int i = 0; i < path.Count; i++)
            {
                if (!include(i)) continue;
                int j = path.Wrap(i + 1);
                Vector3 up = Vector3.up * y;
                float s0 = i * path.Step / 4f, s1 = (i + 1) * path.Step / 4f;
                for (int c = 0; c < columns; c++)
                {
                    int k = v.Count;
                    float u0 = c / (float)columns, u1 = (c + 1) / (float)columns;
                    float left = Mathf.Lerp(a, b, u0), right = Mathf.Lerp(a, b, u1);
                    v.Add(path.At(i, left) + up);
                    v.Add(path.At(i, right) + up);
                    v.Add(path.At(j, left) + up);
                    v.Add(path.At(j, right) + up);
                    uv.Add(new Vector2(u0, s0)); uv.Add(new Vector2(u1, s0)); uv.Add(new Vector2(u0, s1)); uv.Add(new Vector2(u1, s1));
                    // Horario visto desde arriba: izq0 → izq1 → der1, izq0 → der1 → der0.
                    t.Add(k); t.Add(k + 2); t.Add(k + 3);
                    t.Add(k); t.Add(k + 3); t.Add(k + 1);
                }
            }
            return MakeMesh(v, uv, t);
        }

        /// <summary>Metros de piano hasta donde termina, hacia atrás (dir −1) o hacia adelante (dir 1), por punto.</summary>
        private static float[] RunDistance(TrackPath path, bool[] curve, int dir)
        {
            var d = new float[path.Count];
            for (int i = 0; i < path.Count; i++)
            {
                int k = 0;
                while (k < path.Count && curve[path.Wrap(i + dir * (k + 1))]) k++;
                d[i] = k * path.Step;
            }
            return d;
        }

        /// <summary>Piano con relieve (KerbProfile): una fila cada cuarto de paso (crestas y valles) y cuatro columnas.</summary>
        private static Mesh KerbStrip(TrackPath path, Func<int, bool> include, float half, float side, Kerb kerb,
            float[] toStart, float[] toEnd, float smoothFrom, float smoothTo)
        {
            float[] across = { 0f, KerbProfile.Smoothed, KerbProfile.Smoothed + KerbProfile.Ramp,
                KerbProfile.Width - KerbProfile.Ramp, KerbProfile.Width };
            var v = new List<Vector3>();
            var uv = new List<Vector2>();
            var t = new List<int>();
            float quarter = KerbProfile.Pitch(kerb) / 4f;
            var samples = new List<float>();
            int columns = across.Length;
            for (int i = 0; i < path.Count; i++)
            {
                if (!include(i)) continue;
                int j = path.Wrap(i + 1), first = v.Count;
                float from = i * path.Step, to = (i + 1) * path.Step;
                samples.Clear();
                samples.Add(from);
                for (int q = Mathf.FloorToInt(from / quarter) + 1; q * quarter < to - 0.001f; q++) samples.Add(q * quarter);
                samples.Add(to);
                int rows = samples.Count - 1;
                foreach (float s in samples)
                {
                    float f = (s - from) / path.Step;
                    float end = Mathf.Min(toStart[i] + f * path.Step, toEnd[i] + (1f - f) * path.Step);
                    end = Mathf.Min(end, Mathf.Max(0f, Mathf.Max(smoothFrom - s, s - smoothTo)));
                    foreach (float a in across)
                    {
                        float offset = side * (half + a);
                        v.Add(Vector3.Lerp(path.At(i, offset), path.At(j, offset), f)
                              + Vector3.up * (CurbY + KerbProfile.Height(kerb, s, a, end)));
                        uv.Add(new Vector2(a / KerbProfile.Width, s / 4f));
                    }
                }
                for (int r = 0; r < rows; r++)
                    for (int c = 0; c < columns - 1; c++)
                    {
                        // near/far: columnas de izquierda a derecha, para que la cara mire hacia arriba
                        int near = first + r * columns + (side > 0f ? c : c + 1);
                        int far = first + r * columns + (side > 0f ? c + 1 : c);
                        int nextNear = near + columns, nextFar = far + columns;
                        t.Add(near); t.Add(nextNear); t.Add(nextFar);
                        t.Add(near); t.Add(nextFar); t.Add(far);
                    }
            }
            return MakeMesh(v, uv, t);
        }

        private static Mesh MakeMesh(List<Vector3> v, List<Vector2> uv, List<int> t)
        {
            var mesh = new Mesh { indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
            mesh.SetVertices(v);
            mesh.SetUVs(0, uv);
            mesh.SetTriangles(t, 0);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }

        private static Mesh AddSurface(Transform root, string name, Mesh mesh, Material material, SurfaceType type)
        {
            mesh.name = name;
            var go = new GameObject(name);
            go.transform.SetParent(root, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            go.AddComponent<MeshRenderer>().sharedMaterial = material;
            go.AddComponent<MeshCollider>().sharedMesh = mesh;
            go.AddComponent<Surface>().Type = type;
            return mesh;
        }

        private static Mesh AddGrass(Transform root, TrackPath path, Material material)
        {
            Vector3 min = Vector3.positiveInfinity, max = Vector3.negativeInfinity;
            for (int i = 0; i < path.Count; i++)
            {
                min = Vector3.Min(min, path.Point(i));
                max = Vector3.Max(max, path.Point(i));
            }
            min -= Vector3.one * GrassMargin;
            max += Vector3.one * GrassMargin;
            var v = new List<Vector3>
            {
                new Vector3(min.x, GrassVisualY, min.z), new Vector3(max.x, GrassVisualY, min.z),
                new Vector3(min.x, GrassVisualY, max.z), new Vector3(max.x, GrassVisualY, max.z)
            };
            var uv = new List<Vector2> { new Vector2(0, 0), new Vector2(1, 0), new Vector2(0, 1), new Vector2(1, 1) };
            var t = new List<int> { 0, 2, 3, 0, 3, 1 };
            Mesh mesh = MakeMesh(v, uv, t);
            mesh.name = "Grass";
            var go = new GameObject("Grass");
            go.transform.SetParent(root, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            go.AddComponent<MeshRenderer>().sharedMaterial = material;
            // Caja de 1 m de espesor con la cara de arriba en GrassY (un plano de dos triángulos enormes es inestable en PhysX).
            var box = go.AddComponent<BoxCollider>();
            box.center = new Vector3((min.x + max.x) * 0.5f, GrassY - 0.5f, (min.z + max.z) * 0.5f);
            box.size = new Vector3(max.x - min.x, 1f, max.z - min.z);
            go.AddComponent<Surface>().Type = SurfaceType.Grass;
            return mesh;
        }

        /// <summary>Pared vertical de doble cara sobre el desplazamiento dado.</summary>
        private static Mesh AddWall(Transform root, string name, TrackPath path, Func<int, bool> include, float offset, Material material,
            GroundMesh ground)
        {
            var v = new List<Vector3>();
            var uv = new List<Vector2>();
            var t = new List<int>();
            for (int i = 0; i < path.Count; i++)
            {
                if (!include(i)) continue;
                int j = path.Wrap(i + 1);
                Vector3 a = path.At(i, offset);
                Vector3 b = path.At(j, offset);
                if (ground != null)
                {
                    a.y = ground.Height(a.x, a.z);
                    b.y = ground.Height(b.x, b.z);
                }
                Vector3 h = Vector3.up * BarrierHeight;
                // u = distancia recorrida / 4 m: la textura de franjas se repite cada 4 m.
                float u0 = i * path.Step / 4f, u1 = u0 + path.Step / 4f;
                // Cada cara con sus propios vértices: si las dos caras los compartieran, las normales se anularían
                // y el muro se vería negro.
                for (int side = 0; side < 2; side++)
                {
                    int k = v.Count;
                    v.Add(a); v.Add(b); v.Add(a + h); v.Add(b + h);
                    uv.Add(new Vector2(u0, 0)); uv.Add(new Vector2(u1, 0)); uv.Add(new Vector2(u0, 1)); uv.Add(new Vector2(u1, 1));
                    if (side == 0) { t.Add(k); t.Add(k + 2); t.Add(k + 3); t.Add(k); t.Add(k + 3); t.Add(k + 1); }
                    else { t.Add(k); t.Add(k + 3); t.Add(k + 2); t.Add(k); t.Add(k + 1); t.Add(k + 3); }
                }
            }
            Mesh mesh = MakeMesh(v, uv, t);
            mesh.name = name;
            var go = new GameObject(name);
            go.transform.SetParent(root, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            go.AddComponent<MeshRenderer>().sharedMaterial = material;
            go.AddComponent<MeshCollider>().sharedMesh = mesh;
            return mesh;
        }

        private static Mesh AddLine(Transform root, string name, TrackPath path, float s, float length, float width, Material material)
        {
            float half = width * 0.5f;
            Vector3 c = path.PositionAt(s), f = path.ForwardAt(s);
            Vector3 r = Vector3.Cross(Vector3.up, f).normalized;
            Vector3 up = Vector3.up * LineY;
            var v = new List<Vector3>
            {
                c - r * half + up + Vector3.up * path.LateralHeightAt(s, -half),
                c + r * half + up + Vector3.up * path.LateralHeightAt(s, half),
                c - r * half + f * length + up + Vector3.up * path.LateralHeightAt(s + length, -half),
                c + r * half + f * length + up + Vector3.up * path.LateralHeightAt(s + length, half)
            };
            var uv = new List<Vector2> { new Vector2(0, 0), new Vector2(1, 0), new Vector2(0, 1), new Vector2(1, 1) };
            var t = new List<int> { 0, 2, 3, 0, 3, 1 };
            Mesh mesh = MakeMesh(v, uv, t);
            mesh.name = name;
            var go = new GameObject(name);
            go.transform.SetParent(root, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            go.AddComponent<MeshRenderer>().sharedMaterial = material;
            return mesh;
        }
    }
}
