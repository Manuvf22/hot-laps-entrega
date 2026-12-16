using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;

namespace HotLaps.Vehicle
{
    /// <summary>Opciones del jugador (Fase 9d), guardadas en PlayerPrefs. Se aplican al arrancar el juego.</summary>
    public static class GameSettings
    {
        private const string VolumeKey = "HotLaps.EngineVolume";
        private const string SteerKey = "HotLaps.SteerSensitivity";
        private const string MphKey = "HotLaps.UseMph";
        private const string QualityKey = "HotLaps.Quality";

        public const float KmhPerMph = 1.609344f;
        public const float MinFov = 55f, MaxFov = 95f, DefaultCockpitFov = 72f;   // grados verticales
        public const float SeatRange = 0.12f, SeatHeightRange = 0.08f;           // m

        /// <summary>Cuánto se mueve la cabeza con las G en la cabina: 0 apagado, 1 normal.</summary>
        public static float HeadMotion
        {
            get => UserData.GetFloat("HotLaps.HeadMotion", 1f);
            set { UserData.SetFloat("HotLaps.HeadMotion", Mathf.Clamp01(value)); }
        }

        // Campo de visión y asiento se guardan por auto
        private static float PerCar(string key, float fallback) => UserData.GetFloat($"HotLaps.{key}.{CarId}", fallback);
        private static void SetPerCar(string key, float value)
        {
            UserData.SetFloat($"HotLaps.{key}.{CarId}", value);
        }

        public static float CockpitFov
        {
            get => PerCar("Fov", DefaultCockpitFov);
            set => SetPerCar("Fov", Mathf.Clamp(value, MinFov, MaxFov));
        }

        /// <summary>Corrimiento del ojo hacia adelante (m).</summary>
        public static float SeatForward
        {
            get => PerCar("SeatForward", 0f);
            set => SetPerCar("SeatForward", Mathf.Clamp(value, -SeatRange, SeatRange));
        }

        /// <summary>Corrimiento del ojo hacia arriba (m).</summary>
        public static float SeatHeight
        {
            get => PerCar("SeatHeight", 0f);
            set => SetPerCar("SeatHeight", Mathf.Clamp(value, -SeatHeightRange, SeatHeightRange));
        }

        /// <summary>Hora de noche: solo cambia la luz (no la física), por eso no es un parámetro del setup.</summary>
        public static bool Night
        {
            get => UserData.GetInt("HotLaps.Night", 0) == 1;
            set => UserData.SetInt("HotLaps.Night", value ? 1 : 0);
        }

        /// <summary>Volumen del motor, 0..1.</summary>
        public static float EngineVolume
        {
            get => UserData.GetFloat(VolumeKey, 0.5f);
            set { UserData.SetFloat(VolumeKey, Mathf.Clamp01(value)); }
        }

        /// <summary>Factor de las rampas del volante con teclado, 0,5..1,5 (1 = como está calibrado).</summary>
        public static float SteerSensitivity
        {
            get => UserData.GetFloat(SteerKey, 1f);
            set { UserData.SetFloat(SteerKey, Mathf.Clamp(value, 0.5f, 1.5f)); }
        }

        public static bool UseMph
        {
            get => UserData.GetInt(MphKey, 0) == 1;
            set { UserData.SetInt(MphKey, value ? 1 : 0); }
        }

        public static readonly string[] EngineSoundNames = { "Grabado", "Sintetizado" };

        /// <summary>Sonido del motor: 0 con grabaciones (si el auto las tiene), 1 sintetizador.</summary>
        public static int EngineSound
        {
            get => Mathf.Clamp(UserData.GetInt("HotLaps.EngineSound", DefaultEngineSound), 0, 1);
            set => UserData.SetInt("HotLaps.EngineSound", Mathf.Clamp(value, 0, 1));
        }

        public const int DefaultEngineSound = 0;

        public static readonly string[] QualityNames = { "Baja", "Media", "Alta" };

        private const string WelcomeKey = "HotLaps.Welcomed";

        /// <summary>Primer arranque del juego compilado: mostrar la bienvenida (no en el editor ni en corridas automáticas).</summary>
        public static bool ShowWelcome
        {
            get => !Application.isEditor && !UserData.Isolated && UserData.GetInt(WelcomeKey, 0) == 0;
            set => UserData.SetInt(WelcomeKey, value ? 0 : 1);
        }

        private const string CarKey = "HotLaps.Car";

        /// <summary>Auto elegido en el menú (Fase 9i): id de <see cref="Physics.CarData"/>. Fija CarSpecs.Current.</summary>
        public static string CarId
        {
            get => Physics.CarData.ById(UserData.GetString(CarKey, Physics.CarData.Mx5.Id)).Id;
            set
            {
                Physics.CarSpecs.Current = Physics.CarData.ById(value);
                UserData.SetString(CarKey, Physics.CarSpecs.Current.Id);
            }
        }

