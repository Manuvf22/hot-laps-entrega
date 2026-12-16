using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;

namespace HotLaps.EditorTools
{
    /// <summary>
    /// Análisis de una señal mono para las demos: clics y discontinuidades, tonos puros y nivel. Sirve para comparar
    /// variantes, no reemplaza escucharlas.
    /// </summary>
    public static class AudioAnalysis
    {
        public sealed class Result
        {
            public int Clicks, Clipped;
            public float PeakDb, RmsDb;
            public float HighTonePercent;      // % de ventanas con un tono puro sobre 2 kHz
            public float HighToneHz;
            public float TonePercent;          // % de ventanas con un tono puro en cualquier frecuencia sobre 300 Hz
            public float ToneHz, ToneDb;       // el más destacado y cuántos dB sobresale de su entorno (promedio)
            public float Flatness;             // planitud espectral 300-6000 Hz: 0 tono puro, ~0,56 ruido blanco

            public string Report()
            {
                string F(float v, string f = "0.0") => v.ToString(f, CultureInfo.InvariantCulture);
                var s = new StringBuilder();
                s.AppendLine($"nivel: pico {F(PeakDb)} dBFS, RMS {F(RmsDb)} dBFS, muestras saturadas {Clipped}");
                s.AppendLine($"clics y discontinuidades: {Clicks}");
                s.AppendLine($"tonos puros sobre 2 kHz: {F(HighTonePercent, "0")} % del tiempo" +
                             (HighTonePercent > 0f ? $" (alrededor de {F(HighToneHz, "0")} Hz)" : ""));
                s.AppendLine($"tono más destacado (>300 Hz): {F(ToneHz, "0")} Hz, +{F(ToneDb, "0")} dB, {F(TonePercent, "0")} % del tiempo");
                s.AppendLine($"planitud espectral 300-6000 Hz: {F(Flatness, "0.000")} (cerca de 0 = chiflido; alta = ruido)");
                return s.ToString();
            }
        }

        private const int Window = 4096;
        private const float ProminenceDb = 18f;    // cuánto tiene que sobresalir un pico para contar como tono puro

        public static Result Analyze(float[] x, int rate)
        {
            var r = new Result();
            double sum = 0;
            float peak = 0f;
            foreach (float v in x)
            {
                sum += v * v;
                peak = Math.Max(peak, Math.Abs(v));
                if (Math.Abs(v) >= 0.999f) r.Clipped++;
            }
            r.PeakDb = Db(peak);
            r.RmsDb = Db((float)Math.Sqrt(sum / Math.Max(1, x.Length)));
            r.Clicks = Clicks(x, rate);
            Tones(x, rate, r);
            return r;
        }

        private static float Db(float v) => 20f * (float)Math.Log10(Math.Max(v, 1e-9f));

        /// <summary>
        /// Un clic es un salto de la segunda diferencia mucho mayor que lo habitual alrededor: |d²| &gt; 12 veces el RMS
        /// de d² en ±10 ms y más de 0,08 (en escala −1..1). Los que caen a menos de 5 ms cuentan como uno.
        /// </summary>
        private static int Clicks(float[] x, int rate)
        {
            int n = x.Length;
            if (n < 4) return 0;
            var d = new double[n];
            for (int i = 2; i < n; i++) d[i] = x[i] - 2.0 * x[i - 1] + x[i - 2];
            var acc = new double[n + 1];
            for (int i = 0; i < n; i++) acc[i + 1] = acc[i] + d[i] * d[i];
            int half = rate / 100, gap = rate / 200, last = -gap, count = 0;
            for (int i = 2; i < n; i++)
            {
                double value = Math.Abs(d[i]);
                if (value < 0.08) continue;
                int a = Math.Max(0, i - half), b = Math.Min(n, i + half);
                double local = Math.Sqrt(Math.Max(0, acc[b] - acc[a] - d[i] * d[i]) / Math.Max(1, b - a - 1));
                if (value <= 12.0 * local) continue;
                if (i - last >= gap) count++;
                last = i;
            }
            return count;
        }

