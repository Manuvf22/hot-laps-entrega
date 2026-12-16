using System;

namespace HotLaps.Physics
{
    /// <summary>Tipo de piano: lomos redondeados (circuito propio) o dientes (Laguna Seca).</summary>
    public enum Kerb { Rounded, Teeth }

    /// <summary>
    /// Relieve de los pianos. h(s, a) = H · onda(s) · rampa(a) · rampa(fin), con s la distancia a lo largo (m) y a la
    /// distancia desde el borde del asfalto (m). La malla dibujada y el collider salen de la misma función.
    /// </summary>
    public static class KerbProfile
    {
        public const float Width = 1.2f;      // m
        public const float Ramp = 0.3f;       // m: subida desde el asfalto y bajada hacia afuera, sin escalón
        public const float Smoothed = 0.45f;  // m pegados al asfalto sin relieve: ahí pasa la rueda que solo roza el piano
        public const float EndRamp = 2f;      // m: el relieve crece y muere en los extremos del piano

        public static float MaxHeight(Kerb kerb) => 0.021f;                  // m (los dos tipos; cambia la forma y el paso)
        public static float Pitch(Kerb kerb) => kerb == Kerb.Teeth ? 0.5f : 0.7f;           // m entre crestas

        public static float Height(Kerb kerb, float s, float across, float toEnd)
        {
            float lateral = Smooth((across - Smoothed) / Ramp) * Smooth((Width - across) / Ramp);
            float phase = s / Pitch(kerb);
            phase -= (float)Math.Floor(phase);
            // Lomo: (1 − cos 2πφ)/2. Diente: sube en el 75 % del paso y cae en el 25 % restante.
            float wave = kerb == Kerb.Teeth ? Smooth(phase < 0.75f ? phase / 0.75f : (1f - phase) / 0.25f)
                : 0.5f - 0.5f * (float)Math.Cos(2.0 * Math.PI * phase);
            return MaxHeight(kerb) * wave * lateral * Clamp01(toEnd / EndRamp);
        }

        private static float Clamp01(float x) => x < 0f ? 0f : x > 1f ? 1f : x;

        private static float Smooth(float x)
        {
            x = Clamp01(x);
            return x * x * (3f - 2f * x);
        }
    }
}
