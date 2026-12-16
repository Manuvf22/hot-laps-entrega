using System.Collections.Generic;
using HotLaps.Logging;
using HotLaps.Track;
using HotLaps.UI;
using HotLaps.Vehicle;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Splines;
using UnityEngine.UIElements;

namespace HotLaps.EditorTools
{
    /// <summary>
    /// HotLaps/Construir circuito: arma Assets/Scenes/Circuit.unity desde cero (R5).
    /// HotLaps/Construir Laguna Seca: lo mismo con el circuito extra en Assets/Scenes/LagunaSeca.unity.
    /// Rehace la escena y regenera las mallas cada vez, así nunca duplica objetos.
    /// </summary>
    public static class CircuitSceneBuilder
    {
        public const string ScenePath = "Assets/Scenes/Circuit.unity";
        public const string LagunaScenePath = "Assets/Scenes/LagunaSeca.unity";

        [MenuItem("HotLaps/Construir circuito")]
        public static void Build() => Build(TrackCatalog.Own, ScenePath, "Assets/Track");

        [MenuItem("HotLaps/Construir Laguna Seca")]
        public static void BuildLagunaSeca()
        {
            Build(TrackCatalog.Get(TrackCatalog.LagunaSecaId), LagunaScenePath, "Assets/Track/LagunaSeca");
            // Que entre en el build sin depender de volver a armar el menú.
            var scenes = new List<EditorBuildSettingsScene>(EditorBuildSettings.scenes);
            if (!scenes.Exists(s => s.path == LagunaScenePath)) scenes.Add(new EditorBuildSettingsScene(LagunaScenePath, true));
            EditorBuildSettings.scenes = scenes.ToArray();
        }

        public static void Build(TrackDefinition def, string scenePath, string meshFolder)
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            EnsureDecalMaterial();
            bool own = def.Id == TrackCatalog.OwnId;
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            var lightGo = new GameObject("Directional Light");
            var light = lightGo.AddComponent<Light>();
            light.type = LightType.Directional;
            light.intensity = 1.2f;
            light.shadows = LightShadows.Soft;
            RenderSettings.ambientMode = AmbientMode.Trilight;

            TrackPath path = def.Path;

            // El spline queda en la escena para verlo y editarlo con las herramientas de Splines (solo referencia).
            if (def.Spline != null)
            {
                var splineGo = new GameObject("TrackSpline");
                splineGo.AddComponent<SplineContainer>().Spline = def.Spline;
            }

            CircuitDecoration.ConfigureImports();
            TrackSurfaces.ConfigureImports();
            TrackSurfaces.Sky(own, lightGo.transform);
            Material grass = own ? TrackSurfaces.OwnGround(false) : LagunaEnvironment.GroundMaterial();
            var materials = new TrackMaterials
            {
                Asphalt = TrackSurfaces.Asphalt(own),
                CurbRed = TestSceneBuilder.GetMaterial("CurbRed", new Color(0.8f, 0.05f, 0.05f)),
                CurbWhite = TestSceneBuilder.GetMaterial("CurbWhite", new Color(0.95f, 0.95f, 0.95f)),
                Dirt = TrackSurfaces.Lit("TrackGravel", "Gravel", own ? new Color(0.70f, 0.63f, 0.54f) : new Color(0.90f, 0.80f, 0.62f),
                    new Vector2(TrackBuilder.DirtWidth / 3f, 4f / 3f), 0.05f),
                Grass = grass,
                Barrier = own ? CircuitDecoration.BarrierMaterial() : LagunaEnvironment.Concrete(),
                Line = TestSceneBuilder.GetMaterial("Line", Color.white),
                SplitLine = TestSceneBuilder.GetMaterial("SplitLine", new Color(1f, 0.8f, 0.1f)),
            };
            var trackRoot = new GameObject("Track").transform;
            // Laguna Seca trae su propio relieve (USGS 3DEP): sin el terreno base aproximado de TrackBuilder.
            GroundMesh ground = own ? null : LagunaEnvironment.CreateGround(def, path);
            List<Mesh> meshes = TrackBuilder.Build(trackRoot, def, path, materials, ground);
            TrackSurfaces.MarkRacingLine(trackRoot, path, def.Width);
            meshes.Add(TrackSurfaces.Verge(trackRoot, path, def.Width,
                own ? TrackSurfaces.OwnGround(true) : LagunaEnvironment.VergeMaterial(), ground));
            meshes.AddRange(TrackSurfaces.Curbs(trackRoot, path, def.Width, i => CurbColors(own, i * path.Step)));
            if (own)
            {
                meshes.Add(CircuitDecoration.FarGround(trackRoot, path, grass));
                meshes.AddRange(CircuitSigns.Build(def, path, null, null));
                SaveMeshes(meshes, meshFolder);
                CircuitDecoration.Place(path);
            }
            else
            {
                meshes.Add(CircuitDecoration.FarGround(trackRoot, path, LagunaEnvironment.FarMaterial(), LagunaEnvironment.LowestGround()));
                meshes.AddRange(LagunaEnvironment.Build(def, path));
                BrandingSwitch branding = Object.FindFirstObjectByType<BrandingSwitch>();
                meshes.AddRange(CircuitSigns.Build(def, path, branding.transform, branding.Real));
                branding.Apply();
                SaveMeshes(meshes, meshFolder);
            }

