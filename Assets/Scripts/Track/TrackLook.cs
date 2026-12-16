using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace HotLaps.Track
{
    /// <summary>
    /// Post-procesado de la pista: un Volume global creado al arrancar, con tonemapping ACES, bloom suave,
    /// ajuste de color y viñeta. Cada escena trae sus valores (los pone el constructor de la escena).
    /// La calidad Baja apaga el post-procesado de la cámara (GameSettings.ApplyQuality), así no cuesta nada ahí.
    /// </summary>
    public sealed class TrackLook : MonoBehaviour
    {
        public float PostExposure = 0f;       // EV
        public float Contrast = 10f;          // −100..100
        public float Saturation = 8f;         // −100..100
        public float Temperature = 0f;        // −100..100 (balance de blancos)
        public Color Filter = Color.white;
        public float BloomIntensity = 0.3f;
        public float BloomThreshold = 1.0f;
        public float Vignette = 0.2f;

        private VolumeProfile profile;

        private void Awake()
        {
            profile = ScriptableObject.CreateInstance<VolumeProfile>();
            var tone = profile.Add<Tonemapping>(true);
            tone.mode.Override(TonemappingMode.ACES);

            var color = profile.Add<ColorAdjustments>(true);
            color.postExposure.Override(PostExposure);
            color.contrast.Override(Contrast);
            color.saturation.Override(Saturation);
            color.colorFilter.Override(Filter);

            var white = profile.Add<WhiteBalance>(true);
            white.temperature.Override(Temperature);

            var bloom = profile.Add<Bloom>(true);
            bloom.intensity.Override(BloomIntensity);
            bloom.threshold.Override(BloomThreshold);
            bloom.scatter.Override(0.6f);
            bloom.highQualityFiltering.Override(false);
            bloom.downscale.Override(BloomDownscaleMode.Quarter);   // arranca a ¼ de resolución: menos costo
            bloom.maxIterations.Override(5);

            var vignette = profile.Add<Vignette>(true);
            vignette.intensity.Override(Vignette);
            vignette.smoothness.Override(0.45f);

            var volume = gameObject.AddComponent<Volume>();
            volume.isGlobal = true;
            volume.priority = 1f;
            volume.sharedProfile = profile;
        }

        private void OnDestroy()
        {
            if (profile != null) Destroy(profile);
        }
    }
}
