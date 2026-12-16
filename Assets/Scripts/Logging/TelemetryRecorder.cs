using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace HotLaps.Logging
{
    public struct TelemetrySample
    {
        public float Time;        // s desde el inicio de la vuelta
        public float Distance;    // m desde la meta
        public float Speed;       // m/s
        public float Rpm;
        public int Gear;          // −1 = R, 0 = N
        public float Throttle;    // 0..1
        public float Brake;       // 0..1
        public float Steer;       // −1..1
        public float GLat;        // g
        public float GLong;       // g
    }

    /// <summary>Telemetría de la vuelta en curso a 20 Hz, en memoria hasta que termina la vuelta (R7).</summary>
    public sealed class TelemetryRecorder
    {
        public const float SampleRate = 20f;               // Hz
        public const float SampleInterval = 1f / SampleRate;
        public const string Header = "tiempo,distancia,vel_kmh,rpm,marcha,acelerador,freno,volante,g_lat,g_long";

        private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
        private readonly List<TelemetrySample> samples = new List<TelemetrySample>();
        private float nextSampleTime;

        public IReadOnlyList<TelemetrySample> Samples => samples;

        public void Begin()
        {
            samples.Clear();
            nextSampleTime = 0f;
        }

        /// <summary>¿Toca muestrear con este tiempo de vuelta? Avanza la grilla de 50 ms sin acumular atraso.</summary>
        public bool Due(float lapTime)
        {
            // Tolerancia de 0,1 ms para que el redondeo de float no saltee una muestra justo en la grilla.
            if (lapTime < nextSampleTime - 1e-4f) return false;
            nextSampleTime = (MathF.Floor((lapTime + 1e-4f) / SampleInterval) + 1f) * SampleInterval;
            return true;
        }

        public void Add(TelemetrySample sample) => samples.Add(sample);

        public string ToCsv()
        {
            var sb = new StringBuilder(Header).Append('\n');
            foreach (TelemetrySample s in samples)
            {
                sb.Append(s.Time.ToString("0.000", Inv)).Append(',')
                  .Append(s.Distance.ToString("0.0", Inv)).Append(',')
                  .Append((s.Speed * 3.6f).ToString("0.0", Inv)).Append(',')
                  .Append(s.Rpm.ToString("0", Inv)).Append(',')
                  .Append(s.Gear.ToString(Inv)).Append(',')
                  .Append(s.Throttle.ToString("0.000", Inv)).Append(',')
                  .Append(s.Brake.ToString("0.000", Inv)).Append(',')
                  .Append(s.Steer.ToString("0.000", Inv)).Append(',')
                  .Append(s.GLat.ToString("0.000", Inv)).Append(',')
                  .Append(s.GLong.ToString("0.000", Inv)).Append('\n');
            }
            return sb.ToString();
        }

        /// <summary>
        /// Tiempo de vuelta en que se pasó por la distancia d (s), interpolando linealmente entre muestras:
        /// t = t0 + (t1 − t0)·(d − d0)/(d1 − d0). Antes de la primera muestra se usa (0 m, 0 s) y después de
        /// la última, (largo de la vuelta, tiempo final).
        /// </summary>
        public float TimeAtDistance(float d, float lapLength, float lapTime) =>
            TimeAtDistance(samples, d, lapLength, lapTime);

        /// <summary>Igual que la versión de instancia, sobre las muestras guardadas de una vuelta.</summary>
        public static float TimeAtDistance(IReadOnlyList<TelemetrySample> samples, float d, float lapLength, float lapTime)
        {
            float d0 = 0f, t0 = 0f;
            foreach (TelemetrySample s in samples)
            {
                if (s.Distance >= d) return Lerp(d0, t0, s.Distance, s.Time, d);
                if (s.Distance > d0) { d0 = s.Distance; t0 = s.Time; }
            }
            return Lerp(d0, t0, lapLength, lapTime, d);
        }

        /// <summary>Tiempo de vuelta cada <paramref name="step"/> m; el último punto es la meta (largo, tiempo total).</summary>
        public float[] Checkpoints(float lapLength, float lapTime, float step)
        {
            int n = (int)MathF.Ceiling(lapLength / step - 1e-4f);
            var result = new float[n];
            for (int i = 0; i < n - 1; i++) result[i] = TimeAtDistance((i + 1) * step, lapLength, lapTime);
            result[n - 1] = lapTime;
            return result;
        }

        private static float Lerp(float d0, float t0, float d1, float t1, float d) =>
            d1 - d0 < 1e-6f ? t1 : t0 + (t1 - t0) * (d - d0) / (d1 - d0);
    }
}
