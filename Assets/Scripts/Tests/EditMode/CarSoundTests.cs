using System.Linq;
using HotLaps.Vehicle;
using NUnit.Framework;
using UnityEngine;

namespace HotLaps.Tests
{
    public class CarSoundTests
    {
        private static float Peak(System.Action<CarSoundSynth> set)
        {
            var synth = new CarSoundSynth { Volume = 1f };
            set(synth);
            var data = new float[48000];
            synth.Fill(data, 1, 48000);
            Assert.IsFalse(data.Any(float.IsNaN));
            return data.Max(Mathf.Abs);
        }

        [Test]
        public void EachNoiseSoundsOnlyWhenAsked()
        {
            Assert.AreEqual(0f, Peak(s => { }), 1e-6f);
            Assert.Greater(Peak(s => s.Squeal = 1f), 0.05f);
            Assert.Greater(Peak(s => s.Gravel = 1f), 0.05f);
            Assert.Greater(Peak(s => s.Grass = 1f), 0.05f);
            Assert.Greater(Peak(s => s.Wind = 1f), 0.05f);
            Assert.Greater(Peak(s => s.Bump(1f)), 0.05f);
        }

        /// <summary>El derrape es ruido de goma, no un silbido: sin un tono puro que se sostenga.</summary>
        [TestCase(0.25f)]
        [TestCase(1f)]
        public void SkidIsNoiseNotAWhistle(float level)
        {
            var synth = new CarSoundSynth { Volume = 0.5f, Squeal = level };
            var data = new float[44100 * 3];
            synth.Fill(data, 1, 44100);
            HotLaps.EditorTools.AudioAnalysis.Result r = HotLaps.EditorTools.AudioAnalysis.Analyze(data, 44100);
            Assert.Less(r.TonePercent, 10f, $"tono en {r.ToneHz:0} Hz");
            Assert.Greater(r.Flatness, 0.05f);
            Assert.AreEqual(0, r.Clicks);
        }

        [TestCase("mx5")]
        [TestCase("mx5_b")]
        public void Mx5HasRecordedLoopsFromIdleToRedline(string set)
        {
            var on = new System.Collections.Generic.List<float>();
            foreach (AudioClip clip in Resources.LoadAll<AudioClip>(EngineAudio.LoopFolder + "/" + set))
                if (EngineSampler.TryParseName(clip.name, out bool onLoad, out float rpm) && onLoad) on.Add(rpm);
            Assert.LessOrEqual(on.Min(), 1400f);
            Assert.GreaterOrEqual(on.Max(), 7000f);
        }

        [Test]
        public void SamplerWithOnlyOnLoopsKeepsTheRecordedPitch()
        {
            // Rampa de 0 a 1 en 1000 muestras: a las rpm de la grabación, cada muestra de salida avanza una
            var ramp = Enumerable.Range(0, 1000).Select(i => i / 1000f).ToArray();
            var sampler = new EngineSampler { TargetRpm = 850f, TargetLoad = 1f, TargetGain = 1f };
            var loop = new EngineSampler.Loop { Rpm = 850f, OnLoad = true, Samples = ramp, SampleRate = 48000 };
            sampler.Add(loop);
            sampler.Fill(new float[500], 1, 48000);
            Assert.AreEqual(500.0, loop.Position, 1.0);
        }

        [Test]
        public void CurbShakeGrowsWithSpeed()
        {
            Assert.AreEqual(0f, CameraRig.CurbShake(0f), 1e-6f);
            Assert.Greater(CameraRig.CurbShake(40f), CameraRig.CurbShake(10f));
        }
    }
}
