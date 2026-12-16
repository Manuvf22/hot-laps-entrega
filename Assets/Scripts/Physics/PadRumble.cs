using System;

namespace HotLaps.Physics
{
    /// <summary>
    /// Vibración del mando a partir de lo que hacen las ruedas. Dos motores, cada uno de 0 a 1: el grave (pesado) cuenta
    /// lo que pisa la rueda y el agudo (liviano) cuenta que la goma pasó su pico de agarre.
    /// </summary>
    public static class PadRumble
    {
        public const float KerbGain = 0.25f;        // por rueda sobre un piano
        public const float KerbFullSpeed = 15f;     // m/s: desde acá el piano vibra a fondo
        public const float OffTrackGain = 0.15f;    // por rueda en pasto o tierra
        public const float OffTrackFullSpeed = 20f; // m/s
        public const float SlideGain = 0.7f;        // máximo del motor agudo
        public const float SlideStart = 1f;         // ρ = 1 es el pico de agarre
        public const float SlideRange = 0.8f;       // con ρ = 1,8 vibra a fondo
        public const float SlideMinSpeed = 2f, SlideFullSpeed = 8f;   // m/s: casi quieto no vibra

        /// <summary>
        /// Suma una rueda apoyada. Los golpes del piso se acumulan entre ruedas; para el deslizamiento manda la que más
        /// desliza. speed en m/s; rho es el deslizamiento combinado (sin unidad).
        /// </summary>
        public static void AddWheel(ref float low, ref float high, bool kerb, bool offTrack, float speed, float rho)
        {
            if (kerb) low += KerbGain * Unit(speed / KerbFullSpeed);
            if (offTrack) low += OffTrackGain * Unit(speed / OffTrackFullSpeed);
            float slide = SlideGain * Unit((rho - SlideStart) / SlideRange)
                * Unit((speed - SlideMinSpeed) / (SlideFullSpeed - SlideMinSpeed));
            high = MathF.Max(high, slide);
            low = Unit(low);
        }

        private static float Unit(float v) => Math.Clamp(v, 0f, 1f);
    }
}
