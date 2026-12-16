using System;

namespace HotLaps.Vehicle
{
    /// <summary>
    /// Sintetizador del motor (Fase 9c), sin archivos de audio. Corre en el hilo de audio: recibe rpm, carga y corte
    /// y genera muestras. La frecuencia de encendido de un 4 cilindros de 4 tiempos es f = rpm/60 · 4/2 = rpm/30 (Hz):
    /// cada vuelta del cigüeñal encienden dos cilindros. Se suman armónicos de f y medio orden (f/2) para el
    /// "rumble". El acelerador cambia el timbre (más armónicos altos), no el volumen: soltando, el motor sigue
    /// sonando igual de cerca. Un poco de ruido grave pulsado con cada encendido da la textura del escape.
    /// Cada auto tiene su Profile: el B6 del MX-5 es grave y redondo; el S14 del M3 E30 (mariposas individuales,
    /// 16 válvulas) suena más metálico y con el rugido de la admisión, que crece con el acelerador.
    /// </summary>
    public sealed class EngineSynth
    {
        public const int Cylinders = 4;

        public sealed class Profile
        {
            public float[] Harmonics;      // amplitud del armónico k = 1..n de f
            public float HalfOrder;        // amplitud de f/2
            public float ExhaustNoise;     // ruido grave pulsado del escape
            public float ExhaustCutoff;    // Hz, corte del pasa bajos del ruido del escape
            public float Drive;            // saturación con carga: drive = 1 + Drive·carga
            public float IntakeNoise;      // rugido de admisión (ruido pasa banda), escala con la carga
            public float IntakeOrder;      // centro del pasa banda = IntakeOrder·f (Hz)
            public float IntakeQ;          // selectividad del pasa banda
            public float[] CylinderLevels;      // fuerza del escape de cada encendido, en orden de encendido; null = parejos
            public float LowPass;          // Hz, pasa bajos de salida (0 = sin filtro)
        }

        /// <summary>
        /// Mazda B6 1.6, 4 en línea, orden de encendido 1-3-4-2. Los caños del múltiple no miden lo mismo, así que cada
        /// cilindro llega distinto al escape (de ahí el "CylinderLevels", que repite cada dos vueltas del cigüeñal); escape
        /// presente, admisión suave, poca saturación y un pasa bajos para que no silbe arriba.
        /// </summary>
        public static readonly Profile Mx5 = new Profile
        {
            Harmonics = new[] { 1f, 0.6f, 0.38f, 0.2f, 0.1f, 0.05f },
            HalfOrder = 0.22f, ExhaustNoise = 2.4f, ExhaustCutoff = 420f, Drive = 1.6f,
            IntakeNoise = 0.1f, IntakeOrder = 2.5f, IntakeQ = 1.2f,
            CylinderLevels = new[] { 1f, 0.72f, 0.9f, 0.65f },   // cilindros 1, 3, 4 y 2
            LowPass = 2200f
        };

        /// <summary>
        /// BMW S14 2.5: menos medio orden (cigüeñal de carreras, encendido más parejo), armónicos 2 a 5 más fuertes
        /// (timbre metálico), escape más áspero y la admisión de las mariposas individuales alrededor de 3·f.
        /// </summary>
        public static readonly Profile E30 = new Profile
        {
            Harmonics = new[] { 0.85f, 0.75f, 0.6f, 0.45f, 0.3f, 0.18f, 0.1f, 0.05f },
            HalfOrder = 0.18f, ExhaustNoise = 1.4f, ExhaustCutoff = 600f, Drive = 4f,
            IntakeNoise = 0.35f, IntakeOrder = 3f, IntakeQ = 3f
        };

        public static Profile ForCar(string id) => id == "e30" ? E30 : Mx5;

        public Profile Sound = Mx5;   // se elige una vez al crear el auto, antes de que corra el audio

        // Objetivos que escribe el hilo principal (se leen sin bloquear: un float es atómico)
        public volatile float TargetRpm = 850f;
        public volatile float TargetLoad;        // 0..1, acelerador efectivo
        public volatile float TargetGain;        // 0..1, volumen general (0 en pausa)

        private double phase;          // fase de f/2 (ciclos); los armónicos de f son múltiplos de 2·fase
        private float rpm = 850f, load, gain;
        private uint noiseState = 22222u;
        private float noiseLow;        // ruido filtrado (pasa bajos de un polo, grave)
        private float bandLow, bandBand;   // estados del filtro de variable de estado (admisión)
        private float out1, out2;          // pasa bajos de salida (dos polos en serie)

