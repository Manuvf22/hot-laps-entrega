using HotLaps.Vehicle;
using UnityEngine;

namespace HotLaps.UI
{
    /// <summary>Sonidos cortos del menú, generados por código: uno al mover el foco y otro al elegir.</summary>
    public static class UiSound
    {
        private const int Rate = 44100;   // muestras por segundo

        private static AudioSource source;
        private static AudioClip move, select;

        public static void Move() => Play(ref move, 1400f, 1400f, 0.035f, 0.18f);

        public static void Select() => Play(ref select, 700f, 1050f, 0.09f, 0.30f);

        private static void Play(ref AudioClip clip, float from, float to, float seconds, float volume)
        {
            if (!Application.isPlaying) return;
            if (source == null)
            {
                var go = new GameObject("UiSound");
                Object.DontDestroyOnLoad(go);
                source = go.AddComponent<AudioSource>();
                source.playOnAwake = false;
                source.ignoreListenerPause = true;   // se oye con el juego en pausa
            }
            if (clip == null) clip = Blip(from, to, seconds);
            source.PlayOneShot(clip, volume * Mathf.Clamp01(2f * GameSettings.EngineVolume));
        }

        /// <summary>
        /// Seno cuya frecuencia pasa de f0 a f1 (Hz), con envolvente (1 − t/T)² para que no haga clic al cortar.
        /// La fase es la integral de la frecuencia: φ += 2π·f/Rate.
        /// </summary>
        private static AudioClip Blip(float f0, float f1, float seconds)
        {
            int n = Mathf.RoundToInt(seconds * Rate);
            var data = new float[n];
            float phase = 0f;
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)n;
                phase += 2f * Mathf.PI * Mathf.Lerp(f0, f1, t) / Rate;
                float attack = Mathf.Min(1f, i / (0.002f * Rate));
                data[i] = Mathf.Sin(phase) * (1f - t) * (1f - t) * attack;
            }
            AudioClip clip = AudioClip.Create("blip", n, 1, Rate, false);
            clip.SetData(data, 0);
            return clip;
        }
    }
}
