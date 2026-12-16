using HotLaps.Physics;
using HotLaps.Track;
using UnityEngine;

namespace HotLaps.Vehicle
{
    /// <summary>Conecta CarSoundSynth con las ruedas: ρ, superficie, velocidad y tope de suspensión.</summary>
    [RequireComponent(typeof(AudioSource))]
    public sealed class CarAudio : MonoBehaviour
    {
        public CarController Car;

        private readonly CarSoundSynth synth = new CarSoundSynth();
        private readonly bool[] onStop = new bool[4];
        private int sampleRate;
        private Kerb kerb;

        private void Awake()
        {
            sampleRate = AudioSettings.outputSampleRate;
            AudioSource source = GetComponent<AudioSource>();
            source.playOnAwake = false;
            source.loop = true;
            source.spatialBlend = 0f;
            source.Play();
            var session = FindFirstObjectByType<TrackSession>();
            kerb = session != null && session.TrackId == TrackCatalog.LagunaSecaId ? Kerb.Teeth : Kerb.Rounded;
        }

        private void Update()
        {
            if (Car == null) return;
            TireModel tire = TireModel.Default;
            float squeal = 0f, curb = 0f, gravel = 0f, grass = 0f, rumble = 0f;
            for (int i = 0; i < Car.Wheels.Length; i++)
            {
                WheelData w = Car.Wheels[i];
                bool stop = w.Grounded && w.Compression > SuspensionModel.BumpStopStart;
                if (stop && !onStop[i]) synth.Bump(0.35f + Mathf.Abs(w.CompressionSpeed));
                onStop[i] = stop;
                if (!w.Grounded) continue;
                float speed = Mathf.Sqrt(w.Vx * w.Vx + w.Vy * w.Vy);
                if (w.Surface == SurfaceType.Curb) rumble += 0.35f * Mathf.Clamp01(speed / 15f);
                if (w.Surface == SurfaceType.Dirt) gravel += 0.25f * Mathf.Clamp01(speed / 20f);
                else if (w.Surface == SurfaceType.Grass) grass += 0.25f * Mathf.Clamp01(speed / 20f);
                else
                {
                    // ρ = 1 es el pico de agarre: de 1 en adelante la goma chilla. Casi quieto no suena.
                    float rho = tire.CombinedSlip(w.Tire.SlipRatio, w.Tire.TanSlipAngle);
                    float level = Mathf.Clamp01((rho - 0.95f) / 0.8f) * Mathf.Clamp01((speed - 2f) / 6f);
                    if (level <= squeal) continue;
                    squeal = level;   // manda la rueda que más desliza
                    curb = w.Surface == SurfaceType.Curb ? 1f : 0f;
                }
            }
            synth.Squeal = squeal;
            synth.Curb = curb;
            synth.Rumble = rumble;
            synth.RumbleHz = Car.Speed / KerbProfile.Pitch(kerb);
            synth.Gravel = gravel;
            synth.Grass = grass;
            synth.Wind = Mathf.Clamp01(Car.Speed * Car.Speed / (55f * 55f));   // presión dinámica: crece con v²
            synth.Volume = Time.timeScale > 0f ? GameSettings.EngineVolume : 0f;
        }

        private void OnAudioFilterRead(float[] data, int channels) => synth.Fill(data, channels, sampleRate);
    }
}
