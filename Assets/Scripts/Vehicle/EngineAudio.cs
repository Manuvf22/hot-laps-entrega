using System.Collections.Generic;
using HotLaps.Physics;
using UnityEngine;

namespace HotLaps.Vehicle
{
    /// <summary>
    /// Sonido del motor (Fase 9c/9d): pasa rpm, acelerador y corte de la planta motriz al generador de audio.
    /// Si hay loops grabados en Resources/Engine/&lt;auto&gt; (on_rpm / off_rpm) usa EngineSampler; si no, EngineSynth.
    /// En el corte la carga cae a casi nada, así se escucha el limitador.
    /// </summary>
    [RequireComponent(typeof(AudioSource))]
    public sealed class EngineAudio : MonoBehaviour
    {
        public CarController Car;
        [Range(0f, 1f)] public float Volume = DefaultVolume;

        public const string LoopFolder = "Engine";   // Resources/Engine/<id del auto>
        /// <summary>
        /// Carpeta de loops de cada auto. El MX-5 usa "mx5_b" (Ford Escort 1.6 a fondo, ver Tools/audio/fuentes.json);
        /// los anteriores siguen en "mx5": para volver a ellos alcanza con cambiar esta línea.
        /// </summary>
        public static string LoopSet(string carId) => carId == "mx5" ? "mx5_b" : carId;

        public const float DefaultVolume = 0.5f;          // ganancia con la opción de volumen en 50 %
        public const float DefaultRecordingGain = 2.0f;   // los loops están normalizados más bajo que el sintetizador
        public float RecordingGain = DefaultRecordingGain;

        private readonly EngineSynth synth = new EngineSynth();
        private EngineSampler sampler = new EngineSampler();
        private bool useSampler, recorded;

        /// <summary>true si suenan las grabaciones, false si suena el sintetizador.</summary>
        public bool UsingRecordings => useSampler;
        private int sampleRate;

        private void Awake()
        {
            if (Car == null) Car = GetComponent<CarController>();
            sampleRate = AudioSettings.outputSampleRate;
            synth.Sound = EngineSynth.ForCar(CarSpecs.Current.Id);
            EngineSampler loaded = LoadSampler(LoopSet(CarSpecs.Current.Id));
            recorded = loaded != null;
            if (recorded) sampler = loaded;
            useSampler = recorded && GameSettings.EngineSound == 0;
            AudioSource source = GetComponent<AudioSource>();
            source.playOnAwake = false;
            source.loop = true;
            source.spatialBlend = 0f;   // 2D: el auto del jugador suena igual con cualquier cámara
            source.Play();
        }

        private void Update()
        {
            if (Car == null) return;
            float rpm = Car.Powertrain.EngineRpm;
            float throttle = Car.LastControls.Throttle;
            bool cut = rpm >= CarSpecs.RedlineRpm - 50f && throttle > 0.3f;
            float load = cut ? 0.1f : throttle;
            float gain = Time.timeScale > 0f ? Volume * GameSettings.EngineVolume * 2f : 0f;   // opción 50 % = como antes
            useSampler = recorded && GameSettings.EngineSound == 0;   // se puede cambiar sin recargar la escena
            synth.TargetRpm = sampler.TargetRpm = rpm;
            synth.TargetLoad = sampler.TargetLoad = load;
            synth.TargetGain = gain;
            sampler.TargetGain = gain * RecordingGain;
        }

        private void OnAudioFilterRead(float[] data, int channels)
        {
            if (useSampler) sampler.Fill(data, channels, sampleRate);
            else synth.Fill(data, channels, sampleRate);
        }

        /// <summary>
        /// Muestreador con los loops del auto, o null si no hay grabaciones. Los clips tienen que importarse como
        /// "Decompress On Load" para poder leer las muestras. Lo usan el juego y las demos de audio.
        /// </summary>
        public static EngineSampler LoadSampler(string carId)
        {
            var result = new EngineSampler();
            foreach (EngineSampler.Loop loop in Samples(carId))
                result.Add(new EngineSampler.Loop { Rpm = loop.Rpm, OnLoad = loop.OnLoad, Samples = loop.Samples, SampleRate = loop.SampleRate });
            return result.HasLoops ? result : null;
        }

        private static readonly Dictionary<string, List<EngineSampler.Loop>> cache = new Dictionary<string, List<EngineSampler.Loop>>();

        /// <summary>
        /// Las muestras de cada carpeta se leen una sola vez y quedan en memoria (unos pocos MB); el clip se descarga
        /// enseguida. Así entrar y salir de una pista no vuelve a leer ni a soltar audio en el hilo principal.
        /// </summary>
        private static List<EngineSampler.Loop> Samples(string carId)
        {
            if (cache.TryGetValue(carId, out List<EngineSampler.Loop> list)) return list;
            list = new List<EngineSampler.Loop>();
            foreach (AudioClip clip in Resources.LoadAll<AudioClip>(LoopFolder + "/" + carId))
            {
                if (!EngineSampler.TryParseName(clip.name, out bool onLoad, out float rpm)) continue;
                if (clip.loadType != AudioClipLoadType.DecompressOnLoad) clip.LoadAudioData();
                var raw = new float[clip.samples * clip.channels];
                if (!clip.GetData(raw, 0)) continue;
                var mono = new float[clip.samples];
                for (int i = 0; i < clip.samples; i++)
                {
                    float sum = 0f;
                    for (int c = 0; c < clip.channels; c++) sum += raw[i * clip.channels + c];
                    mono[i] = sum / clip.channels;
                }
                list.Add(new EngineSampler.Loop { Rpm = rpm, OnLoad = onLoad, Samples = mono, SampleRate = clip.frequency });
                clip.UnloadAudioData();
            }
            cache[carId] = list;
            return list;
        }
    }
}
