using HotLaps.Physics;
using HotLaps.Vehicle;
using UnityEngine;

namespace HotLaps.Track
{
    /// <summary>
    /// Cinta de la trazada recomendada (Fase 9f) pintada sobre el asfalto: verde acelerar, amarillo mantener,
    /// rojo frenar (más oscuro cuanto más fuerte la frenada). Los colores salen de <see cref="RacingLine"/> con el
    /// agarre de la pista del setup; no tiene collider y no toca la física. Fase 9h: delante del auto los colores son
    /// dinámicos y dependen de la velocidad con que se llega (ver <see cref="Recolor"/>).
    /// </summary>
    public sealed class RacingLineView : MonoBehaviour
    {
        public TrackSession Session;
        public CarController Car;
        public Material Material;
        public float Width = 0.9f;        // m
        public float Lift = 0.03f;        // m sobre el asfalto (las líneas de borde están a 0,015 m)
        public float SampleSpacing = 2f;  // m entre puntos de la cinta y píxeles de la textura
        public float ArrowSpacing = 3f;   // m entre flechas
        /// <summary>Vueltas válidas por debajo de TargetFactor·T* para pasar a "solo frenadas" (Fase 9g).</summary>
        public int LapsToGraduate = 3;
        public float TargetFactor = 1.15f;
        /// <summary>Metros delante del auto que se repintan según su velocidad, y cada cuánto (s).</summary>
        public float DynamicRange = 400f;
        public float FadeBehind = 3f;     // m visibles detrás del auto, desvanecidos
        public float FadeAhead = 60f;     // m del final de la cinta que se desvanecen
        /// <summary>Margen (m/s) alrededor de la velocidad recomendada que se pinta amarillo.</summary>
        public float HoldBand = 1.5f;
        private Color[] basePixels, livePixels;
        private int paintedFirst, paintedCount, replayIndex = -1;

        private static readonly Color AccelColor = new Color(0.10f, 0.85f, 0.30f, 0.55f);
        private static readonly Color HoldColor = new Color(1.00f, 0.82f, 0.10f, 0.60f);
        private static readonly Color LightBrake = new Color(1.00f, 0.40f, 0.25f, 0.75f);
        private static readonly Color HardBrake = new Color(0.55f, 0.00f, 0.02f, 0.85f);

        public RacingLine Line { get; private set; }
        /// <summary>Desplazamiento de la trazada respecto de la central en cada punto del TrackPath (m, + a la derecha).</summary>
        public float[] Offset { get; private set; }
        /// <summary>Curvatura de la trazada (1/m) en cada punto del TrackPath.</summary>
        public float[] LineCurvature { get; private set; }
        /// <summary>Vueltas válidas que ya bajaron del objetivo en esta sesión.</summary>
        public int FastLaps { get; private set; }

        /// <summary>Tiempo ideal del perfil: T* = Σ Δs / v (s).</summary>
        public float IdealLapTime
        {
            get
            {
                if (Line == null) return float.NaN;
                double sum = 0;
                for (int i = 0; i < Line.Count; i++) sum += Line.Step / Mathf.Max(Line.Speed[i], 1f);
                return (float)sum;
            }
        }
        private MeshRenderer view;
        private MeshFilter filter;
        private Mesh ribbon, arrows;
        private Texture2D colors;
        private float builtMu = -1f;
        private int builtMode = -1;

        private void Start()
        {
            if (Session == null) Session = FindFirstObjectByType<TrackSession>();
            if (Car == null) Car = FindFirstObjectByType<CarController>();
            if (Session == null || Session.Path == null) { enabled = false; return; }
            SolveLine(Session.Path, Session.Definition.Width);
            BuildMesh(Session.Path);
            if (Session.Timer != null) Session.Timer.LapCompleted += OnLap;
        }

        private void OnDestroy()
        {
            if (Session != null && Session.Timer != null) Session.Timer.LapCompleted -= OnLap;
        }

