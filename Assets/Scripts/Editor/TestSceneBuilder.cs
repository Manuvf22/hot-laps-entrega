using HotLaps.Track;
using HotLaps.UI;
using HotLaps.Vehicle;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.UIElements;

namespace HotLaps.EditorTools
{
    /// <summary>
    /// HotLaps/Construir escena de prueba: plano de 1 km con rampa del 10 %, franja de pasto,
    /// slalom, círculos de R30 y R15, cambio de carril y HUD.
    /// Rehace la escena desde cero cada vez, así nunca duplica objetos.
    /// </summary>
    public static class TestSceneBuilder
    {
        public const string ScenePath = "Assets/Scenes/TestDrive.unity";
        private const string MaterialFolder = "Assets/Materials";

        [MenuItem("HotLaps/Construir escena de prueba")]
        public static void Build()
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            Material asphalt = GetMaterial("Asphalt", new Color(0.25f, 0.25f, 0.27f));
            Material grass = GetMaterial("Grass", new Color(0.22f, 0.45f, 0.18f));
            Material ramp = GetMaterial("Ramp", new Color(0.45f, 0.42f, 0.38f));

            var lightGo = new GameObject("Directional Light");
            var light = lightGo.AddComponent<Light>();
            light.type = LightType.Directional;
            light.intensity = 1.2f;
            light.shadows = LightShadows.Soft;
            lightGo.transform.rotation = Quaternion.Euler(50f, -30f, 0f);
            RenderSettings.ambientMode = AmbientMode.Trilight;

            // Plano de 1 km × 1 km (Plane de Unity mide 10 m).
            GameObject ground = GameObject.CreatePrimitive(PrimitiveType.Plane);
            ground.name = "Ground";
            ground.transform.localScale = new Vector3(100f, 1f, 100f);
            ground.GetComponent<Renderer>().sharedMaterial = asphalt;
            ground.AddComponent<Surface>().Type = SurfaceType.Asphalt;

            // Franja de pasto de 20 m de ancho a lo largo de todo el plano.
            GameObject strip = Box("GrassStrip", new Vector3(25f, 0.005f, 0f), Quaternion.identity,
                new Vector3(20f, 0.01f, 1000f), grass);
            strip.AddComponent<Surface>().Type = SurfaceType.Grass;

            BuildRamp(new Vector3(-30f, 0f, 40f), ramp);

            Material cone = GetMaterial("Cone", new Color(1f, 0.45f, 0.05f));
            BuildSlalom(cone);
            BuildCircle("SkidpadR30", new Vector3(100f, 0f, 60f), 30f, cone);
            BuildCircle("CircleR15", new Vector3(100f, 0f, -60f), 15f, cone);
            BuildLaneChange(new Vector3(-100f, 0f, 0f), cone);

            Vector3 spawn = new Vector3(0f, 0f, -20f);
            CarController car = CreateCar(spawn, Quaternion.identity);

            var camGo = new GameObject("Main Camera") { tag = "MainCamera" };
            var cam = camGo.AddComponent<Camera>();
            cam.nearClipPlane = 0.3f;   // m: con 0,05 la precisión de profundidad lejos no alcanza y el piso parpadea
            cam.farClipPlane = 2000f;
            camGo.AddComponent<AudioListener>();
            camGo.transform.position = spawn + new Vector3(0f, 2f, -6f);
            camGo.AddComponent<CameraRig>().Target = car;

            AddUi(car);

            EditorSceneManager.SaveScene(scene, ScenePath);
            Debug.Log($"Escena de prueba guardada en {ScenePath}");
        }

