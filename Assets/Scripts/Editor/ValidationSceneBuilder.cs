using System.Collections.Generic;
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
    /// HotLaps/Construir escena de validación: aeródromo con una recta de 3 km, líneas, conos y carteles cada 100 m,
    /// hangares, mangas de viento y álamos, más el auto del juego, el HUD y el panel de validación.
    /// Todo lo lateral se repite cada Period: así RunwayLoop puede devolver el auto sin que se note.
    /// Rehace la escena desde cero cada vez, así nunca duplica objetos.
    /// </summary>
    public static class ValidationSceneBuilder
    {
        public const string ScenePath = "Assets/Scenes/Validation.unity";
        public const float StraightLength = 3000f;   // m, desde la línea de partida
        public const float StraightWidth = 30f;      // m
        public const float Overrun = 150f;           // m de pista detrás de la partida
        private const float Period = 500f;           // m: período de hangares, marcas y árboles
        private const float Far = StraightLength + 500f;

        [MenuItem("HotLaps/Construir escena de validación")]
        public static void Build()
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            var lightGo = new GameObject("Directional Light");
            var light = lightGo.AddComponent<Light>();
            light.type = LightType.Directional;
            light.intensity = 1.2f;
            light.shadows = LightShadows.Soft;
            // Mismas luces ambiente que un circuito de día (ahí las pone WeatherEffects)
            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = new Color(0.55f, 0.6f, 0.7f);
            RenderSettings.ambientEquatorColor = new Color(0.42f, 0.44f, 0.45f);
            RenderSettings.ambientGroundColor = new Color(0.25f, 0.25f, 0.22f);
            CircuitDecoration.ConfigureImports();
            TrackSurfaces.ConfigureImports();
            TrackSurfaces.Sky(true, lightGo.transform);
            RenderSettings.fogDensity = 0.0003f;
            RenderSettings.fogColor = new Color(0.70f, 0.74f, 0.80f);

            TrackLook look = new GameObject("Look").AddComponent<TrackLook>();
            look.Contrast = 8f;
            look.Saturation = 6f;
            look.PostExposure = 0.1f;
            look.BloomThreshold = 1.4f;
            look.BloomIntensity = 0.15f;

            var world = new GameObject("Aerodrome").transform;
            Ground(world);
            Markings(world);
            Cones(world);
            TextMesh[] signs = Signs(world);
            Buildings(world);
            Trees(world);

            var spawn = new Vector3(0f, 0f, -2f);
            CarController car = TestSceneBuilder.CreateCar(spawn, Quaternion.identity);

            var camGo = new GameObject("Main Camera") { tag = "MainCamera" };
            var cam = camGo.AddComponent<Camera>();
            cam.nearClipPlane = 0.3f;
            cam.farClipPlane = 3000f;
            camGo.AddComponent<AudioListener>();
            camGo.transform.position = spawn + new Vector3(0f, 2f, -6f);
            camGo.AddComponent<CameraRig>().Target = car;

            var hudGo = new GameObject("HUD");
            hudGo.AddComponent<UIDocument>().panelSettings = TestSceneBuilder.GetPanelSettings();
            hudGo.AddComponent<CarHud>().Car = car;

            var runGo = new GameObject("Validation");
            ValidationRun run = runGo.AddComponent<ValidationRun>();
            run.Car = car;
            RunwayLoop loop = runGo.AddComponent<RunwayLoop>();
            loop.Car = car;
            loop.Length = Period;
            loop.Signs = signs;
            run.Loop = loop;
            var doc = runGo.AddComponent<UIDocument>();
            doc.panelSettings = TestSceneBuilder.GetPanelSettings();
            doc.sortingOrder = 1;
            runGo.AddComponent<ValidationScreen>().Run = run;
            TestSceneBuilder.AddPause(car);

            EditorSceneManager.SaveScene(scene, ScenePath);
            Debug.Log($"Escena de validación guardada en {ScenePath}");
        }

        /// <summary>Asfalto de la recta y pasto alrededor, cada uno con su collider (si el auto se sale, sigue apoyado).</summary>
        private static void Ground(Transform world)
        {
            float half = StraightWidth * 0.5f, length = StraightLength + Overrun;
            var asphalt = new MeshKit();
            var far = new List<Vector2>();
            for (float z = -Overrun; z < StraightLength - 0.5f; z += 50f)
            {
                float next = Mathf.Min(z + 50f, StraightLength);
                asphalt.Quad(new Vector3(-half, 0f, z), new Vector3(-half, 0f, next), new Vector3(half, 0f, next), new Vector3(half, 0f, z));
            }
            Mesh mesh = asphalt.ToMesh("Runway");
            // UV2 del shader de asfalto: distancia a la trazada y frenada; lejos = sin goma ni marcas
            for (int i = 0; i < mesh.vertexCount; i++) far.Add(new Vector2(100f, 0f));
            mesh.SetUVs(1, far);
            Visual(world, "Runway", mesh, TrackSurfaces.Asphalt(false), true);

            var grass = new MeshKit();
            grass.Quad(new Vector3(-3000f, -0.02f, -3000f), new Vector3(-3000f, -0.02f, 6000f),
                new Vector3(3000f, -0.02f, 6000f), new Vector3(3000f, -0.02f, -3000f));
            Visual(world, "Grass", grass.ToMesh("Grass"), TrackSurfaces.OwnGround(false), true);

            Collider(world, "RunwayCollider", new Vector3(0f, -0.5f, -Overrun + length * 0.5f),
                new Vector3(StraightWidth, 1f, length), SurfaceType.Asphalt);
            Collider(world, "GrassCollider", new Vector3(0f, -0.505f, 1500f), new Vector3(2000f, 1f, 9000f), SurfaceType.Grass);
        }

        private static void Collider(Transform world, string name, Vector3 center, Vector3 size, SurfaceType type)
        {
            var go = new GameObject(name);
            go.transform.SetParent(world, false);
            go.transform.position = center;
            go.AddComponent<BoxCollider>().size = size;
            go.AddComponent<Surface>().Type = type;
        }

        /// <summary>Bordes, eje discontinuo, línea de partida, "teclas" de cabecera y bloques de referencia.</summary>
        private static void Markings(Transform world)
        {
            var kit = new MeshKit();
            void Paint(float x, float z, float width, float length)
            {
                const float y = 0.006f;
                float x0 = x - width * 0.5f, x1 = x + width * 0.5f;
                kit.Quad(new Vector3(x0, y, z), new Vector3(x0, y, z + length), new Vector3(x1, y, z + length), new Vector3(x1, y, z));
            }
            float edge = StraightWidth * 0.5f - 0.6f;
            for (float z = -Overrun; z < StraightLength; z += 50f)
            {
                Paint(-edge, z, 0.45f, 50f);
                Paint(edge, z, 0.45f, 50f);
                if (z >= 0f && z < StraightLength - 50f) Paint(0f, z + 10f, 0.45f, 30f);
            }
            Paint(0f, 0f, StraightWidth - 1.2f, 0.6f);
            foreach (float z in new[] { -110f, StraightLength - 40f })
                for (int i = 0; i < 6; i++)
                {
                    float x = 2.2f + i * 2.1f;
                    Paint(-x, z, 1.2f, 30f);
                    Paint(x, z, 1.2f, 30f);
                }
            for (float z = 400f; z < StraightLength - 100f; z += Period)
            {
                Paint(-6f, z, 4f, 30f);
                Paint(6f, z, 4f, 30f);
            }
            Visual(world, "Markings", kit.ToMesh("Markings"), LagunaEnvironment.Lit("RunwayPaint", new Color(0.86f, 0.86f, 0.83f), 0.15f), false);
        }

        /// <summary>Conos a los dos lados cada 100 m, con banda blanca.</summary>
        private static void Cones(Transform world)
        {
            var orange = new MeshKit();
            var white = new MeshKit();
            var black = new MeshKit();
            float x = StraightWidth * 0.5f + 0.5f;
            for (float z = 0f; z <= StraightLength; z += 100f)
                foreach (float side in new[] { -x, x })
                {
                    var p = new Vector3(side, 0f, z);
                    black.Box(p + Vector3.up * 0.02f, new Vector3(0.28f, 0.02f, 0.28f), Vector3.right, Vector3.up, Vector3.forward);
                    Frustum(orange, p, 0.04f, 0.38f, 0.20f, 0.135f);
                    Frustum(white, p, 0.38f, 0.60f, 0.135f, 0.093f);
                    Frustum(orange, p, 0.60f, 0.95f, 0.093f, 0.025f);
                }
            Visual(world, "ConesOrange", orange.ToMesh("ConesOrange"), LagunaEnvironment.Lit("Cone", new Color(1f, 0.45f, 0.05f), 0.35f), true);
            Visual(world, "ConesWhite", white.ToMesh("ConesWhite"), LagunaEnvironment.Lit("ConeBand", new Color(0.9f, 0.9f, 0.9f), 0.5f), true);
            Visual(world, "ConesBase", black.ToMesh("ConesBase"), LagunaEnvironment.Lit("ConeBase", new Color(0.04f, 0.04f, 0.04f), 0.2f), true);
        }

        private static void Frustum(MeshKit kit, Vector3 basePoint, float y0, float y1, float r0, float r1)
        {
            const int sides = 12;
            for (int i = 0; i < sides; i++)
            {
                float a = i * Mathf.PI * 2f / sides, b = (i + 1) * Mathf.PI * 2f / sides;
                var da = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
                var db = new Vector3(Mathf.Cos(b), 0f, Mathf.Sin(b));
                kit.Quad(basePoint + da * r0 + Vector3.up * y0, basePoint + da * r1 + Vector3.up * y1,
                    basePoint + db * r1 + Vector3.up * y1, basePoint + db * r0 + Vector3.up * y0);
            }
        }

        /// <summary>Carteles de distancia a la derecha, cada 100 m desde la partida.</summary>
        private static TextMesh[] Signs(Transform world)
        {
            var board = new MeshKit();
            var posts = new MeshKit();
            var texts = new List<TextMesh>();
            var font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            float x = StraightWidth * 0.5f + 4f;
            for (float z = 0f; z <= StraightLength; z += 100f)
            {
                board.Box(new Vector3(x, 1.9f, z), new Vector3(2.1f, 0.85f, 0.04f), Vector3.right, Vector3.up, Vector3.forward, true);
                foreach (float dx in new[] { -1.6f, 1.6f })
                    posts.Box(new Vector3(x + dx, 0.55f, z + 0.08f), new Vector3(0.05f, 0.55f, 0.05f),
                        Vector3.right, Vector3.up, Vector3.forward);

                var go = new GameObject($"Distance{z:0}");
                go.transform.SetParent(world, false);
                go.transform.position = new Vector3(x, 1.9f, z - 0.06f);
                var text = go.AddComponent<TextMesh>();
                text.font = font;
                text.fontSize = 96;
                text.characterSize = 0.115f;   // letras de ~1,1 m de alto
                text.fontStyle = FontStyle.Bold;
                text.anchor = TextAnchor.MiddleCenter;
                text.color = Color.white;
                text.text = $"{z:0} m";
                go.GetComponent<MeshRenderer>().sharedMaterial = font.material;
                texts.Add(text);
            }
            Visual(world, "SignBoards", board.ToMesh("SignBoards"), LagunaEnvironment.Lit("SignBoard", new Color(0.05f, 0.08f, 0.16f), 0.25f), true);
            Visual(world, "SignPosts", posts.ToMesh("SignPosts"), LagunaEnvironment.Lit("SignPost", new Color(0.55f, 0.56f, 0.58f), 0.5f), true);
            return texts.ToArray();
        }

        /// <summary>Hangares de chapa a la izquierda, mangas de viento a la derecha y una torre detrás de la partida.</summary>
        private static void Buildings(Transform world)
        {
            var walls = new MeshKit();
            var roof = new MeshKit();
            var doors = new MeshKit();
            var poles = new MeshKit();
            var socks = new MeshKit();
            var glass = new MeshKit();
            for (float z = -Period; z < Far; z += Period)
            {
                Hangar(walls, roof, doors, new Vector3(-75f, 0f, z + 150f));
                Hangar(walls, roof, doors, new Vector3(-75f, 0f, z + 210f));
                var mast = new Vector3(48f, 0f, z + 330f);
                poles.Cylinder(mast, 0.12f, 7f, 8);
                for (int i = 0; i < 5; i++)
                {
                    Vector3 a = mast + new Vector3(0.1f + i * 0.55f, 6.8f - i * 0.09f, 0f);
                    MeshKit kit = i % 2 == 0 ? socks : roof;
                    kit.Beam(a, a + new Vector3(0.55f, -0.09f, 0f), 0.55f - i * 0.07f, 0.55f - i * 0.07f);
                }
            }
            var tower = new Vector3(55f, 0f, -90f);
            walls.Box(tower + Vector3.up * 8f, new Vector3(3f, 8f, 3f), Vector3.right, Vector3.up, Vector3.forward);
            glass.Box(tower + Vector3.up * 17.5f, new Vector3(4.2f, 1.5f, 4.2f), Vector3.right, Vector3.up, Vector3.forward, true);
            roof.Box(tower + Vector3.up * 19.3f, new Vector3(4.6f, 0.3f, 4.6f), Vector3.right, Vector3.up, Vector3.forward, true);

            Visual(world, "Walls", walls.ToMesh("Walls"), LagunaEnvironment.Concrete(), true);
            Visual(world, "Roofs", roof.ToMesh("Roofs"), LagunaEnvironment.Lit("HangarRoof", new Color(0.58f, 0.61f, 0.64f), 0.55f), true);
            Visual(world, "Doors", doors.ToMesh("Doors"), LagunaEnvironment.Lit("HangarDoor", new Color(0.16f, 0.22f, 0.30f), 0.4f), false);
            Visual(world, "Poles", poles.ToMesh("Poles"), LagunaEnvironment.Lit("SignPost", new Color(0.55f, 0.56f, 0.58f), 0.5f), true);
            Visual(world, "Windsocks", socks.ToMesh("Windsocks"), LagunaEnvironment.Lit("Cone", new Color(1f, 0.45f, 0.05f), 0.35f), true);
            Visual(world, "TowerGlass", glass.ToMesh("TowerGlass"), LagunaEnvironment.Lit("TowerGlass", new Color(0.12f, 0.2f, 0.25f), 0.9f), true);
        }

        /// <summary>Hangar de 30 × 40 m con techo abovedado; el portón mira a la pista (+x).</summary>
        private static void Hangar(MeshKit walls, MeshKit roof, MeshKit doors, Vector3 c)
        {
            const float halfX = 15f, halfZ = 20f, wall = 6f, rise = 5f;
            walls.Box(c + new Vector3(0f, wall * 0.5f, 0f), new Vector3(halfX, wall * 0.5f, halfZ), Vector3.right, Vector3.up, Vector3.forward);
            const int steps = 10;
            for (int i = 0; i < steps; i++)
            {
                float a = Mathf.PI * i / steps, b = Mathf.PI * (i + 1) / steps;
                Vector3 p = c + new Vector3(0f, wall + rise * Mathf.Sin(a), -halfZ * Mathf.Cos(a));
                Vector3 q = c + new Vector3(0f, wall + rise * Mathf.Sin(b), -halfZ * Mathf.Cos(b));
                Vector3 x = Vector3.right * (halfX + 0.4f);
                roof.Quad(p - x, q - x, q + x, p + x, twoSided: true);
                // Tímpanos: la pared bajo la curva en los dos extremos
                Vector3 floorP = new Vector3(p.x, c.y + wall, p.z), floorQ = new Vector3(q.x, c.y + wall, q.z);
                Vector3 end = Vector3.right * halfX;
                walls.Quad(floorP + end, p + end, q + end, floorQ + end, twoSided: true);
                walls.Quad(floorP - end, p - end, q - end, floorQ - end, twoSided: true);
            }
            doors.Box(c + new Vector3(halfX + 0.05f, 2.6f, 0f), new Vector3(0.05f, 2.6f, halfZ * 0.75f),
                Vector3.right, Vector3.up, Vector3.forward);
        }

        /// <summary>Hileras de álamos a los dos lados, repetidas cada Period.</summary>
        private static void Trees(Transform world)
        {
            var rng = new System.Random(4);
            var pattern = new List<Vector4>();
            foreach (float x in new[] { -135f, -122f, 110f, 180f })
                for (float z = 0f; z < Period; z += 11f)
                {
                    if (rng.NextDouble() < 0.3) continue;
                    pattern.Add(new Vector4(x + (float)rng.NextDouble() * 6f, -0.02f, z + (float)rng.NextDouble() * 4f,
                        1.6f + (float)rng.NextDouble() * 0.8f));
                }
            var list = new List<Vector4>();
            for (float z = -Period * 2f; z < Far; z += Period)
                foreach (Vector4 t in pattern)
                    list.Add(new Vector4(t.x, t.y, t.z + z, t.w));

            var go = new GameObject("Poplars");
            go.transform.SetParent(world, false);
            var trees = go.AddComponent<TreeInstancer>();
            trees.Lod0 = CircuitDecoration.PoplarMesh("PoplarLod0", 7, 8, 5);
            trees.Lod1 = CircuitDecoration.PoplarMesh("PoplarLod1", 3, 6, 4);
            trees.Trunk = LagunaEnvironment.Instanced(TestSceneBuilder.GetMaterial("PoplarTrunk", new Color(0.42f, 0.38f, 0.32f)));
            trees.Crown = LagunaEnvironment.Instanced(TestSceneBuilder.GetMaterial("PoplarCrown", new Color(0.24f, 0.36f, 0.12f)));
            trees.CrownAlt = LagunaEnvironment.Instanced(TestSceneBuilder.GetMaterial("PoplarCrownAlt", new Color(0.36f, 0.44f, 0.14f)));
            trees.TrunkDistance = 500f;
            trees.Trees = list.ToArray();
        }

        private static void Visual(Transform world, string name, Mesh mesh, Material material, bool shadows)
        {
            var go = new GameObject(name);
            go.transform.SetParent(world, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var r = go.AddComponent<MeshRenderer>();
            r.sharedMaterial = material;
            if (!shadows) r.shadowCastingMode = ShadowCastingMode.Off;
            go.isStatic = true;
        }
    }
}
