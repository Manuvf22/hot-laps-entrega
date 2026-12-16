using System;
using System.Collections.Generic;

namespace HotLaps.Vehicle
{
    /// <summary>
    /// Motor con grabaciones (Fase 9d). Cada loop está grabado a unas rpm fijas, con carga ("on") o sin carga ("off").
    /// Para las rpm actuales se toman los dos loops vecinos de cada grupo y se los reproduce con tono
    /// p = rpm / rpm_grabación (avanzar p muestras por muestra estira o comprime la grabación). Entre los dos vecinos
    /// y entre carga y sin carga se mezcla con potencia constante: g₁ = cos(u·π/2), g₂ = sin(u·π/2).
    /// Corre en el hilo de audio, como EngineSynth.
    /// </summary>
    public sealed class EngineSampler
    {
        public sealed class Loop
        {
            public float Rpm;
            public bool OnLoad;
            public float[] Samples;    // mono
            public int SampleRate;
            public double Position;    // muestras (fraccionaria)
        }

        private readonly List<Loop> on = new List<Loop>();
        private readonly List<Loop> off = new List<Loop>();

        public volatile float TargetRpm = 850f;
        public volatile float TargetLoad;
        public volatile float TargetGain;

        private float rpm = 850f, load, gain;

        public bool HasLoops => on.Count + off.Count > 0;

        public void Add(Loop loop)
        {
            List<Loop> list = loop.OnLoad ? on : off;
            list.Add(loop);
            list.Sort((a, b) => a.Rpm.CompareTo(b.Rpm));
        }

        /// <summary>
        /// Lee "on_3000" / "off_3000" (también "on-3000", "ON_3000rpm"): carga y rpm de la grabación.
        /// </summary>
        public static bool TryParseName(string name, out bool onLoad, out float loopRpm)
        {
            onLoad = false;
            loopRpm = 0f;
            string n = name.ToLowerInvariant();
            if (n.StartsWith("on")) onLoad = true;
            else if (!n.StartsWith("off")) return false;
            int start = onLoad ? 2 : 3;
            int i = start;
            while (i < n.Length && !char.IsDigit(n[i])) i++;
            int j = i;
            while (j < n.Length && char.IsDigit(n[j])) j++;
            return j > i && float.TryParse(n.Substring(i, j - i), System.Globalization.NumberStyles.Integer,
                System.Globalization.CultureInfo.InvariantCulture, out loopRpm) && loopRpm > 0f;
        }

        public void Fill(float[] data, int channels, int outputRate)
        {
            float dt = 1f / outputRate;
            float kRpm = 1f - (float)Math.Exp(-dt / 0.03f);
            float kLoad = 1f - (float)Math.Exp(-dt / 0.05f);
            List<Loop> onSet = on.Count > 0 ? on : off;
            List<Loop> offSet = off.Count > 0 ? off : on;

            for (int i = 0; i < data.Length; i += channels)
            {
                rpm += (TargetRpm - rpm) * kRpm;
                load += (TargetLoad - load) * kLoad;
                gain += (TargetGain - gain) * kLoad;

                float vOn = Blend(onSet, rpm, outputRate);
                // Con un solo grupo no se lee dos veces: cada lectura avanza el loop y duplicaría el tono
                float vOff = offSet == onSet ? vOn : Blend(offSet, rpm, outputRate);
                float u = load * (float)Math.PI * 0.5f;
                float v = (vOff * (float)Math.Cos(u) + vOn * (float)Math.Sin(u)) * gain;
                for (int c = 0; c < channels; c++) data[i + c] = v;
            }
        }

        /// <summary>Mezcla de los dos loops que rodean a las rpm, cada uno con su tono.</summary>
        private static float Blend(List<Loop> loops, float rpm, int outputRate)
        {
            if (loops.Count == 1) return Read(loops[0], rpm, outputRate);
            int hi = 0;
            while (hi < loops.Count && loops[hi].Rpm < rpm) hi++;
            if (hi == 0) { Advance(loops, 1, rpm, outputRate); return Read(loops[0], rpm, outputRate); }
            if (hi == loops.Count) { Advance(loops, hi - 2, rpm, outputRate); return Read(loops[hi - 1], rpm, outputRate); }
            Loop a = loops[hi - 1], b = loops[hi];
            float u = (rpm - a.Rpm) / (b.Rpm - a.Rpm) * (float)Math.PI * 0.5f;
            return Read(a, rpm, outputRate) * (float)Math.Cos(u) + Read(b, rpm, outputRate) * (float)Math.Sin(u);
        }

        /// <summary>Un loop que no suena igual avanza, así al entrar no arranca siempre desde el mismo punto.</summary>
        private static void Advance(List<Loop> loops, int index, float rpm, int outputRate)
        {
            if (index >= 0 && index < loops.Count) Read(loops[index], rpm, outputRate);
        }

        /// <summary>Muestra interpolada linealmente y avance de p·(fs_loop / fs_salida) muestras.</summary>
        private static float Read(Loop loop, float rpm, int outputRate)
        {
            float[] s = loop.Samples;
            int n = s.Length;
            int k = (int)loop.Position;
            float frac = (float)(loop.Position - k);
            float value = s[k % n] + (s[(k + 1) % n] - s[k % n]) * frac;
            double step = rpm / loop.Rpm * loop.SampleRate / outputRate;
            loop.Position += step;
            if (loop.Position >= n) loop.Position -= n * Math.Floor(loop.Position / n);
            return value;
        }
    }
}