            (Vector3 spawn, Quaternion rotation) = TrackSession.StartPose(path, def.FinishDistance, 60f);
            CarController car = TestSceneBuilder.CreateCar(spawn, rotation);
            car.TireTemperature = true;

            var sessionGo = new GameObject("TrackSession");
            TrackSession session = sessionGo.AddComponent<TrackSession>();
            session.TrackId = def.Id;
            session.Car = car;
            SessionLogger logger = sessionGo.AddComponent<SessionLogger>();
            logger.Car = car;
            logger.Session = session;
            GhostCar ghost = sessionGo.AddComponent<GhostCar>();
            ghost.Car = car;
            ghost.Session = session;
            LapHistoryRecorder history = sessionGo.AddComponent<LapHistoryRecorder>();
            history.Car = car;
            history.Session = session;
            AutopilotDriver autopilot = sessionGo.AddComponent<AutopilotDriver>();   // F9: piloto de depuración
            autopilot.Car = car;
            autopilot.Session = session;
            RacingLineView racingLine = sessionGo.AddComponent<RacingLineView>();   // Fase 9f
            racingLine.Session = session;
            racingLine.Car = car;
            racingLine.Material = RacingLineMaterial();
            WeatherEffects weather = sessionGo.AddComponent<WeatherEffects>();
            weather.Car = car;
            weather.Sun = light;
            // Bruma con sol y post-procesado de cada pista (los cerros de Laguna están a 1–3 km)
            weather.SunnyHaze = own ? 0.0003f : 0.00035f;
            weather.HazeColor = own ? new Color(0.70f, 0.74f, 0.80f) : LagunaEnvironment.SkyHorizon;
            TrackLook look = sessionGo.AddComponent<TrackLook>();
            look.Contrast = own ? 8f : 12f;
            look.Saturation = own ? 6f : 4f;
            look.Temperature = own ? 0f : 6f;   // Laguna: luz cálida de la tarde de California
            look.PostExposure = own ? 0.1f : 0.2f;
            look.BloomThreshold = 1.4f;   // los HDRI traen el sol muy brillante
            look.BloomIntensity = own ? 0.15f : 0.2f;

            var camGo = new GameObject("Main Camera") { tag = "MainCamera" };
            var cam = camGo.AddComponent<Camera>();
            cam.nearClipPlane = 0.3f;   // m: con 0,05 la precisión de profundidad lejos no alcanza y el piso parpadea
            cam.farClipPlane = 3000f;
            camGo.AddComponent<AudioListener>();
            camGo.transform.position = spawn - rotation * Vector3.forward * 6f + Vector3.up * 2f;
            camGo.AddComponent<CameraRig>().Target = car;

            TestSceneBuilder.AddUi(car);
            SetupPanel setupPanel = Object.FindFirstObjectByType<SetupPanel>();
            setupPanel.Logger = logger;

            var resultsGo = new GameObject("Results");
            var resultsDoc = resultsGo.AddComponent<UIDocument>();
            resultsDoc.panelSettings = TestSceneBuilder.GetPanelSettings();
            resultsDoc.sortingOrder = 2;
            ResultsScreen results = resultsGo.AddComponent<ResultsScreen>();
            results.Logger = logger;
            setupPanel.Results = results;