        /// <summary>Frecuencia de encendido (Hz) para unas rpm.</summary>
        public static float FiringFrequency(float rpm) => rpm / 60f * Cylinders / 2f;

        /// <summary>Llena el buffer intercalado de Unity con la misma señal en todos los canales.</summary>
        public void Fill(float[] data, int channels, int sampleRate)
        {
            Profile p = Sound;
            float dt = 1f / sampleRate;
            // Suavizado por muestra para que no haya chasquidos: x += (objetivo − x)·(1 − e^(−dt/τ))
            float kRpm = 1f - (float)Math.Exp(-dt / 0.03f);
            float kLoad = 1f - (float)Math.Exp(-dt / 0.05f);
            float kNoise = 1f - (float)Math.Exp(-dt * 2f * Math.PI * p.ExhaustCutoff);

            for (int i = 0; i < data.Length; i += channels)
            {
                rpm += (TargetRpm - rpm) * kRpm;
                load += (TargetLoad - load) * kLoad;
                gain += (TargetGain - gain) * kLoad;

                float f = FiringFrequency(Math.Max(rpm, 300f));
                phase += 0.5 * f * dt;
                if (phase > 1e6) phase -= Math.Floor(phase);
                double a = 2.0 * Math.PI * phase;   // ángulo de f/2

                float s = p.HalfOrder * (float)Math.Sin(a);
                for (int k = 0; k < p.Harmonics.Length; k++)
                    s += p.Harmonics[k] * (float)Math.Sin(2.0 * (k + 1) * a);

                // Ruido grave (xorshift filtrado) que solo suena en el pulso de cada encendido: textura del escape,
                // no un "viento" continuo. Pulso = max(0, sen(2·ángulo))², uno por encendido.
                noiseState ^= noiseState << 13; noiseState ^= noiseState >> 17; noiseState ^= noiseState << 5;
                float white = noiseState / (float)uint.MaxValue * 2f - 1f;
                noiseLow += (white - noiseLow) * kNoise;
                float pulse = Math.Max(0f, (float)Math.Sin(2.0 * a));
                // Cuál de los cuatro encendidos del ciclo suena: el pulso vale 0 en los bordes, así no hay saltos
                float cylinder = p.CylinderLevels == null ? 1f : p.CylinderLevels[(int)(phase * 2.0) & 3];
                float exhaust = p.ExhaustNoise * noiseLow * pulse * pulse * (0.4f + 0.6f * load) * cylinder;
                // El "golpe" grave de cada encendido (media del pulso² = 1/4, se resta para no sumar continua)
                if (p.CylinderLevels != null) exhaust += 0.22f * (pulse * pulse * cylinder - 0.2f) * (0.5f + 0.5f * load);

                // Admisión: filtro de variable de estado (Chamberlin) con centro fc = IntakeOrder·f.
                // g = 2·sen(π·fc/fs); paso alto = x − bajo − band/Q; band += g·alto; bajo += g·band.
                float intake = 0f;
                if (p.IntakeNoise > 0f)
                {
                    float fc = Math.Min(p.IntakeOrder * f, 0.2f * sampleRate);
                    float g = 2f * (float)Math.Sin(Math.PI * fc / sampleRate);
                    float high = white - bandLow - bandBand / p.IntakeQ;
                    bandBand += g * high;
                    bandLow += g * bandBand;
                    intake = p.IntakeNoise * bandBand * load * (0.6f + 0.4f * pulse);
                }

                // Con carga el motor suena más áspero (saturación suave con tanh); la ganancia de salida
                // compensa la compresión de tanh para que el volumen quede casi igual con o sin acelerador.
                float drive = 1f + p.Drive * load;
                float v = (float)Math.Tanh(s * 0.35f * drive) / (float)Math.Tanh(0.35f * drive) * 0.8f + exhaust + intake;
                v *= gain * (0.85f + 0.15f * load);
                if (p.CylinderLevels != null) v *= 0.8f;   // con los golpes de escape el pico crece: se compensa
                if (p.LowPass > 0f)
                {
                    float k = 1f - (float)Math.Exp(-dt * 2f * Math.PI * p.LowPass);
                    out1 += (v - out1) * k;
                    out2 += (out1 - out2) * k;
                    v = out2;
                }

                for (int c = 0; c < channels; c++) data[i + c] = v;
            }
        }
    }
}
