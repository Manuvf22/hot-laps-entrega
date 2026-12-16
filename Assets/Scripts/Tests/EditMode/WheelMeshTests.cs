using HotLaps.EditorTools;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace HotLaps.Tests
{
    /// <summary>
    /// Llantas (bloque A del pulido): las normales tienen que seguir a la geometría y el brillo de la rueda, mirada de
    /// frente bajo una luz fija, no puede cambiar al girarla.
    /// </summary>
    public class WheelMeshTests
    {
        private const float BrightnessSwing = 0.05f;   // (máx − mín) / media a lo largo de una vuelta

        private static readonly string[] Wheels = { "Wheel_FL", "Wheel_FR", "Wheel_RL", "Wheel_RR" };

        private static Transform Find(GameObject model, string name)
        {
            foreach (Transform t in model.GetComponentsInChildren<Transform>(true))
                if (t.name == name) return t;
            return null;
        }

        [TestCase("Assets/Models/MX5/Materials")]
        [TestCase("Assets/Models/E30/Materials")]
        public void NormalMapsAreImportedAsNormalMaps(string folder)
        {
            foreach (string guid in AssetDatabase.FindAssets("t:Material", new[] { folder }))
            {
                var mat = AssetDatabase.LoadAssetAtPath<Material>(AssetDatabase.GUIDToAssetPath(guid));
                Texture map = mat.HasProperty("_BumpMap") ? mat.GetTexture("_BumpMap") : null;
                if (map == null) continue;
                var importer = (TextureImporter)AssetImporter.GetAtPath(AssetDatabase.GetAssetPath(map));
                Assert.AreEqual(TextureImporterType.NormalMap, importer.textureType, $"{mat.name}: {map.name}");
            }
        }

        [TestCase(CarModelImporter.ModelPath)]
        [TestCase(CarModelImporter.E30ModelPath)]
        public void WheelNormalsFollowTheGeometry(string path)
        {
            var model = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            foreach (string wheel in Wheels)
            {
                Mesh mesh = Find(model, wheel).GetComponent<MeshFilter>().sharedMesh;
                Vector3[] v = mesh.vertices, n = mesh.normals;
                int[] t = mesh.triangles;
                int corners = 0, wrong = 0;
                for (int i = 0; i < t.Length; i += 3)
                {
                    // En milímetros: Unity da por nulo un vector de menos de 1e-5
                    Vector3 face = Vector3.Cross((v[t[i + 1]] - v[t[i]]) * 1000f, (v[t[i + 2]] - v[t[i]]) * 1000f);
                    if (face.magnitude < 0.01f) continue;   // astilla sin área
                    for (int k = 0; k < 3; k++, corners++)
                        if (Vector3.Dot(n[t[i + k]], face.normalized) < 0.5f) wrong++;
                }
                Assert.Less(wrong, corners / 100, $"{wheel}: {wrong} de {corners} normales a más de 60° de su cara");
            }
        }

        [TestCase(CarModelImporter.ModelPath)]
        [TestCase(CarModelImporter.E30ModelPath)]
        public void WheelBrightnessDoesNotChangeWhileSpinning(string path)
        {
            var model = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            foreach (string wheel in new[] { "Wheel_FL", "Wheel_FR" })
            {
                float swing = Swing(model, wheel, out string detail);
                TestContext.WriteLine($"{path} {wheel}: variación {swing * 100f:0.0} % ({detail})");
                Debug.Log($"[rueda] {path} {wheel}: variación {swing * 100f:0.0} % ({detail})");
                Assert.Less(swing, BrightnessSwing, wheel + ": la rueda se aclara y oscurece al girar");
            }
        }

        /// <summary>La rueda sola en una escena aparte, con cámara ortográfica de costado y un sol fijo.</summary>
        private static float Swing(GameObject model, string wheel, out string detail)
        {
            Scene scene = EditorSceneManager.NewPreviewScene();
            var texture = new RenderTexture(256, 256, 24, RenderTextureFormat.ARGB32);
            var image = new Texture2D(256, 256, TextureFormat.RGBA32, false);
            try
            {
                Transform source = Find(model, wheel);
                var pivot = new GameObject("pivot");
                SceneManager.MoveGameObjectToScene(pivot, scene);
                var copy = Object.Instantiate(source.gameObject, pivot.transform);
                copy.transform.localPosition = Vector3.zero;
                copy.transform.localRotation = source.rotation;
                float outward = Mathf.Sign(source.position.x);

                var camera = new GameObject("camera").AddComponent<Camera>();
                SceneManager.MoveGameObjectToScene(camera.gameObject, scene);
                camera.scene = scene;
                camera.orthographic = true;
                camera.orthographicSize = 0.36f;
                camera.transform.SetPositionAndRotation(new Vector3(outward * 2f, 0f, 0f), Quaternion.Euler(0f, -90f * outward, 0f));
                camera.clearFlags = CameraClearFlags.SolidColor;
                camera.backgroundColor = new Color(1f, 0f, 1f);
                camera.targetTexture = texture;

                var sun = new GameObject("sun").AddComponent<Light>();
                SceneManager.MoveGameObjectToScene(sun.gameObject, scene);
                sun.type = LightType.Directional;
                sun.intensity = 1.5f;
                sun.transform.rotation = Quaternion.Euler(45f, -90f * outward + 30f, 0f);

                float min = float.MaxValue, max = 0f, total = 0f;
                const int steps = 24;
                for (int s = 0; s < steps; s++)
                {
                    pivot.transform.rotation = Quaternion.Euler(360f * s / steps, 0f, 0f);
                    camera.Render();
                    RenderTexture.active = texture;
                    image.ReadPixels(new Rect(0, 0, 256, 256), 0, 0);
                    RenderTexture.active = null;
                    float sum = 0f;
                    int count = 0;
                    foreach (Color32 c in image.GetPixels32())
                    {
                        if (c.r > 240 && c.g < 15 && c.b > 240) continue;   // fondo
                        sum += 0.2126f * c.r + 0.7152f * c.g + 0.0722f * c.b;
                        count++;
                    }
                    float mean = sum / Mathf.Max(1, count);
                    min = Mathf.Min(min, mean);
                    max = Mathf.Max(max, mean);
                    total += mean / steps;
                    Assert.Greater(count, 5000, "la rueda no se ve");
                }
                detail = $"mín {min:0.0}, máx {max:0.0}, media {total:0.0} de 255";
                return (max - min) / total;
            }
            finally
            {
                EditorSceneManager.ClosePreviewScene(scene);
                texture.Release();
                Object.DestroyImmediate(texture);
                Object.DestroyImmediate(image);
            }
        }
    }
}