        /// <summary>Rampa del 10 %: subida de 60 m, meseta de 20 m y bajada de 60 m (6 m de alto).</summary>
        private static void BuildRamp(Vector3 start, Material material)
        {
            const float length = 60f, width = 10f, thickness = 1f, flat = 20f;
            float angle = Mathf.Atan(0.10f) * Mathf.Rad2Deg;
            float height = length * 0.10f;
            float slopeLength = Mathf.Sqrt(length * length + height * height);

            var parent = new GameObject("Ramp10").transform;
            parent.position = start;

            // El centro de la cara superior queda a mitad de altura; la caja se baja medio espesor sobre su normal.
            Quaternion up = Quaternion.Euler(-angle, 0f, 0f);
            Vector3 upCenter = new Vector3(0f, height * 0.5f, length * 0.5f) - up * Vector3.up * (thickness * 0.5f);
            Box("RampUp", start + upCenter, up, new Vector3(width, thickness, slopeLength), material).transform.SetParent(parent, true);

            Vector3 flatCenter = new Vector3(0f, height - thickness * 0.5f, length + flat * 0.5f);
            Box("RampTop", start + flatCenter, Quaternion.identity, new Vector3(width, thickness, flat), material).transform.SetParent(parent, true);

            Quaternion down = Quaternion.Euler(angle, 0f, 0f);
            Vector3 downCenter = new Vector3(0f, height * 0.5f, length * 1.5f + flat) - down * Vector3.up * (thickness * 0.5f);
            Box("RampDown", start + downCenter, down, new Vector3(width, thickness, slopeLength), material).transform.SetParent(parent, true);
        }

        // ---------- Ejercicios para doblar (conos sin colisión: son referencias visuales) ----------

        /// <summary>Slalom delante del auto: 10 conos cada 20 m desde z = 40.</summary>
        private static void BuildSlalom(Material material)
        {
            Transform parent = new GameObject("Slalom").transform;
            for (int i = 0; i < 10; i++) Cone(parent, new Vector3(0f, 0f, 40f + 20f * i), material);
        }

        /// <summary>Círculo de radio R con un carril de 8 m: conos cada 15° en R − 4 y R + 4.</summary>
        private static void BuildCircle(string name, Vector3 center, float radius, Material material)
        {
            Transform parent = new GameObject(name).transform;
            for (int deg = 0; deg < 360; deg += 15)
            {
                float a = deg * Mathf.Deg2Rad;
                Vector3 dir = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
                Cone(parent, center + dir * (radius - 4f), material);
                Cone(parent, center + dir * (radius + 4f), material);
            }
        }

        /// <summary>Cambio de carril doble: carril de 3 m, desvío de 3,5 m a la izquierda y vuelta.</summary>
        private static void BuildLaneChange(Vector3 start, Material material)
        {
            Transform parent = new GameObject("LaneChange").transform;
            // (desplazamiento lateral, z inicial, z final) de cada tramo
            (float x, float z0, float z1)[] lanes = { (0f, 0f, 15f), (-3.5f, 30f, 41f), (0f, 54f, 66f) };
            foreach ((float x, float z0, float z1) in lanes)
            {
                for (float z = z0; z <= z1 + 0.01f; z += (z1 - z0) / 2f)
                {
                    Cone(parent, start + new Vector3(x - 1.5f, 0f, z), material);
                    Cone(parent, start + new Vector3(x + 1.5f, 0f, z), material);
                }
            }
        }

        private static void Cone(Transform parent, Vector3 groundPoint, Material material)
        {
            GameObject go = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            go.name = "Cone";
            Object.DestroyImmediate(go.GetComponent<Collider>());
            go.transform.SetParent(parent, false);
            go.transform.position = groundPoint + Vector3.up * 0.35f;
            go.transform.localScale = new Vector3(0.3f, 0.35f, 0.3f);
            go.GetComponent<Renderer>().sharedMaterial = material;
        }

        // ---------- HUD ----------

        private const string UiFolder = "Assets/UI";

        /// <summary>Boxes, HUD y panel de setup (UI Toolkit; el panel se dibuja encima).</summary>
        internal static void AddUi(CarController car)
        {
            var pitsGo = new GameObject("Pits");
            Pits pits = pitsGo.AddComponent<Pits>();
            pits.Car = car;

            var hudGo = new GameObject("HUD");
            hudGo.AddComponent<UIDocument>().panelSettings = GetPanelSettings();
            hudGo.AddComponent<CarHud>().Car = car;

            var panelGo = new GameObject("SetupPanel");
            var document = panelGo.AddComponent<UIDocument>();
            document.panelSettings = GetPanelSettings();
            document.sortingOrder = 1;
            SetupPanel panel = panelGo.AddComponent<SetupPanel>();
            panel.Car = car;
            panel.Pits = pits;
            AddPause(car);
        }

