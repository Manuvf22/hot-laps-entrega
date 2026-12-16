using System;

namespace HotLaps.Physics
{
    /// <summary>
    /// Temperatura de la banda de rodadura (Fase 9e), un solo nodo térmico por cubierta:
    /// C·dT/dt = η_d·P_desl + η_r·P_rod − h(v)·(T − T_amb).
    /// </summary>
    public static class TireThermal
    {
        public const float HeatCapacity = 2000f;      // C (J/K): unos 1,1 kg de goma × 1800 J/(kg·K)
        public const float SlipHeatShare = 0.3f;      // η_d: parte de la potencia de deslizamiento que queda en la goma
        public const float RollingHeatShare = 0.5f;   // η_r: parte de la potencia de rodadura (flexión de la carcasa)
        public const float CoolingStill = 5f;         // h0 (W/K) con el auto quieto
        public const float CoolingPerSpeed = 0.35f;   // h1 (W/K por m/s): convección por el aire
        public const float WetCoolingScale = 2f;      // con agua la goma se enfría el doble
        public const float OptimalTemperature = 70f;  // °C, cubierta de calle 185/60 R14
        public const float TemperatureWindow = 45f;   // °C
        public const float GripLoss = 0.15f;
        public const float MinGripFactor = 0.88f;

        /// <summary>P_desl = |Fx·(ωR − Vx)| + |Fy·Vy| (W): fuerza por velocidad de deslizamiento.</summary>
        public static float SlipPower(float fx, float fy, float omegaR, float vx, float vy)
            => MathF.Abs(fx * (omegaR - vx)) + MathF.Abs(fy * vy);

        /// <summary>P_rod = Crr·Fz·|Vx| (W).</summary>
        public static float RollingPower(float fz, float vx) => CarSpecs.RollingCoefficient * MathF.Max(fz, 0f) * MathF.Abs(vx);

        /// <summary>h(v) = (h0 + h1·v)·(2 si está mojado) (W/K).</summary>
        public static float Cooling(float speed, bool wet)
            => (CoolingStill + CoolingPerSpeed * MathF.Abs(speed)) * (wet ? WetCoolingScale : 1f);

        /// <summary>
        /// Un paso de T. El enfriamiento se integra exacto (exponencial) para que no oscile con dt grande:
        /// T_eq = T_amb + Q/h, T ← T_eq + (T − T_eq)·e^(−h·dt/C).
        /// </summary>
        public static float Step(float temperature, float ambient, float slipPower, float rollingPower,
            float speed, bool wet, float dt)
        {
            float heat = SlipHeatShare * slipPower + RollingHeatShare * rollingPower;   // W
            float h = Cooling(speed, wet);
            float equilibrium = ambient + heat / h;
            return equilibrium + (temperature - equilibrium) * MathF.Exp(-h * dt / HeatCapacity);
        }

        /// <summary>f(T) = 1 − 0,15·((T − 70)/45)², entre 0,88 y 1: máximo agarre a 70 °C.</summary>
        public static float GripFactor(float temperature)
        {
            float x = (temperature - OptimalTemperature) / TemperatureWindow;
            return Math.Clamp(1f - GripLoss * x * x, MinGripFactor, 1f);
        }
    }
}
