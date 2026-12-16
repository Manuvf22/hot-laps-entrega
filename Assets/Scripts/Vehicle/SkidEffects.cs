using HotLaps.Physics;
using HotLaps.Track;
using UnityEngine;

namespace HotLaps.Vehicle
{
    /// <summary>
    /// Huellas de frenada y humo (Fase 9d), solo visual. Por rueda apoyada se mide v_s (DrivingIndicators.SlipSpeed):
    /// sobre MarkSlipSpeed deja una franja oscura en el piso, con opacidad creciente con v_s, y sobre SmokeSlipSpeed
    /// sale humo con una tasa proporcional al exceso. Las huellas viven en una malla común con un tope de tramos
    /// (los más viejos se reemplazan).
    /// </summary>
    public sealed class SkidEffects : MonoBehaviour
    {
        public CarController Car;
        public float MarkSlipSpeed = 2.5f;     // m/s: desde acá queda huella
        public float FullMarkSlipSpeed = 8f;   // m/s: huella con opacidad completa
        public float SmokeSlipSpeed = 4f;      // m/s: desde acá sale humo
        public float SmokePerSlip = 6f;        // partículas/s por cada m/s sobre el umbral
        public float MaxSmokeRate = 80f;       // partículas/s por rueda
        public float TireWidth = 0.185f;       // m (cubierta 185/60 R14)
        public float MinSegment = 0.15f;       // m entre puntos de la huella
        public int MaxSegments = 2000;

        private Mesh mesh;
        private Vector3[] vertices;
        private Color[] colors;
        private int next;              // próximo tramo a escribir (anillo)
        private Material markMaterial, smokeMaterial;
        private ParticleSystem[] smoke;
        private bool[] wasMarking;
        private Vector3[] lastLeft, lastRight;
        private float[] lastAlpha;
        private Vector3[] lastPoint;

        private void Start()
        {
            if (Car == null) Car = GetComponent<CarController>();
            int n = Car.Wheels.Length;
            wasMarking = new bool[n];
            lastLeft = new Vector3[n];
            lastRight = new Vector3[n];
            lastAlpha = new float[n];
            lastPoint = new Vector3[n];

            // Resources/Decal (shader HotLaps/Decal): así el build lo incluye. Respeta la profundidad, no escribe en ella.
            var decal = Resources.Load<Material>("Decal");
            markMaterial = new Material(decal);
            BuildMarkMesh();
            smokeMaterial = new Material(decal);
            smokeMaterial.SetTexture("_BaseMap", SoftDot());
            smoke = new ParticleSystem[n];
            for (int i = 0; i < n; i++) smoke[i] = BuildSmoke(Car.Wheels[i].Name);
        }

