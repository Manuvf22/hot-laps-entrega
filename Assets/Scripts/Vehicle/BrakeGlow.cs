using HotLaps.Physics;
using UnityEngine;

namespace HotLaps.Vehicle
{
    /// <summary>
    /// Discos al rojo (C8). Las ruedas de los modelos vienen en una sola malla, sin disco aparte:
    /// se dibuja un anillo detrás de la llanta que se enciende desde BrakeThermal.GlowFrom.
    /// </summary>
    [DefaultExecutionOrder(10)]   // después de CarVisual, que ubica las ruedas
    public sealed class BrakeGlow : MonoBehaviour
    {
        public const string MaterialPath = "BrakeGlow";
        private const float InnerRatio = 0.55f;    // radio interior / radio exterior del disco
        private const float Inset = 0.02f;         // m hacia adentro del plano medio de la rueda

        private static readonly int ColorId = Shader.PropertyToID("_BaseColor");
        private static readonly Color Dull = new Color(0.45f, 0.02f, 0f);
        private static readonly Color Bright = new Color(3f, 0.45f, 0.04f);   // HDR, para que tome el bloom

        private CarController car;
        private CarVisual visual;
        private MaterialPropertyBlock block;
        private readonly Renderer[] rings = new Renderer[4];

        /// <summary>Radio exterior del disco (m): MX-5 NA 1.6 235/231 mm de diámetro, M3 E30 280/282 mm.</summary>
        public static float DiscRadius(string carId, bool front) =>
            carId == "e30" ? (front ? 0.140f : 0.141f) : (front ? 0.1175f : 0.1155f);

        private void Start()
        {
            car = GetComponent<CarController>();
            visual = GetComponent<CarVisual>();
            var material = Resources.Load<Material>(MaterialPath);
            if (car == null || visual == null || material == null) { enabled = false; return; }

            block = new MaterialPropertyBlock();
            for (int i = 0; i < 4; i++)
            {
                float outer = DiscRadius(CarSpecs.Current.Id, i < 2);
                var go = new GameObject("BrakeGlow_" + i);
                go.transform.SetParent(transform, false);
                go.AddComponent<MeshFilter>().sharedMesh = Ring(outer * InnerRatio, outer, 40);
                var ring = go.AddComponent<MeshRenderer>();
                ring.sharedMaterial = material;
                ring.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                ring.receiveShadows = false;
                ring.enabled = false;
                rings[i] = ring;
            }
        }

        private void LateUpdate()
        {
            Transform[] wheels = { visual.WheelFL, visual.WheelFR, visual.WheelRL, visual.WheelRR };
            for (int i = 0; i < 4; i++)
            {
                WheelData w = car.Wheels[i];
                float glow = w == null ? 0f : BrakeThermal.GlowLevel(w.BrakeTemperature);
                rings[i].enabled = glow > 0f && wheels[i] != null;
                if (!rings[i].enabled) continue;

                float steer = w.Front ? car.SteerAngle * Mathf.Rad2Deg : 0f;
                Quaternion rotation = transform.rotation * Quaternion.Euler(0f, steer, 0f);
                Vector3 inward = rotation * Vector3.right * (-Mathf.Sign(w.LocalCenter.x) * Inset);
                rings[i].transform.SetPositionAndRotation(wheels[i].position + inward, rotation);
                block.SetColor(ColorId, Color.Lerp(Dull, Bright, glow));
                rings[i].SetPropertyBlock(block);
            }
        }

        /// <summary>Corona plana en el plano YZ, visible de los dos lados.</summary>
        private static Mesh Ring(float inner, float outer, int segments)
        {
            var vertices = new Vector3[(segments + 1) * 2];
            var triangles = new int[segments * 12];
            for (int s = 0; s <= segments; s++)
            {
                float a = 2f * Mathf.PI * s / segments;
                var dir = new Vector3(0f, Mathf.Cos(a), Mathf.Sin(a));
                vertices[2 * s] = dir * inner;
                vertices[2 * s + 1] = dir * outer;
            }
            for (int s = 0, t = 0; s < segments; s++)
            {
                int a = 2 * s, b = a + 1, c = a + 2, d = a + 3;
                int[] quad = { a, b, c, c, b, d, a, c, b, c, d, b };
                foreach (int index in quad) triangles[t++] = index;
            }
            var mesh = new Mesh { name = "BrakeRing", vertices = vertices, triangles = triangles };
            mesh.RecalculateBounds();
            return mesh;
        }
    }
}