            var replayGo = new GameObject("Replay");
            var replayDoc = replayGo.AddComponent<UIDocument>();
            replayDoc.panelSettings = TestSceneBuilder.GetPanelSettings();
            replayDoc.sortingOrder = 3;
            LapReplay replay = replayGo.AddComponent<LapReplay>();
            replay.Car = car;
            replay.Ghost = ghost;
            replay.Session = session;

            EditorSceneManager.SaveScene(scene, scenePath);
            Debug.Log($"{def.Name} guardado en {scenePath}: {path.Length:F0} m");
        }

        /// <summary>
        /// Colores de los pianos por curva. Laguna según las fotos (TrackData/LagunaSeca/visual.md): azul y blanco en
        /// T2, Corkscrew, Rainey (T9) y T11; rojo y blanco en el resto. El circuito propio usa amarillo y azul.
        /// </summary>
        public static (Color, Color) CurbColors(bool own, float s)
        {
            Color white = new Color(0.93f, 0.93f, 0.92f);
            if (own) return (new Color(0.95f, 0.72f, 0.05f), new Color(0.04f, 0.10f, 0.32f));
            bool blue = s > 500f && s < 740f || s > 2500f && s < 2950f || s > 3300f && s < 3460f;
            return (blue ? new Color(0.20f, 0.55f, 0.88f) : new Color(0.75f, 0.06f, 0.05f), white);
        }

        /// <summary>Guarda las mallas como assets (las reemplaza si ya estaban) para que la escena no las lleve adentro.</summary>
        private static void SaveMeshes(List<Mesh> meshes, string meshFolder)
        {
            if (!AssetDatabase.IsValidFolder("Assets/Track")) AssetDatabase.CreateFolder("Assets", "Track");
            if (!AssetDatabase.IsValidFolder(meshFolder))
                AssetDatabase.CreateFolder(System.IO.Path.GetDirectoryName(meshFolder).Replace('\\', '/'), System.IO.Path.GetFileName(meshFolder));
            // Las mallas de una generación anterior que ya no existen no quedan sueltas en la carpeta.
            var names = new HashSet<string>();
            foreach (Mesh mesh in meshes) names.Add(mesh.name);
            foreach (string guid in AssetDatabase.FindAssets("t:Mesh", new[] { meshFolder }))
            {
                string old = AssetDatabase.GUIDToAssetPath(guid);
                if (old.EndsWith(".asset") && System.IO.Path.GetDirectoryName(old).Replace('\\', '/') == meshFolder
                    && !names.Contains(System.IO.Path.GetFileNameWithoutExtension(old))) AssetDatabase.DeleteAsset(old);
            }
            foreach (Mesh mesh in meshes)
            {
                // Las texturas con relieve necesitan tangentes
                if (mesh.uv != null && mesh.uv.Length == mesh.vertexCount) mesh.RecalculateTangents();
                string meshPath = $"{meshFolder}/{mesh.name}.asset";
                AssetDatabase.DeleteAsset(meshPath);
                AssetDatabase.CreateAsset(mesh, meshPath);
            }
            AssetDatabase.SaveAssets();
        }
    
        private static void EnsureDecalMaterial()
        {
            const string path = "Assets/Resources/Decal.mat";
            if (AssetDatabase.LoadAssetAtPath<Material>(path) == null)
                AssetDatabase.CreateAsset(new Material(Shader.Find("HotLaps/Decal")), path);
        }

        /// <summary>
        /// Material de la cinta de la trazada: Unlit transparente de URP. Se guarda como asset para que el build
        /// incluya la variante transparente del shader.
        /// </summary>
        private static Material RacingLineMaterial()
        {
            const string path = "Assets/Materials/RacingLine.mat";
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (m == null)
            {
                m = new Material(Shader.Find("Universal Render Pipeline/Unlit"));
                AssetDatabase.CreateAsset(m, path);
            }
            m.SetFloat("_Surface", 1f);
            m.SetFloat("_Blend", 0f);
            m.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha);
            m.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
            m.SetFloat("_SrcBlendAlpha", (float)UnityEngine.Rendering.BlendMode.One);
            m.SetFloat("_DstBlendAlpha", (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
            m.SetFloat("_ZWrite", 0f);
            m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            m.SetOverrideTag("RenderType", "Transparent");
            // Antes que los demás transparentes (vidrios), para no pintarse encima de ellos
            m.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent - 100;
            m.SetColor("_BaseColor", Color.white);
            EditorUtility.SetDirty(m);
            return m;
        }
}
}