        private void BuildMarkMesh()
        {
            vertices = new Vector3[MaxSegments * 4];
            colors = new Color[MaxSegments * 4];
            var triangles = new int[MaxSegments * 6];
            for (int s = 0; s < MaxSegments; s++)
            {
                int v = s * 4, t = s * 6;
                triangles[t] = v; triangles[t + 1] = v + 2; triangles[t + 2] = v + 1;
                triangles[t + 3] = v + 1; triangles[t + 4] = v + 2; triangles[t + 5] = v + 3;
            }
            mesh = new Mesh { name = "SkidMarks", indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
            mesh.MarkDynamic();
            mesh.vertices = vertices;
            mesh.colors = colors;
            mesh.triangles = triangles;
            mesh.bounds = new Bounds(Vector3.zero, Vector3.one * 1e5f);

            var go = new GameObject("SkidMarks");   // en el mundo, no hijo del auto
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var r = go.AddComponent<MeshRenderer>();
            r.sharedMaterial = markMaterial;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.receiveShadows = false;
        }

        private void LateUpdate()
        {
            if (Car == null || mesh == null) return;
            bool changed = false;
            for (int i = 0; i < Car.Wheels.Length; i++)
            {
                WheelData w = Car.Wheels[i];
                float vs = w.Grounded ? DrivingIndicators.SlipSpeed(w.Tire.AngularVelocity, w.Vx, w.Vy) : 0f;
                bool onSolid = w.Grounded && w.Surface != SurfaceType.Grass && w.Surface != SurfaceType.Dirt;

                // Humo: tasa = (v_s − umbral)·SmokePerSlip, solo sobre asfalto o pianos
                var emission = smoke[i].emission;
                emission.rateOverTime = onSolid ? Mathf.Min(MaxSmokeRate, Mathf.Max(0f, vs - SmokeSlipSpeed) * SmokePerSlip) : 0f;
                smoke[i].transform.position = w.ContactPoint + w.Normal * 0.15f;

                bool marking = onSolid && vs > MarkSlipSpeed;
                if (!marking) { wasMarking[i] = false; continue; }
                float alpha = Mathf.InverseLerp(MarkSlipSpeed, FullMarkSlipSpeed, vs) * 0.8f + 0.2f;
                Vector3 center = w.ContactPoint + w.Normal * 0.01f;   // apenas sobre el piso; el shader además las acerca a la cámara
                Vector3 side = Vector3.Cross(w.Normal, (center - lastPoint[i]).sqrMagnitude > 1e-4f
                    ? (center - lastPoint[i]).normalized : w.Forward).normalized * (TireWidth * 0.5f);
                Vector3 left = center - side, right = center + side;
                if (!wasMarking[i])
                {
                    wasMarking[i] = true;
                    SetPoint(i, center, left, right, alpha);
                    continue;
                }
                if ((center - lastPoint[i]).sqrMagnitude < MinSegment * MinSegment) continue;
                AddSegment(lastLeft[i], lastRight[i], lastAlpha[i], left, right, alpha);
                SetPoint(i, center, left, right, alpha);
                changed = true;
            }
            if (changed)
            {
                mesh.vertices = vertices;
                mesh.colors = colors;
            }
        }

        private void SetPoint(int i, Vector3 center, Vector3 left, Vector3 right, float alpha)
        {
            lastPoint[i] = center;
            lastLeft[i] = left;
            lastRight[i] = right;
            lastAlpha[i] = alpha;
        }

        private void AddSegment(Vector3 l0, Vector3 r0, float a0, Vector3 l1, Vector3 r1, float a1)
        {
            int v = next * 4;
            vertices[v] = l0; vertices[v + 1] = r0; vertices[v + 2] = l1; vertices[v + 3] = r1;
            Color dark = new Color(0.04f, 0.04f, 0.04f, 0f);
            colors[v] = colors[v + 1] = new Color(dark.r, dark.g, dark.b, a0);
            colors[v + 2] = colors[v + 3] = new Color(dark.r, dark.g, dark.b, a1);
            next = (next + 1) % MaxSegments;
        }

        private ParticleSystem BuildSmoke(string wheel)
        {
            var go = new GameObject("Smoke" + wheel);
            go.transform.SetParent(transform, false);
            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.startLifetime = new ParticleSystem.MinMaxCurve(1.5f, 2.5f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.3f, 1.2f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.6f, 1.1f);
            main.startColor = new Color(0.85f, 0.85f, 0.85f, 0.35f);
            main.gravityModifier = -0.03f;   // sube despacio
            main.maxParticles = 400;
            var emission = ps.emission;
            emission.rateOverTime = 0f;
            var shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Sphere;
            shape.radius = 0.15f;
            var size = ps.sizeOverLifetime;
            size.enabled = true;
            size.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 0.6f, 1f, 2.5f));
            var color = ps.colorOverLifetime;
            color.enabled = true;
            var gradient = new Gradient();
            gradient.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                new[] { new GradientAlphaKey(0.8f, 0f), new GradientAlphaKey(0f, 1f) });
            color.color = gradient;
            var renderer = go.GetComponent<ParticleSystemRenderer>();
            renderer.sharedMaterial = smokeMaterial;
            ps.Play();
            return ps;
        }

        /// <summary>Textura de humo: alfa = (1 − r)² con r la distancia al centro (0..1).</summary>
        private static Texture2D SoftDot()
        {
            const int size = 64;
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                float r = Vector2.Distance(new Vector2(x + 0.5f, y + 0.5f), new Vector2(size, size) * 0.5f) / (size * 0.5f);
                float a = Mathf.Clamp01(1f - r);
                tex.SetPixel(x, y, new Color(1f, 1f, 1f, a * a));
            }
            tex.Apply();
            return tex;
        }

        private void OnDestroy()
        {
            if (mesh != null) Destroy(mesh);
            if (markMaterial != null) Destroy(markMaterial);
            if (smokeMaterial != null) Destroy(smokeMaterial);
        }
    }
}
