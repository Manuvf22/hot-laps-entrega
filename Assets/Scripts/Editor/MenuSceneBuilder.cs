using HotLaps.UI;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.UIElements;

namespace HotLaps.EditorTools
{
    /// <summary>
    /// HotLaps/Construir menú: escena Menu con el MX-5 en una plataforma que gira y el menú inicial.
    /// La deja primera en el build (Menu, Circuit, Validation). Rehace la escena desde cero cada vez.
    /// </summary>
    public static class MenuSceneBuilder
    {
        public const string ScenePath = "Assets/Scenes/Menu.unity";

        [MenuItem("HotLaps/Construir menú")]
        public static void Build()
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            var lightGo = new GameObject("Directional Light");
            var light = lightGo.AddComponent<Light>();
            light.type = LightType.Directional;
            light.intensity = 1.3f;
            light.shadows = LightShadows.Soft;
            lightGo.transform.rotation = Quaternion.Euler(40f, 150f, 0f);
            RenderSettings.ambientMode = AmbientMode.Flat;
            RenderSettings.ambientLight = new Color(0.32f, 0.32f, 0.36f);

            // Plataforma oscura donde gira el auto
            GameObject floor = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            floor.name = "Turntable";
            Object.DestroyImmediate(floor.GetComponent<Collider>());
            floor.transform.position = new Vector3(0f, -0.05f, 0f);
            floor.transform.localScale = new Vector3(7f, 0.05f, 7f);
            floor.GetComponent<Renderer>().sharedMaterial = TestSceneBuilder.GetMaterial("Turntable", new Color(0.08f, 0.08f, 0.09f));

            var showcase = new GameObject("Showcase").transform;
            // Fase 9i: un modelo por auto en la vitrina ("Model_<id>"); el menú deja visible el elegido
            GameObject model = CarModelImporter.LoadCarModel();
            if (model != null)
            {
                GameObject car = (GameObject)PrefabUtility.InstantiatePrefab(model);
                car.name = "Model_mx5";
                car.transform.SetParent(showcase, false);
            }
            GameObject e30Model = CarModelImporter.LoadE30Model();
            if (e30Model != null)
            {
                GameObject car = (GameObject)PrefabUtility.InstantiatePrefab(e30Model);
                car.name = "Model_e30";
                car.transform.SetParent(showcase, false);
                car.SetActive(false);
            }
            showcase.rotation = Quaternion.Euler(0f, 210f, 0f);

            // Cámara a la derecha del auto: el menú tapa la parte izquierda de la pantalla
            var camGo = new GameObject("Main Camera") { tag = "MainCamera" };
            var cam = camGo.AddComponent<Camera>();
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.09f, 0.09f, 0.11f);
            cam.fieldOfView = 35f;
            camGo.AddComponent<AudioListener>();
            camGo.transform.position = new Vector3(-2.2f, 1.7f, -6.2f);
            camGo.transform.LookAt(new Vector3(-1.4f, 0.5f, 0f));

            var uiGo = new GameObject("Menu");
            uiGo.AddComponent<UIDocument>().panelSettings = TestSceneBuilder.GetPanelSettings();
            uiGo.AddComponent<MenuScreen>().Showcase = showcase;

            EditorSceneManager.SaveScene(scene, ScenePath);
            EditorBuildSettings.scenes = new[]
            {
                new EditorBuildSettingsScene(ScenePath, true),
                new EditorBuildSettingsScene(CircuitSceneBuilder.ScenePath, true),
                new EditorBuildSettingsScene(ValidationSceneBuilder.ScenePath, true),
                new EditorBuildSettingsScene(CircuitSceneBuilder.LagunaScenePath, true)
            };
            Debug.Log($"Menú guardado en {ScenePath} y puesto primero en el build");
        }
    }
}