        /// <summary>Menú de pausa (Fase 9c), encima de todo.</summary>
        internal static void AddPause(CarController car)
        {
            var pauseGo = new GameObject("Pause");
            var doc = pauseGo.AddComponent<UIDocument>();
            doc.panelSettings = GetPanelSettings();
            doc.sortingOrder = 5;
            pauseGo.AddComponent<PauseMenu>().Car = car;
        }

        internal static PanelSettings GetPanelSettings()
        {
            if (!AssetDatabase.IsValidFolder(UiFolder)) AssetDatabase.CreateFolder("Assets", "UI");

            string themePath = $"{UiFolder}/HudTheme.tss";
            if (!System.IO.File.Exists(themePath))
            {
                System.IO.File.WriteAllText(themePath, "@import url(\"unity-theme://default\");\n");
                AssetDatabase.ImportAsset(themePath);
            }

            string path = $"{UiFolder}/HudPanelSettings.asset";
            var settings = AssetDatabase.LoadAssetAtPath<PanelSettings>(path);
            if (settings == null)
            {
                settings = ScriptableObject.CreateInstance<PanelSettings>();
                AssetDatabase.CreateAsset(settings, path);
            }
            settings.themeStyleSheet = AssetDatabase.LoadAssetAtPath<ThemeStyleSheet>(themePath);
            // Escala con la pantalla sobre 1920×1080, así se lee igual en un proyector.
            settings.scaleMode = PanelScaleMode.ScaleWithScreenSize;
            settings.referenceResolution = new Vector2Int(1920, 1080);
            settings.screenMatchMode = PanelScreenMatchMode.MatchWidthOrHeight;
            settings.match = 0.5f;
            EditorUtility.SetDirty(settings);
            AssetDatabase.SaveAssets();
            return settings;
        }

        private static GameObject Box(string name, Vector3 position, Quaternion rotation, Vector3 size, Material material)
        {
            GameObject go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = name;
            go.transform.SetPositionAndRotation(position, rotation);
            go.transform.localScale = size;
            go.GetComponent<Renderer>().sharedMaterial = material;
            return go;
        }

        /// <summary>Auto con el modelo de R8; si falta el FBX, con primitivas.</summary>
        internal static CarController CreateCar(Vector3 position, Quaternion rotation)
        {
            return CarController.CreateCar(position, rotation, CarModelImporter.LoadCarModel(),
                GetFrictionlessPhysicsMaterial(),
                GetMaterial("CarBody", new Color(0.75f, 0.08f, 0.08f)),
                GetMaterial("CarWheel", new Color(0.08f, 0.08f, 0.08f)),
                CarModelImporter.LoadE30Model());
        }

        internal static Material GetMaterial(string name, Color color)
        {
            EnsureFolder();
            string path = $"{MaterialFolder}/{name}.mat";
            var material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (material == null)
            {
                material = new Material(Shader.Find("Universal Render Pipeline/Lit"));
                AssetDatabase.CreateAsset(material, path);
            }
            material.SetColor("_BaseColor", color);
            EditorUtility.SetDirty(material);
            return material;
        }

        internal static PhysicsMaterial GetFrictionlessPhysicsMaterial()
        {
            EnsureFolder();
            string path = $"{MaterialFolder}/CarBody.physicMaterial";
            var material = AssetDatabase.LoadAssetAtPath<PhysicsMaterial>(path);
            if (material == null)
            {
                material = CarController.CreateFrictionlessMaterial();
                AssetDatabase.CreateAsset(material, path);
            }
            return material;
        }

        private static void EnsureFolder()
        {
            if (!AssetDatabase.IsValidFolder(MaterialFolder)) AssetDatabase.CreateFolder("Assets", "Materials");
        }
    }
}