        private static void Tones(float[] x, int rate, Result r)
        {
            var window = new double[Window];
            for (int i = 0; i < Window; i++) window[i] = 0.5 - 0.5 * Math.Cos(2 * Math.PI * i / (Window - 1));
            var re = new double[Window];
            var im = new double[Window];
            var power = new double[Window / 2];
            int frames = 0, high = 0, tonal = 0;
            double flatness = 0, highHz = 0;
            var tones = new Dictionary<int, (int count, double db, double hz)>();

            for (int start = 0; start + Window <= x.Length; start += Window / 2)
            {
                double energy = 0;
                for (int i = 0; i < Window; i++)
                {
                    re[i] = x[start + i] * window[i];
                    im[i] = 0;
                    energy += re[i] * re[i];
                }
                if (energy / Window < 1e-7) continue;      // silencio
                Fft(re, im);
                double max = 0;
                for (int k = 0; k < Window / 2; k++)
                {
                    power[k] = re[k] * re[k] + im[k] * im[k] + 1e-12;
                    max = Math.Max(max, power[k]);
                }
                frames++;

                int lo = 300 * Window / rate, hi = Math.Min(Window / 2 - 1, 6000 * Window / rate);
                double logSum = 0, linSum = 0;
                for (int k = lo; k < hi; k++) { logSum += Math.Log(power[k]); linSum += power[k]; }
                flatness += Math.Exp(logSum / (hi - lo)) / (linSum / (hi - lo));

                double bestDb = 0, bestHz = 0, bestHigh = 0, bestHighHz = 0;
                var around = new List<double>(101);
                for (int k = lo; k < Window / 2 - 2; k++)
                {
                    // Pico local y audible: no más de 30 dB debajo del pico de la ventana
                    if (power[k] < power[k - 1] || power[k] < power[k + 1] || power[k] < max * 1e-3) continue;
                    around.Clear();
                    for (int j = Math.Max(1, k - 50); j <= Math.Min(Window / 2 - 1, k + 50); j++) around.Add(power[j]);
                    around.Sort();
                    double db = 10 * Math.Log10(power[k] / around[around.Count / 2]);
                    if (db < ProminenceDb) continue;
                    double hz = (double)k * rate / Window;
                    if (db > bestDb) { bestDb = db; bestHz = hz; }
                    if (hz > 2000 && db > bestHigh) { bestHigh = db; bestHighHz = hz; }
                }
                if (bestHigh > 0) { high++; highHz += bestHighHz; }
                if (bestDb > 0)
                {
                    tonal++;
                    int bin = (int)Math.Round(Math.Log(bestHz) * 12);    // agrupa por cercanía (~8 %)
                    tones.TryGetValue(bin, out var t);
                    tones[bin] = (t.count + 1, t.db + bestDb, t.hz + bestHz);
                }
            }
            if (frames == 0) return;
            r.Flatness = (float)(flatness / frames);
            r.HighTonePercent = 100f * high / frames;
            r.HighToneHz = high > 0 ? (float)(highHz / high) : 0f;
            r.TonePercent = 100f * tonal / frames;
            int most = 0;
            foreach (var t in tones.Values)
                if (t.count > most) { most = t.count; r.ToneHz = (float)(t.hz / t.count); r.ToneDb = (float)(t.db / t.count); }
        }

        /// <summary>FFT radix 2 en el lugar (el largo tiene que ser potencia de 2).</summary>
        private static void Fft(double[] re, double[] im)
        {
            int n = re.Length;
            for (int i = 1, j = 0; i < n; i++)
            {
                int bit = n >> 1;
                for (; (j & bit) != 0; bit >>= 1) j ^= bit;
                j |= bit;
                if (i < j) { (re[i], re[j]) = (re[j], re[i]); (im[i], im[j]) = (im[j], im[i]); }
            }
            for (int len = 2; len <= n; len <<= 1)
            {
                double angle = -2 * Math.PI / len;
                for (int i = 0; i < n; i += len)
                    for (int k = 0; k < len / 2; k++)
                    {
                        double c = Math.Cos(angle * k), s = Math.Sin(angle * k);
                        int a = i + k, b = i + k + len / 2;
                        double tr = re[b] * c - im[b] * s, ti = re[b] * s + im[b] * c;
                        re[b] = re[a] - tr; im[b] = im[a] - ti;
                        re[a] += tr; im[a] += ti;
                    }
            }
        }

        public static void WriteWav(string path, float[] x, int rate)
        {
            using var w = new BinaryWriter(File.Create(path));
            w.Write("RIFF".ToCharArray()); w.Write(36 + x.Length * 2); w.Write("WAVE".ToCharArray());
            w.Write("fmt ".ToCharArray()); w.Write(16); w.Write((short)1); w.Write((short)1);
            w.Write(rate); w.Write(rate * 2); w.Write((short)2); w.Write((short)16);
            w.Write("data".ToCharArray()); w.Write(x.Length * 2);
            foreach (float v in x) w.Write((short)Math.Round(Math.Max(-1f, Math.Min(1f, v)) * 32767f));
        }
    }
}