        /// <summary>Antes de cargar la primera escena: el auto guardado pasa a ser el actual.</summary>
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void LoadCar() => Physics.CarSpecs.Current = Physics.CarData.ById(CarId);

        /// <summary>Símbolo del HUD que avisa subviraje / sobreviraje.</summary>
        public static bool BalanceIcon
        {
            get => UserData.GetInt("HotLaps.BalanceIcon", 1) == 1;
            set => UserData.SetInt("HotLaps.BalanceIcon", value ? 1 : 0);
        }

        /// <summary>Vibración del mando en pianos, fuera de pista y al deslizar.</summary>
        public static bool PadRumble
        {
            get => UserData.GetInt("HotLaps.PadRumble", 1) == 1;
            set => UserData.SetInt("HotLaps.PadRumble", value ? 1 : 0);
        }

        private const string RacingLineKey = "HotLaps.LineStyle";   // clave nueva: todos arrancan con flechas
        public static readonly string[] RacingLineNames = { "Apagada", "Frenadas", "Cinta", "Flechas" };

        /// <summary>Trazada recomendada (Fase 9f): 0 apagada, 1 solo zonas de frenada, 2 cinta, 3 flechas (por defecto).</summary>
        public static int RacingLineMode
        {
            get => Mathf.Clamp(UserData.GetInt(RacingLineKey, 3), 0, 3);
            set { UserData.SetInt(RacingLineKey, Mathf.Clamp(value, 0, 3)); }
        }

        /// <summary>
        /// Calidad gráfica, 0..2. Baja (notebook común): sin sombras, antialiasing, SSAO ni espejos, texturas a ¼, árboles
        /// hasta 1 km y 85 % de resolución. Media: sombras hasta 70 m, FXAA, texturas a ½, MSAA 2x. Alta: sombras hasta
        /// 140 m, SMAA, SSAO, texturas completas y MSAA 4x. Media y Alta suman el post-procesado de la pista.
        /// </summary>
        public static int Quality
        {
            get => Mathf.Clamp(UserData.GetInt(QualityKey, 1), 0, 2);
            set
            {
                UserData.SetInt(QualityKey, Mathf.Clamp(value, 0, 2));
                ApplyQuality(Camera.main);
            }
        }

        public static void ApplyQuality(Camera cam)
        {
            if (cam == null) return;
            var data = cam.GetUniversalAdditionalCameraData();
            int q = Quality;
            data.renderShadows = q > 0;
            // Post-procesado (TrackLook) solo en las pistas y desde calidad Media
            data.renderPostProcessing = q > 0 && Object.FindFirstObjectByType<HotLaps.Track.TrackLook>() != null;
            data.antialiasing = q == 0 ? AntialiasingMode.None : q == 1 ? AntialiasingMode.FastApproximateAntialiasing
                : AntialiasingMode.SubpixelMorphologicalAntiAliasing;
            data.antialiasingQuality = AntialiasingQuality.High;

            QualitySettings.globalTextureMipmapLimit = 2 - q;
            QualitySettings.anisotropicFiltering = q == 0 ? AnisotropicFiltering.Disable : AnisotropicFiltering.Enable;
            HotLaps.Track.TreeInstancer.DistanceScale = q == 0 ? 0.4f : q == 1 ? 0.7f : 1f;
            ApplyPipeline(q);
        }

        // El asset de URP y el SSAO son del proyecto: se cambian al jugar y se devuelven a Alta al salir
        private static void ApplyPipeline(int q)
        {
            if (!(GraphicsSettings.currentRenderPipeline is UniversalRenderPipelineAsset urp)) return;
            urp.shadowDistance = q == 2 ? HighShadowDistance : 70f;
            urp.msaaSampleCount = q == 0 ? 1 : q == 1 ? 2 : 4;
            urp.renderScale = q == 0 ? 0.85f : 1f;
            foreach (ScriptableRendererFeature f in Resources.FindObjectsOfTypeAll<ScriptableRendererFeature>())
                if (f.name == "ScreenSpaceAmbientOcclusion") f.SetActive(q == 2);
        }

        private const float HighShadowDistance = 140f;   // m

        /// <summary>Velocidad para mostrar: v[km/h] = v[m/s]·3,6 y v[mph] = v[km/h] / 1,609344.</summary>
        public static float DisplaySpeed(float metersPerSecond)
        {
            float kmh = metersPerSecond * 3.6f;
            return UseMph ? kmh / KmhPerMph : kmh;
        }

        public static string SpeedUnit => UseMph ? "mph" : "km/h";

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void ApplyOnStart()
        {
            ApplyQuality(Camera.main);
            SceneManager.sceneLoaded += (_, _) => ApplyQuality(Camera.main);
            Application.quitting += () => ApplyPipeline(2);
        }
    }
}