        /// <summary>
        /// Cuando el piloto ya va rápido (LapsToGraduate vueltas válidas por debajo de TargetFactor·T*), la trazada
        /// completa pasa a mostrar solo las frenadas.
        /// </summary>
        private void OnLap(LapResult lap)
        {
            if (!lap.Valid || !(lap.Time < TargetFactor * IdealLapTime)) return;
            FastLaps++;
            if (FastLaps < LapsToGraduate || GameSettings.RacingLineMode < 2) return;
            GameSettings.RacingLineMode = 1;
            var hud = FindFirstObjectByType<HotLaps.UI.CarHud>();
            if (hud != null) hud.Announce("Trazada: solo frenadas", $"{FastLaps} vueltas bajo {FormatTime(TargetFactor * IdealLapTime)}");
        }

        private static string FormatTime(float s)
        {
            int m = (int)(s / 60f);
            return m + ":" + (s - m * 60f).ToString("00.000", System.Globalization.CultureInfo.InvariantCulture);
        }

        private void Update()
        {
            int mode = GameSettings.RacingLineMode;
            float mu = Car != null && Car.Setup != null ? Car.Setup.ConditionFactor : 1f;
            view.enabled = mode > 0;
            filter.sharedMesh = mode == 2 ? ribbon : arrows;   // las frenadas solas también van con flechas
            if (mode != builtMode || !Mathf.Approximately(mu, builtMu)) Paint(mu, mode);
            if (mode > 0) Recolor(Session.Path, mode);
        }

        /// <summary>
        /// Solo se ve la cinta desde FadeBehind metros detrás del auto hasta DynamicRange adelante, y se desvanece en
        /// esos metros de atrás y en los últimos FadeAhead (en la repetición, alrededor del auto repetido).
        /// Colores según la velocidad actual v: la recomendada v_rec(s) ya es la más alta desde la que todavía se frena a
        /// tiempo (pasada hacia atrás con μ·g), así que si v &gt; v_rec(s) hay que estar frenando antes de llegar: rojo,
        /// más oscuro cuanto mayor el exceso (lleno con 25 m/s). Dentro de ±HoldBand: amarillo. Por debajo: verde.
        /// En la repetición van los colores fijos del perfil.
        /// </summary>
        private void Recolor(TrackPath path, int mode)
        {
            if (Line == null || basePixels == null || Car == null) return;
            int n = livePixels.Length;
            for (int k = 0; k < paintedCount; k++) livePixels[(paintedFirst + k) % n] = Color.clear;

            Transform replay = HotLaps.Track.LapReplay.ReplayCar;
            float carS = Session.Distance;
            if (replay != null) carS = path.Project(replay.position, replayIndex, replayIndex < 0 ? path.Count : 60, out _, out replayIndex);
            else replayIndex = -1;
            float v = Car.Speed;
            float spacing = path.Length / n;
            int first = Mathf.FloorToInt(path.WrapDistance(carS - FadeBehind) / spacing);
            int count = Mathf.Min(n, Mathf.CeilToInt((FadeBehind + DynamicRange) / spacing) + 1);
            for (int k = 0; k <= count; k++)
            {
                int j = (first + k) % n;
                float s = j * spacing;
                float ahead = path.DeltaDistance(carS, s);   // + adelante del auto
                float alpha = FadeAlpha(ahead, FadeBehind, DynamicRange, FadeAhead);
                if (alpha <= 0f) continue;
                Color color = basePixels[j];
                if (replay == null)
                {
                    int i = Mathf.Clamp(Mathf.RoundToInt(s / path.Step), 0, path.Count - 1);
                    float excess = v - Line.Speed[i];
                    color = excess > HoldBand ? Color.Lerp(LightBrake, HardBrake, Mathf.Clamp01(excess / 25f))
                        : excess > -HoldBand ? HoldColor : AccelColor;
                    if (mode == 1 && excess <= HoldBand) color.a = 0f;
                }
                color.a *= alpha;
                livePixels[j] = color;
            }
            paintedFirst = first;
            paintedCount = Mathf.Min(n, count + 1);
            colors.SetPixels(livePixels);
            colors.Apply();
        }

