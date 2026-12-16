using HotLaps.Physics;
using HotLaps.Vehicle;
using UnityEngine;
using UnityEngine.Rendering;

namespace HotLaps.Track
{
    /// <summary>
    /// Aspecto del clima (Fase 9e): luz, cielo, niebla, asfalto mojado y lluvia. Lee el setup en cada cuadro;
    /// el agarre lo cambia la física (CarSetup.ConditionFactor), esto es solo visual.
    /// </summary>
    public sealed class WeatherEffects : MonoBehaviour
    {
        public CarController Car;
        public Light Sun;
        public string AsphaltMaterialName = "TrackAsphalt";
        // Bruma con sol (perspectiva aérea): niebla exponencial, transmitancia e^(−densidad·d); 0 = sin bruma
        public float SunnyHaze = 0f;                                  // 1/m
        public Color HazeColor = new Color(0.72f, 0.78f, 0.86f);

        private Material asphalt, sky;
        private Color dryColor;
        private float drySmoothness;
        private Weather? currentWeather;
        private bool currentWet, currentNight;

        private void Start()
        {
            if (Car == null) Car = FindFirstObjectByType<CarController>();
            if (Sun == null)
                foreach (Light l in FindObjectsByType<Light>(FindObjectsSortMode.None))
                    if (l.type == LightType.Directional) { Sun = l; break; }
            CloneAsphalt();
            if (RenderSettings.skybox != null)
            {
                sky = new Material(RenderSettings.skybox);
                RenderSettings.skybox = sky;
            }
            gameObject.AddComponent<RainEffects>().Car = Car;
        }

        private void OnDestroy()
        {
            if (asphalt != null) Destroy(asphalt);
            if (sky != null) Destroy(sky);
        }

        /// <summary>Copia el material del asfalto para no tocar el asset al mojarlo.</summary>
        private void CloneAsphalt()
        {
            foreach (MeshRenderer r in FindObjectsByType<MeshRenderer>(FindObjectsSortMode.None))
            {
                Material m = r.sharedMaterial;
                if (m == null || (m != asphalt && m.name != AsphaltMaterialName)) continue;
                if (asphalt == null)
                {
                    asphalt = new Material(m) { name = AsphaltMaterialName };
                    dryColor = asphalt.GetColor("_BaseColor");
                    drySmoothness = asphalt.GetFloat("_Smoothness");
                }
                r.sharedMaterial = asphalt;
            }
        }

        private void Update()
        {
            if (Car == null) return;
            Weather weather = Car.Setup.Weather;
            bool wet = Car.Setup.WetTrack, night = GameSettings.Night;
            if (weather != currentWeather || wet != currentWet || night != currentNight) Apply(weather, wet, night);
        }

        private void Apply(Weather weather, bool wet, bool night)
        {
            currentWeather = weather;
            currentWet = wet;
            currentNight = night;

            // Luz del sol, cielo y niebla
            float sunIntensity = weather == Weather.Sunny ? 1.2f : weather == Weather.Cloudy ? 0.55f : 0.35f;
            if (Sun != null)
            {
                Sun.intensity = sunIntensity;
                Sun.color = weather == Weather.Sunny ? new Color(1f, 0.96f, 0.88f) : new Color(0.85f, 0.88f, 0.95f);
                Sun.shadowStrength = weather == Weather.Sunny ? 1f : 0.35f;
            }
            RenderSettings.ambientMode = AmbientMode.Trilight;
            float a = weather == Weather.Sunny ? 1f : weather == Weather.Cloudy ? 0.8f : 0.65f;
            RenderSettings.ambientSkyColor = new Color(0.55f, 0.6f, 0.7f) * a;
            RenderSettings.ambientEquatorColor = new Color(0.42f, 0.44f, 0.45f) * a;
            RenderSettings.ambientGroundColor = new Color(0.25f, 0.25f, 0.22f) * a;
            RenderSettings.fog = weather != Weather.Sunny || SunnyHaze > 0f;
            RenderSettings.fogMode = FogMode.Exponential;
            RenderSettings.fogDensity = weather == Weather.Sunny ? SunnyHaze : weather == Weather.Cloudy ? 0.0025f : 0.006f;
            RenderSettings.fogColor = weather == Weather.Sunny ? HazeColor
                : weather == Weather.Cloudy ? new Color(0.62f, 0.65f, 0.7f) : new Color(0.5f, 0.53f, 0.58f);
            if (sky != null)
            {
                if (sky.HasProperty("_Exposure")) sky.SetFloat("_Exposure", weather == Weather.Sunny ? 1f : weather == Weather.Cloudy ? 0.55f : 0.4f);
                if (sky.HasProperty("_Tint")) sky.SetColor("_Tint", weather == Weather.Sunny ? new Color(0.5f, 0.5f, 0.5f) : new Color(0.42f, 0.44f, 0.48f));
            }

            // Noche: la luna en vez del sol y poco ambiente, lo justo para adivinar el circuito fuera de los faros
            if (night)
            {
                if (Sun != null)
                {
                    Sun.intensity = weather == Weather.Sunny ? 0.28f : 0.14f;
                    Sun.color = new Color(0.55f, 0.65f, 1f);
                }
                RenderSettings.ambientSkyColor = new Color(0.15f, 0.18f, 0.28f);
                RenderSettings.ambientEquatorColor = new Color(0.11f, 0.13f, 0.19f);
                RenderSettings.ambientGroundColor = new Color(0.06f, 0.06f, 0.07f);
                RenderSettings.fogColor = new Color(0.03f, 0.04f, 0.07f);
                if (sky != null)
                {
                    if (sky.HasProperty("_Exposure")) sky.SetFloat("_Exposure", 0.14f);
                    if (sky.HasProperty("_Tint")) sky.SetColor("_Tint", new Color(0.3f, 0.38f, 0.6f));
                }
            }
            RenderSettings.reflectionIntensity = night ? 0.2f : 1f;

            // Asfalto mojado: más oscuro y casi espejado
            if (asphalt != null)
            {
                // El asfalto propio se moja con el mapa de agua; esto es para el material estándar
                asphalt.SetColor("_BaseColor", wet ? dryColor * 0.55f : dryColor);
                asphalt.SetFloat("_Smoothness", wet ? 0.88f : drySmoothness);
            }
        }

    }
}
