using HotLaps.Physics;
using UnityEngine;

namespace HotLaps.Vehicle
{
    /// <summary>
    /// Deforma los vértices de la cubierta (no los de la llanta): aplastada contra el piso, con el flanco abombado
    /// según lo que se aplasta y corrido hacia el costado según la fuerza lateral. Trabaja sobre una copia de la
    /// malla, así sombras y materiales del modelo siguen igual.
    /// </summary>
    public sealed class TireShape : MonoBehaviour
    {
        private const float LateralRate = 150000f;   // N/m, rigidez lateral de la carcasa (estimada)
        private const float Clearance = 0.002f;      // m sobre el plano del piso

        /// <summary>La malla sin deformar (para la repetición y el fantasma).</summary>
        public Mesh Original { get; private set; }

        private Mesh mesh;
        private Vector3[] rest, shaped;
        private int[] tire;                 // vértices de goma (radio mayor que la llanta)
        private float[] radius;             // m desde el eje, de cada vértice de goma
        private bool deformed;

        private MeshFilter filter;
        private Vector3 hub, axleLocal;     // centro y eje de la rueda en el espacio de la malla

        public static TireShape Add(Transform wheel, Transform car)
        {
            MeshFilter filter = wheel.GetComponentInChildren<MeshFilter>();
            if (filter == null || filter.sharedMesh == null || !filter.sharedMesh.isReadable) return null;
            var shape = filter.gameObject.AddComponent<TireShape>();
            shape.filter = filter;
            // En reposo el eje de la rueda es el X del auto; girando o doblando, en la malla no cambia
            shape.hub = filter.transform.InverseTransformPoint(wheel.position);
            shape.axleLocal = filter.transform.InverseTransformDirection(car.right);
            shape.Build();
            return shape;
        }

        private void Build()
        {
            if (mesh != null) Destroy(mesh);
            Original = filter.sharedMesh;
            mesh = Instantiate(Original);
            mesh.name = Original.name + " (goma)";
            mesh.MarkDynamic();
            filter.sharedMesh = mesh;
            rest = mesh.vertices;
            shaped = new Vector3[rest.Length];
            deformed = false;

            Vector3 axle = transform.TransformDirection(axleLocal);
            var indices = new System.Collections.Generic.List<int>();
            var radii = new System.Collections.Generic.List<float>();
            for (int i = 0; i < rest.Length; i++)
            {
                Vector3 d = transform.TransformVector(rest[i] - hub);
                float r = (d - axle * Vector3.Dot(d, axle)).magnitude;
                if (r <= CarSpecs.RimRadius) continue;
                indices.Add(i);
                radii.Add(r);
            }
            tire = indices.ToArray();
            radius = radii.ToArray();
        }

        /// <param name="center">Centro de la rueda (mundo, m).</param>
        /// <param name="right">Derecha del auto: hacia donde Fy es positiva.</param>
        public void Shape(Vector3 center, Vector3 right, bool grounded, Vector3 contact, Vector3 normal,
            float lateralForce, float deflection)
        {
            // CarDetails reemplaza la malla de la llanta al arrancar: se rearma sobre la nueva
            if (filter.sharedMesh != mesh) Build();
            if (!grounded)
            {
                if (deformed) mesh.vertices = rest;
                deformed = false;
                return;
            }
            // Todo en el espacio de la malla: la altura de un vértice sobre el plano del piso es d·g − plano,
            // con g = Mᵀ·normal, así no hay que pasar cada vértice al mundo
            Matrix4x4 toWorld = transform.localToWorldMatrix, toLocal = transform.worldToLocalMatrix;
            Matrix4x4 transposed = toWorld.transpose;
            Vector3 axle = Vector3.ProjectOnPlane(right, normal).normalized;
            Vector3 g = transposed.MultiplyVector(normal), sideways = transposed.MultiplyVector(axle);
            Vector3 up = toLocal.MultiplyVector(normal), across = toLocal.MultiplyVector(right);
            Vector3 outward = toLocal.MultiplyVector(axle);
            Vector3 c = toLocal.MultiplyPoint3x4(center);
            float plane = Vector3.Dot(contact - center, normal);
            float shift = Mathf.Clamp(lateralForce / LateralRate, -0.035f, 0.035f);
            float rim = CarSpecs.RimRadius, tread = CarSpecs.TireRadius;

            System.Array.Copy(rest, shaped, rest.Length);
            for (int k = 0; k < tire.Length; k++)
            {
                Vector3 v = rest[tire[k]];
                Vector3 d = v - c;
                float low = -Vector3.Dot(d, g) / radius[k];   // 1 = abajo de todo
                if (low < 0.4f) continue;                     // arriba no se deforma
                float weight = low * low * low * low;
                float along = Mathf.Clamp01((radius[k] - rim) / (tread - rim));   // 0 en la llanta, 1 en la banda
                // La banda se corre con la fuerza lateral; el flanco, además, se abomba a media altura
                v += across * (shift * weight * along);
                float side = Vector3.Dot(d, sideways) < 0f ? -1f : 1f;
                v += outward * (side * deflection * 0.9f * weight * Mathf.Sin(Mathf.PI * along));
                float height = Vector3.Dot(v - c, g) - plane;
                if (height < Clearance) v += up * (Clearance - height);
                shaped[tire[k]] = v;
            }
            // La deformación son milímetros hacia adentro: los límites de la malla no cambian y no hace falta recalcularlos
            mesh.SetVertices(shaped, 0, shaped.Length,
                UnityEngine.Rendering.MeshUpdateFlags.DontRecalculateBounds | UnityEngine.Rendering.MeshUpdateFlags.DontValidateIndices);
            deformed = true;
        }

        private void OnDestroy()
        {
            if (mesh != null) Destroy(mesh);
        }
    }
}
