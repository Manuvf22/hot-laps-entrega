using HotLaps.Physics;
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using HotLaps.Track;
using HotLaps.Vehicle;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace HotLaps.UI
{
    /// <summary>
    /// Prueba del build sin intervención. Con el argumento -smoketest recorre el menú y, para cada auto y circuito,
    /// abre el setup, da una vuelta con el piloto automático y abre la pausa y el modo foto. Escribe un log con las
    /// excepciones, los errores de consola, los fps y los tiempos de carga, y sale (código 0 si no hubo errores).
    /// Con -menushots &lt;carpeta&gt; en cambio guarda una captura de cada pantalla (bloque D) y sale; con
    /// -carshots &lt;carpeta&gt; -shotprefix &lt;nombre&gt;, capturas de los dos autos (bloque E); con -pilotshots &lt;carpeta&gt;,
    /// del piloto en los dos autos (bloque F).
    /// Argumentos: -smokelog &lt;archivo&gt;, -smokequality 0..2. No toca los datos guardados del jugador.
    /// </summary>
    public sealed class SmokeTest : MonoBehaviour
    {
        private const float FpsSeconds = 15f;      // tiempo real midiendo fps en cada combinación
        private const float LapTimeScale = 6f;     // el resto de la vuelta se corre acelerado
        private const float LapTimeout = 700f;     // s de juego

        private readonly StringBuilder log = new StringBuilder();
        private readonly List<string> errors = new List<string>();
        private readonly List<string> failures = new List<string>();
        private readonly object errorLock = new object();
        private int errorCount, exceptionCount;
        private string logPath;

        private static string Argument(string name)
        {
            string[] args = Environment.GetCommandLineArgs();
            for (int i = 0; i < args.Length - 1; i++)
                if (args[i] == name) return args[i + 1];
            return null;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void Create()
        {
            if (Array.IndexOf(Environment.GetCommandLineArgs(), "-smoketest") < 0 && Argument("-menushots") == null
                && Argument("-carshots") == null && Argument("-pilotshots") == null
                && Argument("-lightshots") == null && Argument("-rainshots") == null
                && Argument("-itchshots") == null) return;
            UserData.Isolate(Path.Combine(Application.temporaryCachePath, "smoketest-" + DateTime.Now.Ticks));
            var go = new GameObject("SmokeTest");
            DontDestroyOnLoad(go);
            go.AddComponent<SmokeTest>();
        }

        private void Awake()
        {
            logPath = Argument("-smokelog") ?? Path.GetFullPath(Path.Combine(Application.dataPath, "..", "smoketest.log"));
            Application.runInBackground = true;
            Application.logMessageReceivedThreaded += OnLog;
        }

        private void OnDestroy() => Application.logMessageReceivedThreaded -= OnLog;

        private void OnLog(string message, string stack, LogType type)
        {
            if (type != LogType.Error && type != LogType.Exception && type != LogType.Assert) return;
            lock (errorLock)
            {
                if (type == LogType.Exception) exceptionCount++; else errorCount++;
                if (errors.Count < 30) errors.Add($"[{type}] {message}\n{stack}".Trim());
            }
        }

        private void Line(string text)
        {
            log.AppendLine(text);
            File.WriteAllText(logPath, log.ToString());   // se escribe a medida: si el juego se cuelga queda lo andado
        }

        private static string F(float v, string format = "0.0") => v.ToString(format, CultureInfo.InvariantCulture);

        private IEnumerator Start()
        {
            Line("HOT LAPS smoketest  " + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture));
            if (int.TryParse(Argument("-smokequality"), out int quality)) GameSettings.Quality = quality;
            QualitySettings.vSyncCount = 0;           // fps reales, sin el tope del monitor
            Application.targetFrameRate = -1;
            Line($"calidad {GameSettings.QualityNames[GameSettings.Quality]}  {Screen.width}x{Screen.height}  " +
                 $"{SystemInfo.graphicsDeviceName}  arranque {F(Time.realtimeSinceStartup)} s");
            yield return null;
            yield return WaitScene(SceneSwitcher.MenuScene);
            if (Argument("-menushots") is string folder)
            {
                Directory.CreateDirectory(folder);
                FindFirstObjectByType<MenuScreen>().Open("welcome");
                yield return new WaitForSecondsRealtime(1f);
                yield return Shot(folder, "menu_bienvenida");
                FindFirstObjectByType<MenuScreen>().Open("home");
                yield return MenuShots(folder);
                Finish();
                yield break;
            }

            if (Argument("-carshots") is string cars)
            {
                yield return CarShots(cars, Argument("-shotprefix") ?? "auto");
                Finish();
                yield break;
            }

            if (Argument("-lightshots") is string lit)
            {
                yield return LightShots(lit);
                Finish();
                yield break;
            }

            if (Argument("-rainshots") is string rain)
            {
                yield return RainShots(rain);
                Finish();
                yield break;
            }

            if (Argument("-itchshots") is string itch)
            {
                yield return ItchShots(itch);
                Finish();
                yield break;
            }

            if (Argument("-pilotshots") is string pilots)
            {
                yield return PilotShots(pilots);
                Finish();
                yield break;
            }

            foreach (string car in new[] { "mx5", "e30" })
                foreach (string track in TrackCatalog.Ids)
                    yield return Combination(car, track);

            yield return Load(SceneSwitcher.MenuScene);
            Finish();
        }

        private static IEnumerator WaitScene(string scene)
        {
            float limit = Time.realtimeSinceStartup + 60f;
            while (SceneManager.GetActiveScene().name != scene && Time.realtimeSinceStartup < limit) yield return null;
            yield return null;
        }

        /// <summary>Carga una escena y mide desde el pedido hasta el segundo cuadro ya cargado, y el cuadro más largo.</summary>
        private IEnumerator Load(string scene)
        {
            float start = Time.realtimeSinceStartup, worst = 0f, last = start;
            SceneSwitcher.Load(scene);
            float limit = start + 90f;
            while (SceneManager.GetActiveScene().name != scene && Time.realtimeSinceStartup < limit)
            {
                yield return null;
                worst = Mathf.Max(worst, Time.realtimeSinceStartup - last);
                last = Time.realtimeSinceStartup;
            }
            yield return null;
            yield return null;
            float now = Time.realtimeSinceStartup;
            worst = Mathf.Max(worst, now - last);
            if (SceneManager.GetActiveScene().name != scene) failures.Add("no cargó la escena " + scene);
            Line($"  carga de {scene}: {F(now - start, "0.00")} s (cuadro más largo {F(worst, "0.00")} s)");
        }

        private IEnumerator Combination(string car, string track)
        {
            Line($"== {car} en {track}");
            yield return Load(SceneSwitcher.MenuScene);
            var menu = FindFirstObjectByType<MenuScreen>();
            if (menu == null) { failures.Add("no está el menú"); yield break; }
            foreach (string screen in new[] { "controls", "options", "times", "cars" })
            {
                menu.Open(screen);
                yield return new WaitForSecondsRealtime(0.4f);
            }
            GameSettings.CarId = car;
            menu.ShowcaseCar(car);
            menu.Open("tracks");
            yield return new WaitForSecondsRealtime(0.4f);

            yield return Load(TrackCatalog.SceneName(track));
            var session = FindFirstObjectByType<TrackSession>();
            var pilot = FindFirstObjectByType<AutopilotDriver>();
            var pits = FindFirstObjectByType<Pits>();
            var pause = FindFirstObjectByType<PauseMenu>();
            if (session == null || pilot == null || pits == null || pause == null)
            {
                failures.Add($"{car}/{track}: faltan objetos en la escena");
                yield break;
            }
            yield return new WaitForSecondsRealtime(1.5f);       // en boxes, con el panel de setup abierto
            if (!pits.InPits) failures.Add($"{car}/{track}: no arrancó en boxes");

            var laps = new List<LapResult>();
            session.Timer.LapCompleted += laps.Add;
            pits.Exit();
            pilot.SetActive(true);

            // fps a velocidad normal, mientras maneja
            var frames = new List<float>(4000);
            yield return new WaitForSecondsRealtime(1f);
            float until = Time.realtimeSinceStartup + FpsSeconds;
            while (Time.realtimeSinceStartup < until)
            {
                yield return null;
                frames.Add(Time.unscaledDeltaTime);
            }
            Report(frames);

            pause.Pause();
            yield return new WaitForSecondsRealtime(0.5f);
            pause.EnterPhoto();
            yield return new WaitForSecondsRealtime(1f);
            var photo = FindFirstObjectByType<PhotoMode>();
            if (!PhotoMode.Active) failures.Add($"{car}/{track}: no abrió el modo foto");
            else photo.Exit();
            yield return new WaitForSecondsRealtime(0.3f);
            pause.Resume();

            Time.timeScale = LapTimeScale;
            float limit = Time.time + LapTimeout;
            while (laps.Count == 0 && Time.time < limit) yield return null;
            Time.timeScale = 1f;
            if (laps.Count == 0) failures.Add($"{car}/{track}: no terminó la vuelta (s = {F(session.Distance, "0")} m)");
            else Line($"  vuelta {F(laps[0].Time, "0.000")} s {(laps[0].Valid ? "válida" : "inválida: " + laps[0].InvalidReason)}");

            pilot.SetActive(false);
            pits.Enter();
            yield return new WaitForSecondsRealtime(1f);
        }

        /// <summary>Una captura de cada pantalla, con la barra de botones de Xbox (y el menú también con la de PlayStation).</summary>
        private IEnumerator MenuShots(string folder)
        {
            Directory.CreateDirectory(folder);
            HintBar.ForcedPlayStation = false;
            var menu = FindFirstObjectByType<MenuScreen>();
            yield return Shot(folder, "01-menu");
            int n = 2;
            foreach (string screen in new[] { "cars", "tracks", "controls", "options", "times" })
            {
                menu.Open(screen);
                yield return Shot(folder, $"{n++:00}-{screen}");
            }
            HintBar.ForcedPlayStation = true;
            menu.Open("options");
            yield return Shot(folder, "07-options-playstation");
            HintBar.ForcedPlayStation = false;

            yield return Load(TrackCatalog.SceneName(TrackCatalog.OwnId));
            yield return Shot(folder, "08-setup");
            // Los textos de clima y compuesto, con lluvia fuerte y slicks puestos (con aviso)
            var setup = FindFirstObjectByType<SetupPanel>();
            var car = FindFirstObjectByType<CarController>();
            car.Setup.Set(ParamId.Weather, (float)Weather.HeavyRain);
            foreach (string tab in new[] { "Neumáticos", "Pista" })
            {
                setup.SendMessage("ShowTab", tab);
                yield return new WaitForSecondsRealtime(0.5f);
                yield return Shot(folder, "08-setup-" + tab);
            }
            car.Setup.Set(ParamId.Weather, (float)Weather.Sunny);
            var results = FindFirstObjectByType<ResultsScreen>();
            results.OpenSession();
            yield return Shot(folder, "09-resultados");
            results.CloseSession();
            FindFirstObjectByType<Pits>().Exit();
            var pause = FindFirstObjectByType<PauseMenu>();
            pause.Pause();
            yield return Shot(folder, "10-pausa");
            pause.EnterPhoto();
            yield return Shot(folder, "11-modo-foto");
            FindFirstObjectByType<PhotoMode>().Exit();
            pause.Resume();
            yield return Load(SceneSwitcher.ValidationScene);
            yield return Shot(folder, "12-validacion");
        }

        // Vistas de afuera: posición de la cámara en el espacio del auto (m), mirando a 0,55 m sobre su centro
        private static readonly (string name, Vector3 eye)[] CarViews =
        {
            ("frente", new Vector3(-2.7f, 1.35f, 3.3f)), ("lado", new Vector3(-4.6f, 1.0f, 0.1f)), ("atras", new Vector3(2.7f, 1.6f, -3.4f)),
        };

        /// <summary>Cada auto quieto en el circuito propio: afuera desde 3 ángulos y la cabina con y sin luces.</summary>
        private IEnumerator CarShots(string folder, string prefix)
        {
            Directory.CreateDirectory(folder);
            foreach (string id in new[] { "mx5", "e30" })
            {
                yield return Load(SceneSwitcher.MenuScene);
                GameSettings.CarId = id;
                yield return Load(TrackCatalog.SceneName(TrackCatalog.OwnId));
                var car = FindFirstObjectByType<CarController>();
                FindFirstObjectByType<Pits>().Exit();
                car.UseExternalControls = true;
                car.ExternalControls = new CarControls { Handbrake = 1f };
                foreach (var document in FindObjectsByType<UnityEngine.UIElements.UIDocument>(FindObjectsSortMode.None))
                    document.rootVisualElement.style.opacity = 0f;
                var rig = FindFirstObjectByType<CameraRig>();
                var lights = car.GetComponent<CarLights>();
                yield return new WaitForSecondsRealtime(1f);
                foreach (bool on in new[] { false, true })
                {
                    lights.HeadlightsOn = on;
                    yield return new WaitForSecondsRealtime(1f);
                    rig.enabled = true;
                    rig.Current = CameraRig.Mode.Cockpit;
                    yield return Shot(folder, $"{prefix}_{id}_cabina{(on ? "_luces" : "")}");
                }
                lights.HeadlightsOn = false;
                rig.Current = CameraRig.Mode.Helmet;
                yield return Shot(folder, $"{prefix}_{id}_casco");
                rig.enabled = false;
                Camera camera = rig.GetComponent<Camera>();
                camera.fieldOfView = 40f;
                camera.nearClipPlane = 0.1f;
                yield return new WaitForSecondsRealtime(1f);
                foreach ((string view, Vector3 eye) in CarViews)
                {
                    camera.transform.position = car.transform.TransformPoint(eye);
                    camera.transform.LookAt(car.transform.TransformPoint(new Vector3(0f, 0.55f, 0f)));
                    yield return Shot(folder, $"{prefix}_{id}_{view}");
                }
            }
        }

        /// <summary>Luces de cada auto, de día y de noche: ópticas de cerca, haces, freno, marcha atrás y lluvia.</summary>
        private IEnumerator LightShots(string folder)
        {
            Directory.CreateDirectory(folder);
            foreach (string id in new[] { "mx5", "e30" })
            {
                yield return Load(SceneSwitcher.MenuScene);
                GameSettings.CarId = id;
                yield return Load(TrackCatalog.SceneName(TrackCatalog.OwnId));
                var car = FindFirstObjectByType<CarController>();
                FindFirstObjectByType<Pits>().Exit();
                car.UseExternalControls = true;
                car.ExternalControls = new CarControls { Handbrake = 1f };
                foreach (var document in FindObjectsByType<UnityEngine.UIElements.UIDocument>(FindObjectsSortMode.None))
                    document.rootVisualElement.style.opacity = 0f;
                var rig = FindFirstObjectByType<CameraRig>();
                var lights = car.GetComponent<CarLights>();
                rig.enabled = false;
                Camera camera = rig.GetComponent<Camera>();
                camera.nearClipPlane = 0.05f;
                yield return new WaitForSecondsRealtime(1f);

                IEnumerator View(string name, Vector3 eye, Vector3 at, float fov)
                {
                    camera.fieldOfView = fov;
                    camera.transform.position = car.transform.TransformPoint(eye);
                    camera.transform.LookAt(car.transform.TransformPoint(at));
                    yield return Shot(folder, $"{id}_{name}");
                }

                foreach (bool night in new[] { false, true })
                {
                    GameSettings.Night = night;
                    string time = night ? "noche" : "dia";
                    for (int step = 0; step < 2; step++)
                    {
                        lights.HeadlightsOn = step == 1;
                        car.ExternalControls = new CarControls { Handbrake = 1f };
                        yield return new WaitForSecondsRealtime(1.5f);
                        string on = step == 1 ? "encendidas" : "apagadas";
                        yield return View($"{time}_{on}_adelante", new Vector3(-1.5f, 1.0f, 3.7f), new Vector3(0f, 0.55f, 1.6f), 40f);
                        yield return View($"{time}_{on}_optica", new Vector3(-0.85f, 0.85f, 2.85f), new Vector3(-0.5f, 0.6f, 1.75f), 30f);
                        yield return View($"{time}_{on}_atras", new Vector3(1.5f, 1.1f, -4.0f), new Vector3(0f, 0.55f, -1.8f), 40f);
                    }
                    yield return View($"{time}_haz", new Vector3(0f, 2.2f, -4.5f), new Vector3(0f, 0.3f, 12f), 60f);
                    car.ExternalControls = new CarControls { Handbrake = 1f, Brake = 1f };
                    yield return new WaitForSecondsRealtime(0.5f);
                    yield return View($"{time}_freno", new Vector3(1.5f, 1.1f, -4.0f), new Vector3(0f, 0.55f, -1.8f), 40f);
                }

                car.ExternalControls = new CarControls { Handbrake = 1f };
                lights.Mode = HeadlightMode.High;
                yield return new WaitForSecondsRealtime(1f);
                yield return View("noche_altas", new Vector3(0f, 2.2f, -4.5f), new Vector3(0f, 0.3f, 12f), 60f);
                lights.Mode = HeadlightMode.Low;
                car.Setup.Set(ParamId.Weather, (float)Weather.Rain);
                yield return new WaitForSecondsRealtime(2f);
                yield return View("noche_lluvia_adelante", new Vector3(-1.2f, 0.9f, 7f), new Vector3(0f, 0.4f, 1f), 45f);
                yield return View("noche_lluvia_atras", new Vector3(1.0f, 0.9f, -7f), new Vector3(0f, 0.4f, -1f), 45f);
                car.Setup.Set(ParamId.Weather, (float)Weather.Sunny);
                GameSettings.Night = false;
            }
        }

        /// <summary>Las 6 fotos de itch.io (con el modo foto) y los cuadros del GIF de una vuelta.</summary>
        private IEnumerator ItchShots(string folder)
        {
            Directory.CreateDirectory(folder);
            var shots = new (string car, string track, bool night, Weather weather, float drive, float yaw, float pitch,
                float distance, float focal)[]
            {
                ("mx5", TrackCatalog.OwnId, false, Weather.Sunny, 9f, 148f, 9f, 6.0f, 50f),
                ("e30", TrackCatalog.LagunaSecaId, false, Weather.Sunny, 12f, 215f, 8f, 6.5f, 60f),
                ("e30", TrackCatalog.OwnId, true, Weather.Sunny, 9f, 28f, 12f, 7.0f, 35f),
                ("mx5", TrackCatalog.LagunaSecaId, false, Weather.Sunny, 30f, 35f, 14f, 7.5f, 45f),
                ("mx5", TrackCatalog.OwnId, false, Weather.HeavyRain, 16f, 25f, 7f, 6.5f, 45f),
                ("e30", TrackCatalog.LagunaSecaId, false, Weather.Sunny, 45f, 95f, 4f, 9f, 85f),
            };
            for (int i = 0; i < shots.Length; i++)
            {
                var shot = shots[i];
                yield return Load(SceneSwitcher.MenuScene);
                GameSettings.CarId = shot.car;
                GameSettings.Night = shot.night;
                GameSettings.Quality = 2;
                yield return Load(TrackCatalog.SceneName(shot.track));
                var car = FindFirstObjectByType<CarController>();
                car.Setup.Set(ParamId.Weather, (float)shot.weather);
                if (shot.weather != Weather.Sunny) car.Setup.Set(ParamId.Compound, (float)Compound.Rain);
                FindFirstObjectByType<Pits>().Exit();
                FindFirstObjectByType<AutopilotDriver>().SetActive(true);
                yield return new WaitForSecondsRealtime(shot.drive);
                var pause = FindFirstObjectByType<PauseMenu>();
                pause.Pause();
                pause.EnterPhoto();
                yield return new WaitForSecondsRealtime(0.5f);
                var photo = FindFirstObjectByType<PhotoMode>();
                photo.Frame(shot.yaw, shot.pitch, shot.distance, shot.focal, 4f);
                yield return new WaitForSecondsRealtime(1f);
                photo.Shoot();
                yield return new WaitForSecondsRealtime(1.5f);
                if (photo.LastFile != null) File.Copy(photo.LastFile, Path.Combine(folder, $"captura_{i + 1}.png"), true);
                else failures.Add($"foto {i + 1}: no se guardó");
                photo.Exit();
                pause.Resume();
                GameSettings.Night = false;
            }

            // Vuelta para el GIF: un cuadro por cada segundo de juego, con la cámara de atrás
            yield return Load(SceneSwitcher.MenuScene);
            GameSettings.CarId = "mx5";
            yield return Load(TrackCatalog.SceneName(TrackCatalog.OwnId));
            FindFirstObjectByType<Pits>().Exit();
            var driver = FindFirstObjectByType<AutopilotDriver>();
            driver.MaxSpeed = 24f;   // m/s: la vuelta del GIF va más rápido que la de prueba
            driver.SetActive(true);
            var session = FindFirstObjectByType<TrackSession>();
            var laps = new List<LapResult>();
            session.Timer.LapCompleted += laps.Add;
            float next = Time.time + 2f, limit = Time.time + 200f;
            int frame = 0;
            while (laps.Count == 0 && Time.time < limit)
            {
                yield return null;
                if (Time.time < next) continue;
                next += 1f;
                ScreenCapture.CaptureScreenshot(Path.Combine(folder, $"gif_{frame++:000}.png"));
            }
            yield return new WaitForSecondsRealtime(1f);
        }

        /// <summary>Lluvia en los dos circuitos, andando con el piloto automático: seguimiento, cabina y capó.</summary>
        private IEnumerator RainShots(string folder)
        {
            Directory.CreateDirectory(folder);
            foreach (string track in new[] { TrackCatalog.OwnId, TrackCatalog.LagunaSecaId })
            {
                yield return Load(SceneSwitcher.MenuScene);
                GameSettings.CarId = track == TrackCatalog.OwnId ? "mx5" : "e30";
                yield return Load(TrackCatalog.SceneName(track));
                var car = FindFirstObjectByType<CarController>();
                bool dry = Array.IndexOf(Environment.GetCommandLineArgs(), "-dry") >= 0;
                if (!dry)
                {
                    car.Setup.Set(ParamId.Weather, (float)Weather.HeavyRain);
                    car.Setup.Set(ParamId.Compound, (float)Compound.Rain);
                }
                FindFirstObjectByType<Pits>().Exit();
                FindFirstObjectByType<AutopilotDriver>().SetActive(true);
                var rig = FindFirstObjectByType<CameraRig>();
                yield return new WaitForSecondsRealtime(4f);
                // fps con lluvia fuerte andando (10 s)
                int frames = 0;
                float total = 0f, worst = 0f;
                while (total < 10f)
                {
                    yield return null;
                    frames++;
                    total += Time.unscaledDeltaTime;
                    worst = Mathf.Max(worst, Time.unscaledDeltaTime);
                }
                Line($"{track} lluvia fuerte: fps promedio {F(frames / total)}  mínimo {F(1f / worst)}");
                foreach (var mode in new[] { CameraRig.Mode.Chase, CameraRig.Mode.Cockpit, CameraRig.Mode.Hood })
                {
                    rig.Current = mode;
                    yield return new WaitForSecondsRealtime(2f);
                    yield return Shot(folder, $"{track}_{mode}");
                }
                rig.Current = CameraRig.Mode.Chase;
                if (!dry) car.Setup.Set(ParamId.Weather, (float)Weather.Rain);
                yield return new WaitForSecondsRealtime(6f);
                yield return Shot(folder, $"{track}_lluvia_suave");
            }
        }

        /// <summary>Cuatro pilotos (dos con casco réplica) en cada auto: de afuera, de perfil, casco y cabina doblando.</summary>
        private IEnumerator PilotShots(string folder)
        {
            Directory.CreateDirectory(folder);
            yield return Load(SceneSwitcher.MenuScene);
            var menu = FindFirstObjectByType<MenuScreen>();
            menu.Open("pilot");
            yield return new WaitForSecondsRealtime(1f);
            yield return Shot(folder, "menu_piloto");
            // persona, casco, diseño, visera oscura, casco (3), buzo (3), guantes, botas
            var looks = new (string name, bool female, int helmet, int design, bool dark, int[] helmetColors, int[] suit, int gloves, int boots)[]
            {
                ("1_hombre_integral", false, 0, 1, true, new[] { 0, 10, 3 }, new[] { 11, 3, 0 }, 3, 1),
                ("2_mujer_f1_estrellas", true, 1, 3, false, new[] { 13, 0, 8 }, new[] { 8, 1, 13 }, 1, 0),
                ("3_hombre_schumacher", false, 3, 0, true, new[] { 0, 1, 2 }, new[] { 3, 1, 0 }, 1, 3),
                ("4_mujer_verstappen", true, 4, 0, true, new[] { 0, 1, 2 }, new[] { 11, 4, 5 }, 11, 1)
            };
            foreach (string id in new[] { "mx5", "e30" })
                foreach (var look in looks)
                {
                    PilotSettings.Female = look.female;
                    PilotSettings.Helmet = look.helmet;
                    PilotSettings.Design = look.design;
                    PilotSettings.DarkVisor = look.dark;
                    Color Pick(int i) => ColorUtility.TryParseHtmlString(PilotSettings.Palette[i], out Color c) ? c : Color.white;
                    PilotSettings.HelmetMain = Pick(look.helmetColors[0]);
                    PilotSettings.HelmetSecond = Pick(look.helmetColors[1]);
                    PilotSettings.HelmetDetail = Pick(look.helmetColors[2]);
                    PilotSettings.SuitMain = Pick(look.suit[0]);
                    PilotSettings.SuitSecond = Pick(look.suit[1]);
                    PilotSettings.SuitDetail = Pick(look.suit[2]);
                    PilotSettings.Gloves = Pick(look.gloves);
                    PilotSettings.Boots = Pick(look.boots);

                    yield return Load(SceneSwitcher.MenuScene);
                    GameSettings.CarId = id;
                    yield return Load(TrackCatalog.SceneName(TrackCatalog.OwnId));
                    var car = FindFirstObjectByType<CarController>();
                    FindFirstObjectByType<Pits>().Exit();
                    car.UseExternalControls = true;
                    car.ExternalControls = new CarControls { Handbrake = 1f };
                    foreach (var document in FindObjectsByType<UnityEngine.UIElements.UIDocument>(FindObjectsSortMode.None))
                        document.rootVisualElement.style.opacity = 0f;
                    var rig = FindFirstObjectByType<CameraRig>();
                    yield return new WaitForSecondsRealtime(1f);
                    Debug.Log($"mano {id} {look.name}: falta {car.GetComponent<DriverBody>().HandMiss:F3} m");
                    rig.Current = CameraRig.Mode.Cockpit;
                    yield return Shot(folder, $"{id}_{look.name}_cabina");
                    car.ExternalControls = new CarControls { Handbrake = 1f, Steer = 0.25f };
                    yield return new WaitForSecondsRealtime(1f);
                    yield return Shot(folder, $"{id}_{look.name}_cabina_girando");
                    rig.enabled = false;
                    Camera camera = rig.GetComponent<Camera>();
                    camera.fieldOfView = 38f;
                    camera.nearClipPlane = 0.05f;
                    bool mx5 = id == "mx5";
                    foreach ((string view, Vector3 eye, Vector3 at) in new[]
                    {
                        ("afuera", new Vector3(-1.9f, 1.55f, 1.5f), new Vector3(-0.3f, 0.85f, -0.3f)),
                        // Sin la carrocería delante del piloto no se ve el cuerpo: se mira desde la butaca de al lado
                        ("adentro", new Vector3(mx5 ? 0.55f : 0.35f, mx5 ? 1.15f : 1.1f, 0.15f), new Vector3(-0.4f, 0.75f, -0.15f)),
                        ("cerca", new Vector3(-0.4f, 1.35f, 1.5f), new Vector3(-0.38f, 0.95f, -0.35f))
                    })
                    {
                        camera.transform.position = car.transform.TransformPoint(eye);
                        camera.transform.LookAt(car.transform.TransformPoint(at));
                        camera.fieldOfView = view == "adentro" ? 65f : 38f;
                        yield return new WaitForSecondsRealtime(0.3f);
                        yield return Shot(folder, $"{id}_{look.name}_{view}");
                    }
                }
        }

        private IEnumerator Shot(string folder, string name)
        {
            yield return new WaitForSecondsRealtime(1f);
            yield return new WaitForEndOfFrame();
            ScreenCapture.CaptureScreenshot(Path.Combine(folder, name + ".png"));
            yield return new WaitForSecondsRealtime(0.5f);
        }

        private void Report(List<float> frames)
        {
            if (frames.Count == 0) return;
            float total = 0f, worst = 0f;
            foreach (float dt in frames) { total += dt; worst = Mathf.Max(worst, dt); }
            var sorted = new List<float>(frames);
            sorted.Sort();
            float p99 = sorted[Mathf.Min(sorted.Count - 1, (int)(sorted.Count * 0.99f))];
            Line($"  fps promedio {F(frames.Count / total)}  1 % peor {F(1f / p99)}  mínimo {F(1f / worst)}");
        }

        private void Finish()
        {
            lock (errorLock)
            {
                Line($"excepciones {exceptionCount}  errores de consola {errorCount}");
                foreach (string e in errors) Line(e);
            }
            foreach (string f in failures) Line("FALLA: " + f);
            bool ok = failures.Count == 0 && errorCount == 0 && exceptionCount == 0;
            Line(ok ? "RESULTADO: OK" : "RESULTADO: CON PROBLEMAS");
            Application.Quit(ok ? 0 : 1);
        }
    }
}
