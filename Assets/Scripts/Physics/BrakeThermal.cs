using System;

namespace HotLaps.Physics
{
    /// <summary>
    /// Temperatura de los discos y desgaste de las pastillas (Fase 9h), un nodo térmico por rueda:
    /// C·dT/dt = f·P_freno − h(v)·(T − T_amb), con P_freno = T_freno·|ω| (W). Arriba de 500 °C la pastilla pierde
    /// agarre (fade) y se gasta en proporción a la energía que disipa.
    /// </summary>
    public static class BrakeThermal
    {
        public const float FrontHeatCapacity = 1900f;  // C (J/K): disco ventilado de 235 mm, unos 4,1 kg × 460 J/(kg·K)
        public const float RearHeatCapacity = 1400f;   // disco macizo de 231 mm, unos 3 kg
        public const float DiscHeatShare = 0.9f;       // f: el resto se va por la pastilla y la maza
        public const float CoolingStill = 3f;          // h0 (W/K)
        public const float CoolingPerSpeed = 1f;       // h1 (W/K por m/s): a 30 m/s τ = C/h ≈ 1 min
        public const float FadeStart = 500f;           // °C
        public const float FadeRange = 400f;           // °C: a 700 °C el freno rinde la mitad
        public const float MinFade = 0.5f;
        public const float PadThickness = 10f;         // mm de material nuevo
        public const float WearPerJoule = 8e-8f;       // mm/J: unos 2 mm en 30 vueltas rápidas
        public const float HotWearScale = 3f;          // con fade la pastilla se gasta el triple

        public const float ColdBelow = 150f;          // °C: bandas para mostrar el disco
        public const float HotFrom = 400f;
        public const float GlowFrom = 550f;           // desde acá el disco se ve al rojo

        public enum Band { Cold, Normal, Hot, Glowing }

        /// <summary>Banda del disco: frío (&lt;150 °C), normal (150 a 400), caliente (400 a 550) y al rojo (&gt;550).</summary>
        public static Band BandOf(float temperature)
            => temperature < ColdBelow ? Band.Cold : temperature < HotFrom ? Band.Normal
                : temperature <= GlowFrom ? Band.Hot : Band.Glowing;

        /// <summary>Intensidad del disco al rojo (0–1): 0 hasta 550 °C, 1 a partir de 800 °C. Sin dato (NaN), 0.</summary>
        public static float GlowLevel(float temperature)
            => temperature > GlowFrom ? MathF.Min(1f, (temperature - GlowFrom) / 250f) : 0f;

        /// <summary>P = T·|ω| (W): el torque de freno por la velocidad de giro de la rueda.</summary>
        public static float Power(float brakeTorque, float omega) => MathF.Abs(brakeTorque * omega);

        /// <summary>h(v) = h0 + h1·v (W/K).</summary>
        public static float Cooling(float speed) => CoolingStill + CoolingPerSpeed * MathF.Abs(speed);

        /// <summary>
        /// Un paso de T, con el enfriamiento integrado exacto (no oscila con dt grande):
        /// T_eq = T_amb + f·P/h, T ← T_eq + (T − T_eq)·e^(−h·dt/C).
        /// </summary>
        public static float Step(float temperature, float ambient, float power, float speed, bool front, float dt)
        {
            float h = Cooling(speed);
            float c = front ? FrontHeatCapacity : RearHeatCapacity;
            float equilibrium = ambient + DiscHeatShare * power / h;
            return equilibrium + (temperature - equilibrium) * MathF.Exp(-h * dt / c);
        }

        /// <summary>Factor del torque de freno: 1 hasta 500 °C y baja lineal hasta 0,5 a 700 °C.</summary>
        public static float FadeFactor(float temperature)
            => Math.Clamp(1f - (temperature - FadeStart) / FadeRange, MinFade, 1f);

        /// <summary>Desgaste (mm) por disipar la energía E (J) a la temperatura T: k·E, el triple con fade.</summary>
        public static float Wear(float energy, float temperature)
            => WearPerJoule * MathF.Abs(energy) * (temperature > FadeStart ? HotWearScale : 1f);
    }
}
