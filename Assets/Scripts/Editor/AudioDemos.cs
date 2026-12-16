using System;
using System.IO;
using HotLaps.Vehicle;
using UnityEditor;
using UnityEngine;

namespace HotLaps.EditorTools
{
    /// <summary>
    /// Renderiza sin tiempo real las demos de audio a Tools/audio/demos/ (WAV mono) y deja al lado el análisis en txt:
    /// barrido del motor de ralentí al corte con y sin carga, y derrape suave, medio y fuerte.
    /// </summary>
    public static class AudioDemos
    {
        private const int Rate = 44100;
        private const int Block = 512;
        private static string Folder => Path.GetFullPath(Path.Combine(Application.dataPath, "..", "Tools", "audio", "demos"));

        [MenuItem("HotLaps/Demos de audio")]
        public static void RenderAll()
        {
            Directory.CreateDirectory(Folder);
            // Las tres variantes del MX-5 para elegir: a) sintetizador, b) grabaciones actuales, c) grabaciones nuevas
            Physics.CarData mx5 = Physics.CarData.Mx5, e30 = Physics.CarData.E30M3;
            Engine(mx5, "a_sintetizado", null, () => new EngineSynth { Sound = EngineSynth.Mx5 });
            Engine(mx5, "b_grabado", () => EngineAudio.LoadSampler("mx5"), null);
            if (EngineAudio.LoadSampler("mx5_b") != null) Engine(mx5, "c_escort", () => EngineAudio.LoadSampler("mx5_b"), null);
            Engine(e30, "sintetizado", null, () => new EngineSynth { Sound = EngineSynth.E30 });
            Skid("derrape_suave", 0.25f);
            Skid("derrape_medio", 0.6f);
            Skid("derrape_fuerte", 1f);
            Debug.Log("Demos de audio en " + Folder);
        }

        /// <summary>1,5 s de ralentí, 8 s subiendo hasta el corte y 1,5 s en el corte.</summary>
        private static float RpmAt(float t, Physics.CarData car)
        {
            float idle = car.IdleRpm, top = car.RedlineRpm;
            return t < 1.5f ? idle : Mathf.Lerp(idle, top, (t - 1.5f) / 8f);
        }

        private static void Engine(Physics.CarData car, string variant, Func<EngineSampler> sampled, Func<EngineSynth> synthesized)
        {
            foreach (bool load in new[] { true, false })
            {
                EngineSampler sampler = sampled?.Invoke();
                EngineSynth synth = synthesized?.Invoke();
                Render($"motor_{car.Id}_{variant}_{(load ? "con_carga" : "sin_carga")}", 11f, (t, buffer) =>
                {
                    float rpm = RpmAt(t, car);
                    // Igual que EngineAudio: en el corte la carga cae a casi nada
                    float effective = load ? (rpm >= car.RedlineRpm - 50f ? 0.1f : 1f) : 0f;
                    float gain = EngineAudio.DefaultVolume;   // opción de volumen en 50 %
                    if (sampler != null)
                    {
                        sampler.TargetRpm = rpm; sampler.TargetLoad = effective;
                        sampler.TargetGain = gain * EngineAudio.DefaultRecordingGain;
                        sampler.Fill(buffer, 1, Rate);
                    }
                    else
                    {
                        synth.TargetRpm = rpm; synth.TargetLoad = effective; synth.TargetGain = gain;
                        synth.Fill(buffer, 1, Rate);
                    }
                });
            }
        }

        private static void Skid(string name, float level)
        {
            var synth = new CarSoundSynth();
            Render(name, 4f, (t, buffer) =>
            {
                // Entra en 0,3 s, se sostiene y suelta en el último medio segundo
                float envelope = Mathf.Clamp01(t / 0.3f) * Mathf.Clamp01((3.7f - t) / 0.4f);
                synth.Squeal = level * envelope;
                synth.Volume = 0.5f;
                synth.Fill(buffer, 1, Rate);
            });
        }

        private static void Render(string name, float seconds, Action<float, float[]> fill)
        {
            var x = new float[(int)(seconds * Rate)];
            var buffer = new float[Block];
            for (int i = 0; i < x.Length; i += Block)
            {
                fill((float)i / Rate, buffer);
                Array.Copy(buffer, 0, x, i, Math.Min(Block, x.Length - i));
            }
            AudioAnalysis.WriteWav(Path.Combine(Folder, name + ".wav"), x, Rate);
            File.WriteAllText(Path.Combine(Folder, name + ".txt"), AudioAnalysis.Analyze(x, Rate).Report());
        }
    }
}
