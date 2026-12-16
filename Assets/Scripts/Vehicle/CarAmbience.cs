using HotLaps.Track;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace HotLaps.Vehicle
{
    /// <summary>
    /// Iluminación que viaja con el auto (bloque E): una luz suave en el habitáculo, una sonda de reflexión
    /// (solo en calidad Alta, se captura una vez al cargar: actualizarla en carrera costaba tirones) y más exposición cuando la cámara está adentro.
    /// </summary>
    public sealed class CarAmbience : MonoBehaviour
    {
        public float CabinIntensity = 0.12f;       // luz puntual sin sombras
        public float InteriorExposure = 0.15f;     // EV extra en las cámaras interiores

        private Light cabin;
        private Volume volume;
        private VolumeProfile profile;
        private CameraRig rig;

        private void Start()
        {
            bool e30 = Physics.CarSpecs.Current.Id == "e30";
            if (e30) { CabinIntensity = 0.45f; InteriorExposure = 0.55f; }

            cabin = new GameObject("CabinLight").AddComponent<Light>();
            cabin.transform.SetParent(transform, false);
            cabin.transform.localPosition = e30 ? new Vector3(-0.05f, 1.2f, -0.45f) : new Vector3(-0.05f, 1.25f, -0.55f);
            cabin.type = LightType.Point;
            cabin.color = new Color(0.92f, 0.95f, 1f);
            cabin.range = 1.6f;                    // m: no sale del habitáculo
            cabin.shadows = LightShadows.None;

            if (GameSettings.Quality >= 2)
            {
                QualitySettings.realtimeReflectionProbes = true;
                probe = new GameObject("CarProbe").AddComponent<ReflectionProbe>();
                probe.transform.SetParent(transform, false);
                probe.transform.localPosition = new Vector3(0f, 1.6f, 0f);
                probe.mode = ReflectionProbeMode.Realtime;
                probe.refreshMode = ReflectionProbeRefreshMode.ViaScripting;
                probe.resolution = 128;
                probe.size = new Vector3(5f, 4f, 7f);     // m: solo alcanza al auto
                probe.nearClipPlane = 1.4f;               // así no se ve a sí mismo
                probe.farClipPlane = 600f;
                probe.shadowDistance = 0f;
                probe.importance = 10;
                probe.RenderProbe();
            }

            if (FindFirstObjectByType<TrackLook>() != null)
            {
                TrackLook look = FindFirstObjectByType<TrackLook>();
                profile = ScriptableObject.CreateInstance<VolumeProfile>();
                profile.Add<ColorAdjustments>().postExposure.Override(look.PostExposure + InteriorExposure);
                volume = new GameObject("InteriorExposure").AddComponent<Volume>();
                volume.transform.SetParent(transform, false);
                volume.isGlobal = true;
                volume.priority = 2f;              // por encima del look de la pista
                volume.sharedProfile = profile;
                volume.weight = 0f;
            }
        }

        private ReflectionProbe probe;
        private CarController car;
        private bool night;
        private int renderIn;

        private void LateUpdate()
        {
            if (cabin == null) return;
            // La sonda del auto se vuelve a sacar al cambiar de día a noche (unos cuadros después, ya con el cielo nuevo)
            if (car == null) car = GetComponent<CarController>();
            if (car != null && GameSettings.Night != night) { night = GameSettings.Night; renderIn = 3; }
            if (renderIn > 0 && --renderIn == 0 && probe != null) probe.RenderProbe();
            cabin.intensity = CabinIntensity;
            if (rig == null && Camera.main != null) rig = Camera.main.GetComponent<CameraRig>();
            if (volume != null) volume.weight = rig != null && rig.enabled && rig.IsInside ? 1f : 0f;
        }

        private void OnDestroy()
        {
            if (profile != null) Destroy(profile);
        }
    }
}
