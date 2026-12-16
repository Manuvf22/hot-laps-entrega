using System.Collections;
using System.Collections.Generic;
using System.IO;
using HotLaps.Vehicle;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace HotLaps.Tests
{
    /// <summary>
    /// Cada cámara, mirando adelante y atrás: se ve algo más que cielo, el plano cercano no toca ninguna malla del
    /// auto y las exteriores no quedan metidas dentro de la carrocería.
    /// </summary>
    public class CameraViewsPlayModeTests
    {
        private const int Width = 320, Height = 180;

        [UnitySetUp]
        public IEnumerator SetUp()
        {
            UserData.Isolate(Path.Combine(Application.temporaryCachePath, "camera-views"));
            yield return null;
        }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            yield return SceneManager.LoadSceneAsync("Menu");
            GameSettings.CarId = "mx5";   // el auto elegido es estático: no dejarlo cambiado para los tests que siguen
            UserData.Restore();
        }

        [UnityTest, Timeout(600000)]
        public IEnumerator EveryCameraSeesAndStaysClear([Values("mx5", "e30")] string id)
        {
            GameSettings.CarId = id;
            yield return SceneManager.LoadSceneAsync("Circuit");
            yield return null;
            yield return null;
            var car = Object.FindFirstObjectByType<CarController>();
            var rig = Object.FindFirstObjectByType<CameraRig>();
            Object.FindFirstObjectByType<HotLaps.Track.Pits>().Exit();
            car.UseExternalControls = true;
            car.ExternalControls = new CarControls { Handbrake = 1f };
            yield return new WaitForSeconds(1.5f);
            var problems = new List<string>();

            foreach (CameraRig.Mode mode in CameraRig.Order)
                foreach (bool back in new[] { false, true })
                {
                    rig.Current = mode;
                    rig.ForceLookBack = back;
                    yield return new WaitForSeconds(0.5f);
                    var cam = rig.GetComponent<Camera>();
                    string view = $"{mode}{(back ? " atrás" : "")}";

                    float seen = NotSky(cam);
                    if (seen < 0.2f) problems.Add($"{view}: solo {seen:P0} de la imagen no es cielo");

                    var owners = new List<string>();   // de qué pieza es cada triángulo, para el mensaje
                    List<Vector3> triangles = CarTriangles(car, owners);
                    Vector3 eye = cam.transform.position;
                    // Distancia del ojo a la esquina del plano cercano
                    float tan = Mathf.Tan(cam.fieldOfView * 0.5f * Mathf.Deg2Rad);
                    float corner = cam.nearClipPlane * Mathf.Sqrt(1f + tan * tan * (1f + (16f / 9f) * (16f / 9f)));
                    float nearest = float.MaxValue;
                    int closest = 0;
                    for (int i = 0; i < triangles.Count; i += 3)
                    {
                        float d = Distance(eye, triangles[i], triangles[i + 1], triangles[i + 2]);
                        if (d < nearest) { nearest = d; closest = i; }
                    }
                    if (nearest < corner) problems.Add($"{view}: el plano cercano ({corner:F3} m) toca el auto (a {nearest:F3} m: {owners[closest / 3]} en " +
                        $"{car.transform.InverseTransformPoint((triangles[closest] + triangles[closest + 1] + triangles[closest + 2]) / 3f):F3}, " +
                        $"ojo en {car.transform.InverseTransformPoint(eye):F3})");

                    if (!rig.IsInside && Enclosed(eye, triangles) > 0.5f) problems.Add($"{view}: dentro de la carrocería");
                }
            rig.ForceLookBack = false;
            Assert.IsEmpty(problems, string.Join("\n", problems));
        }

        /// <summary>Fracción de la imagen que no es el fondo (el cielo se reemplaza por magenta).</summary>
        private static float NotSky(Camera cam)
        {
            var flags = cam.clearFlags;
            var background = cam.backgroundColor;
            var texture = new RenderTexture(Width, Height, 24);
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = Color.magenta;
            cam.targetTexture = texture;
            cam.Render();
            var image = new Texture2D(Width, Height, TextureFormat.RGB24, false);
            RenderTexture.active = texture;
            image.ReadPixels(new Rect(0, 0, Width, Height), 0, 0);
            RenderTexture.active = null;
            cam.targetTexture = null;
            cam.clearFlags = flags;
            cam.backgroundColor = background;
            int count = 0;
            foreach (Color32 p in image.GetPixels32())
                if (!(p.r > 120 && p.b > 120 && p.g < p.r * 0.6f)) count++;
            Object.Destroy(image);
            texture.Release();
            return count / (float)(Width * Height);
        }

        /// <summary>Triángulos visibles del auto y del piloto, en el mundo.</summary>
        private static List<Vector3> CarTriangles(CarController car, List<string> owners)
        {
            var list = new List<Vector3>();
            foreach (Renderer r in car.GetComponentsInChildren<Renderer>())
            {
                if (!r.enabled) continue;
                Mesh mesh = null;
                Matrix4x4 toWorld = r.transform.localToWorldMatrix;
                if (r is SkinnedMeshRenderer skin)
                {
                    mesh = new Mesh();
                    skin.BakeMesh(mesh, false);
                    toWorld = Matrix4x4.TRS(r.transform.position, r.transform.rotation, Vector3.one);
                }
                else if (r is MeshRenderer && r.TryGetComponent(out MeshFilter filter)) mesh = filter.sharedMesh;
                if (mesh == null || !mesh.isReadable) continue;
                Vector3[] v = mesh.vertices;
                for (int sub = 0; sub < mesh.subMeshCount; sub++)
                {
                    int[] t = mesh.GetTriangles(sub);
                    foreach (int i in t) list.Add(toWorld.MultiplyPoint3x4(v[i]));
                    string material = sub < r.sharedMaterials.Length && r.sharedMaterials[sub] != null ? r.sharedMaterials[sub].name : "";
                    for (int i = 0; i < t.Length; i += 3) owners.Add($"{r.name}/{material}");
                }
                if (r is SkinnedMeshRenderer) Object.Destroy(mesh);
            }
            return list;
        }

        /// <summary>Fracción de 26 direcciones en las que hay carrocería: metido adentro, casi todas la encuentran.</summary>
        private static float Enclosed(Vector3 eye, List<Vector3> t)
        {
            int hit = 0, total = 0;
            for (int x = -1; x <= 1; x++)
                for (int y = -1; y <= 1; y++)
                    for (int z = -1; z <= 1; z++)
                    {
                        if (x == 0 && y == 0 && z == 0) continue;
                        total++;
                        var ray = new Ray(eye, new Vector3(x, y, z).normalized);
                        for (int i = 0; i < t.Count; i += 3)
                            if (Hits(ray, t[i], t[i + 1], t[i + 2], 3f)) { hit++; break; }
                    }
            return hit / (float)total;
        }

        // Möller–Trumbore
        private static bool Hits(Ray ray, Vector3 a, Vector3 b, Vector3 c, float max)
        {
            Vector3 e1 = b - a, e2 = c - a, p = Vector3.Cross(ray.direction, e2);
            float det = Vector3.Dot(e1, p);
            if (Mathf.Abs(det) < 1e-9f) return false;
            Vector3 s = ray.origin - a, q = Vector3.Cross(s, e1);
            float u = Vector3.Dot(s, p) / det, v = Vector3.Dot(ray.direction, q) / det, d = Vector3.Dot(e2, q) / det;
            return u >= 0f && v >= 0f && u + v <= 1f && d > 0f && d < max;
        }

        /// <summary>Distancia de un punto a un triángulo.</summary>
        private static float Distance(Vector3 p, Vector3 a, Vector3 b, Vector3 c)
        {
            Vector3 n = Vector3.Cross(b - a, c - a);
            if (n.sqrMagnitude > 1e-14f
                && Vector3.Dot(Vector3.Cross(b - a, p - a), n) >= 0f
                && Vector3.Dot(Vector3.Cross(c - b, p - b), n) >= 0f
                && Vector3.Dot(Vector3.Cross(a - c, p - c), n) >= 0f)
                return Mathf.Abs(Vector3.Dot(p - a, n)) / n.magnitude;   // n.normalized anula los triángulos finitos
            return Mathf.Min(Segment(p, a, b), Mathf.Min(Segment(p, b, c), Segment(p, c, a)));
        }

        private static float Segment(Vector3 p, Vector3 a, Vector3 b)
        {
            Vector3 ab = b - a;
            float t = Mathf.Clamp01(Vector3.Dot(p - a, ab) / Mathf.Max(ab.sqrMagnitude, 1e-12f));
            return Vector3.Distance(p, a + ab * t);
        }
    }
}