        /// <summary>Opacidad (0..1) a <paramref name="ahead"/> metros del auto: sube en los metros de atrás y baja al final.</summary>
        public static float FadeAlpha(float ahead, float behind, float range, float fadeAhead)
        {
            if (ahead < -behind || ahead > range) return 0f;
            if (ahead < 0f) return behind > 0f ? (ahead + behind) / behind : 1f;
            return fadeAhead > 0f ? Mathf.Clamp01((range - ahead) / fadeAhead) : 1f;
        }

        /// <summary>
        /// Chevrones apuntando en el sentido de marcha, uno cada ArrowSpacing m, apoyados en el asfalto. Cada uno toma un
        /// solo píxel de la textura de colores, así cambia de color y se desvanece igual que la cinta.
        /// </summary>
        private Mesh BuildArrows(TrackPath path, int pixels)
        {
            const float depth = 0.55f, thickness = 0.4f;   // m: largo de la punta y grosor del trazo
            float w = Width * 0.5f;
            Vector2[] shape =   // (a lo ancho, a lo largo)
            {
                new Vector2(-w, 0f), new Vector2(0f, depth), new Vector2(w, 0f),
                new Vector2(-w, thickness), new Vector2(0f, depth + thickness), new Vector2(w, thickness),
            };
            int count = Mathf.FloorToInt(path.Length / ArrowSpacing);
            var vertices = new Vector3[count * shape.Length];
            var uv = new Vector2[vertices.Length];
            var triangles = new int[count * 12];
            for (int a = 0; a < count; a++)
            {
                float s = a * path.Length / count;
                float u = (Mathf.RoundToInt(s / (path.Length / pixels)) % pixels + 0.5f) / pixels;
                int first = a * shape.Length;
                for (int k = 0; k < shape.Length; k++)
                {
                    float at = path.WrapDistance(s + shape[k].y);
                    Vector3 side = Vector3.Cross(Vector3.up, path.ForwardAt(at)).normalized;
                    Vector3 p = path.PositionAt(at) + side * (OffsetAt(path, at) + shape[k].x);
                    if (UnityEngine.Physics.Raycast(p + Vector3.up * 2f, Vector3.down, out RaycastHit hit, 4f, ~0, QueryTriggerInteraction.Ignore))
                        p = hit.point;
                    vertices[first + k] = p + Vector3.up * Lift;
                    uv[first + k] = new Vector2(u, 0.5f);
                }
                int[] quads = { 0, 3, 4, 0, 4, 1, 1, 4, 5, 1, 5, 2 };
                for (int k = 0; k < quads.Length; k++) triangles[a * 12 + k] = first + quads[k];
            }
            var mesh = new Mesh { name = "RacingArrows", indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
            mesh.vertices = vertices;
            mesh.uv = uv;
            mesh.triangles = triangles;
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }

        /// <summary>Recalcula el perfil con el agarre μ y los colores fijos, un píxel cada tramo de la cinta.</summary>
        private void Paint(float mu, int mode)
        {
            TrackPath path = Session.Path;
            builtMu = mu;
            builtMode = mode;
            Line = new RacingLine(LineCurvature, path.Step, mu);

            int n = colors.width;
            var px = new Color[n];
            for (int j = 0; j < n; j++)
            {
                int i = Mathf.Clamp(Mathf.RoundToInt(j * (path.Length / n) / path.Step), 0, path.Count - 1);
                Color c = Line.Phase[i] == LinePhase.Brake ? Color.Lerp(LightBrake, HardBrake, Line.BrakeStrength[i])
                    : Line.Phase[i] == LinePhase.Hold ? HoldColor : AccelColor;
                if (mode == 1 && Line.Phase[i] != LinePhase.Brake) c.a = 0f;
                px[j] = c;
            }
            basePixels = px;
            livePixels = new Color[n];
            paintedCount = 0;
            colors.SetPixels(livePixels);
            colors.Apply();
        }

        /// <summary>Trazada de mínima curvatura dentro del ancho de la pista y su curvatura.</summary>
        private void SolveLine(TrackPath path, float trackWidth)
        {
            int n = path.Count;
            var px = new float[n]; var pz = new float[n]; var rx = new float[n]; var rz = new float[n];
            for (int i = 0; i < n; i++)
            {
                Vector3 p = path.Point(i), r = path.Right(i);
                px[i] = p.x; pz[i] = p.z; rx[i] = r.x; rz[i] = r.z;
            }
            Offset = MinimumCurvature.Solve(px, pz, rx, rz, path.Step, trackWidth * 0.5f);
            var qx = new float[n]; var qz = new float[n];
            for (int i = 0; i < n; i++) { qx[i] = px[i] + Offset[i] * rx[i]; qz[i] = pz[i] + Offset[i] * rz[i]; }
            LineCurvature = MinimumCurvature.Curvature(qx, qz, Mathf.Max(1, Mathf.RoundToInt(3f / path.Step)));
        }

        /// <summary>Punto de la trazada a la distancia s de la central (interpola el desplazamiento).</summary>
        public float OffsetAt(TrackPath path, float s)
        {
            if (Offset == null) return 0f;
            float x = path.WrapDistance(s) / path.Step;
            int a = Mathf.FloorToInt(x);
            return Mathf.Lerp(Offset[path.Wrap(a)], Offset[path.Wrap(a + 1)], x - a);
        }

        private void BuildMesh(TrackPath path)
        {
            int n = Mathf.Max(8, Mathf.RoundToInt(path.Length / SampleSpacing));
            colors = new Texture2D(n, 1, TextureFormat.RGBA32, false)
            {
                name = "RacingLineColors", wrapMode = TextureWrapMode.Repeat, filterMode = FilterMode.Bilinear,
            };
            var vertices = new Vector3[2 * (n + 1)];
            var uv = new Vector2[vertices.Length];
            var triangles = new int[6 * n];
            for (int j = 0; j <= n; j++)
            {
                float s = path.WrapDistance(j * path.Length / n);
                Vector3 f = path.ForwardAt(s);
                Vector3 side = Vector3.Cross(Vector3.up, f).normalized;
                Vector3 p = path.PositionAt(s) + side * OffsetAt(path, s);
                // La pista puede tener peralte: se apoya la cinta sobre el asfalto que haya debajo.
                if (UnityEngine.Physics.Raycast(p + Vector3.up * 2f, Vector3.down, out RaycastHit hit, 4f, ~0, QueryTriggerInteraction.Ignore))
                    p = hit.point;
                p += Vector3.up * Lift;
                float offset = OffsetAt(path, s);
                Vector3 r = side * (Width * 0.5f) + Vector3.up
                    * (path.LateralHeightAt(s, offset + Width * 0.5f) - path.LateralHeightAt(s, offset));
                vertices[2 * j] = p - r;
                vertices[2 * j + 1] = p + r;
                // u en píxeles de la textura: centro del píxel j
                float u = (j + 0.5f) / n;
                uv[2 * j] = new Vector2(u, 0f);
                uv[2 * j + 1] = new Vector2(u, 1f);
                if (j == n) break;
                int a = 2 * j;
                triangles[6 * j] = a; triangles[6 * j + 1] = a + 2; triangles[6 * j + 2] = a + 1;
                triangles[6 * j + 3] = a + 1; triangles[6 * j + 4] = a + 2; triangles[6 * j + 5] = a + 3;
            }
            var mesh = new Mesh { name = "RacingLine", indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
            mesh.vertices = vertices;
            mesh.uv = uv;
            mesh.triangles = triangles;
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();

            ribbon = mesh;
            arrows = BuildArrows(path, n);
            var go = new GameObject("RacingLineRibbon");
            go.transform.SetParent(transform, false);
            filter = go.AddComponent<MeshFilter>();
            filter.sharedMesh = arrows;
            view = go.AddComponent<MeshRenderer>();
            view.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            view.receiveShadows = false;
            Material m = Material != null ? new Material(Material) : new Material(Shader.Find("Universal Render Pipeline/Unlit"));
            m.SetTexture("_BaseMap", colors);
            view.sharedMaterial = m;
        }
    }
}
