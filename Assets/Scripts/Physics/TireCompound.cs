using System;

namespace HotLaps.Physics
{
    public enum Compound { Slick, Intermediate, Rain }

    /// <summary>
    /// Los tres compuestos (valores estimados, R1): agarre según el agua en la pista (0 seca, 1 inundada),
    /// ventana de temperatura, desgaste y aquaplaning.
    /// </summary>
    public static class TireCompound
    {
        public static readonly string[] Names = { "Slick", "Intermedia", "Lluvia" };

        // Agarre (× el del slick en seco) con agua 0, 0,3 y 1; entre puntos se interpola lineal
        private static readonly float[,] Grip =
        {
            { 1.00f, 0.70f, 0.45f },   // slick: el mejor en seco, muy malo con agua
            { 0.94f, 0.82f, 0.60f },   // intermedia: la mejor con poca agua
            { 0.88f, 0.78f, 0.70f },   // lluvia: la mejor con mucha agua
        };
        public const float DampWater = 0.3f;

        private static readonly float[] Optimal = { 70f, 60f, 45f };     // °C
        private static readonly float[] Window = { 45f, 40f, 30f };      // °C
        private static readonly float[] MinFactor = { 0.88f, 0.88f, 0.75f };

        private static readonly float[] WearPerJoule = { 3e-8f, 4e-8f, 5e-8f };   // fracción de banda por J
        private static readonly float[] DryWearScale = { 1f, 2f, 4f };            // sin agua las de surcos se comen
        public const float WornGripLoss = 0.12f;

        // Aquaplaning (Horne: v ≈ 6,36·√p km/h con p en kPa ≈ 90 km/h a 200 kPa); los surcos sacan agua y lo atrasan
        private static readonly float[] AquaSpeed = { 22f, 30f, 38f };   // m/s
        public const float AquaLoss = 0.6f;

        public static float Dry(Compound c) => Grip[(int)c, 0];

        public static float GripAt(Compound c, float water)
        {
            float w = Math.Clamp(water, 0f, 1f);
            int i = (int)c;
            return w <= DampWater
                ? Grip[i, 0] + (Grip[i, 1] - Grip[i, 0]) * w / DampWater
                : Grip[i, 1] + (Grip[i, 2] - Grip[i, 1]) * (w - DampWater) / (1f - DampWater);
        }

        /// <summary>El compuesto con más agarre para esa agua.</summary>
        public static Compound Best(float water)
        {
            Compound best = Compound.Slick;
            if (GripAt(Compound.Intermediate, water) > GripAt(best, water)) best = Compound.Intermediate;
            if (GripAt(Compound.Rain, water) > GripAt(best, water)) best = Compound.Rain;
            return best;
        }

        /// <summary>f(T) = 1 − 0,15·((T − T_opt)/ventana)², entre el mínimo del compuesto y 1.</summary>
        /// <summary>Temperatura (°C) a la que el compuesto agarra más.</summary>
        public static float OptimalFor(Compound c) => Optimal[(int)c];

        public static float TemperatureFactor(Compound c, float temperature)
        {
            float x = (temperature - Optimal[(int)c]) / Window[(int)c];
            return Math.Clamp(1f - TireThermal.GripLoss * x * x, MinFactor[(int)c], 1f);
        }

        /// <summary>Banda gastada (0 a 1) por una energía de fricción (J); recalentada, el doble.</summary>
        public static float Wear(Compound c, float energy, float temperature, float water)
        {
            int i = (int)c;
            float dry = 1f - Math.Clamp(water / DampWater, 0f, 1f);
            float hot = temperature > Optimal[i] + Window[i] ? 2f : 1f;
            return WearPerJoule[i] * MathF.Abs(energy) * (1f + (DryWearScale[i] - 1f) * dry) * hot;
        }

        public static float WearFactor(float wear) => 1f - WornGripLoss * Math.Clamp(wear, 0f, 1f);

        /// <summary>
        /// Con más de 0,4 de agua y pasada la velocidad del compuesto la goma flota: en 10 m/s pierde hasta
        /// el 60 % del agarre (con agua ≥ 0,8).
        /// </summary>
        public static float Aquaplaning(Compound c, float water, float speed)
        {
            float depth = Math.Clamp((water - 0.4f) / 0.4f, 0f, 1f);
            float fast = Math.Clamp((MathF.Abs(speed) - AquaSpeed[(int)c]) / 10f, 0f, 1f);
            return 1f - AquaLoss * depth * fast;
        }
    }
}
