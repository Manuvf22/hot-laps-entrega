using System;

namespace HotLaps.Vehicle
{
    /// <summary>
    /// Ruidos del auto generados por código: chillido de cubiertas, rodar sobre tierra y pasto, viento y golpe al tope de
    /// suspensión. El hilo principal pone los volúmenes (0..1) y el de audio llena el buffer.
    /// </summary>
    public sealed class CarSoundSynth
    {
        public float Squeal;       // 0..1
        public float Curb;         // 0..1, parte del derrape que es sobre un piano: suena más grave y áspero
        public float Gravel;       // 0..1, rodando sobre tierra
        public float Grass;        // 0..1, rodando sobre pasto
        public float Wind;         // 0..1
        public float Volume;       // 0..1
        public float Rumble;       // 0..1, ruedas sobre un piano
        public float RumbleHz;     // crestas por segundo: v / paso del piano
        private float rumble, rumblePhase;
        private float bump;        // pedido de golpe (0..1), lo consume el hilo de audio

        private float squeal, gravel, grass, wind;
        private float bumpLevel, bumpPhase, curb;
        private float low1, band1, low2, band2, rough, wander, lowGravel, lowGrass, lowWind, lowBump;
        private uint seed = 12345u;

        public void Bump(float strength) => bump = Math.Max(bump, Math.Min(1f, strength));

        // Ruido blanco en [−1, 1] (xorshift, sin reservar memoria en el hilo de audio)
        private float Noise()
        {
            seed ^= seed << 13; seed ^= seed >> 17; seed ^= seed << 5;
            return seed / (float)uint.MaxValue * 2f - 1f;
        }

        public void Fill(float[] data, int channels, int sampleRate)
        {
            float dt = 1f / sampleRate;
            float smooth = 1f - (float)Math.Exp(-dt / 0.04f);
            if (bump > 0f) { bumpLevel = Math.Max(bumpLevel, bump); bump = 0f; bumpPhase = 0f; }
            for (int i = 0; i < data.Length; i += channels)
            {
                squeal += (Squeal - squeal) * smooth;
                gravel += (Gravel - gravel) * smooth;
                grass += (Grass - grass) * smooth;
                wind += (Wind - wind) * smooth;
                float n = Noise(), sample = 0f;

                // Derrape: la goma agarra y se suelta muchas veces por segundo (stick-slip), así que es ruido y no un tono.
                // Ruido por dos pasa banda anchos (Q = 2) cuyos centros se mueven al azar, con la amplitud modulada por
                // otro ruido lento (~30 Hz) que da la aspereza. Sobre un piano los centros bajan un 25 %.
                curb += (Curb - curb) * smooth;
                wander += (Noise() - wander) * 6f * dt;
                rough += (Noise() - rough) * 190f * dt;
                float shift = (1f - 0.25f * curb) * (1f + Math.Max(-0.25f, Math.Min(0.25f, 8f * wander)));
                float f1 = 2f * (float)Math.Sin(Math.PI * (520f + 180f * squeal) * shift * dt);
                float f2 = 2f * (float)Math.Sin(Math.PI * (1150f + 300f * squeal) * shift * dt);
                low1 += f1 * band1;
                band1 += f1 * (n - low1 - 0.5f * band1);
                low2 += f2 * band2;
                band2 += f2 * (n - low2 - 0.5f * band2);
                float grain = Math.Max(0.2f, 1f + 9f * rough);
                sample += squeal * squeal * grain * (0.26f * band1 + 0.14f * band2);

                // Tierra: ruido medio con piedritas sueltas; pasto: ruido grave y opaco
                lowGravel += (n - lowGravel) * 0.18f;
                float stones = Math.Abs(n) > 0.995f ? n * 2.5f : 0f;
                sample += gravel * (0.55f * lowGravel + 0.25f * stones);
                lowGrass += (n - lowGrass) * 0.05f;
                sample += grass * 0.9f * lowGrass;

                // Viento: ruido muy filtrado
                lowWind += (n - lowWind) * 0.025f;
                sample += wind * 1.3f * lowWind;

                // Pianos: un golpe sordo por cada cresta que pasa bajo la rueda
                rumble += (Rumble - rumble) * smooth;
                if (rumble > 0.001f)
                {
                    rumblePhase = (rumblePhase + RumbleHz * dt) % 1f;
                    float hit = (float)Math.Exp(-6f * rumblePhase);
                    sample += rumble * hit * (0.5f * (float)Math.Sin(2 * Math.PI * 3.0 * rumblePhase) + 0.6f * lowGrass);
                }

                // Golpe de tope: 65 Hz que se apaga en ~0,1 s más un chasquido grave
                if (bumpLevel > 0.001f)
                {
                    bumpPhase = (bumpPhase + 65f * dt) % 1f;
                    lowBump += (n - lowBump) * 0.1f;
                    sample += bumpLevel * (0.6f * (float)Math.Sin(2 * Math.PI * bumpPhase) + 0.5f * lowBump);
                    bumpLevel *= 1f - dt / 0.07f;
                }

                sample *= Volume;
                sample = Math.Max(-1f, Math.Min(1f, sample));
                for (int c = 0; c < channels; c++) data[i + c] = sample;
            }
        }
    }
}
