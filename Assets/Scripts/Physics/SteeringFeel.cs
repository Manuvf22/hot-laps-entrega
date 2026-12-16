using System;

namespace HotLaps.Physics
{
    /// <summary>
    /// Lo que siente el volante (R9.2): sale de las fuerzas laterales de las delanteras.
    /// Torque positivo = gira el volante a la derecha.
    /// </summary>
    public sealed class SteeringFeel
    {
        public const float MechanicalTrail = 0.015f;   // m
        public const float PneumaticTrail = 0.030f;    // m
        public const float MaxWheelTorque = 5.5f;      // Nm, torque máximo del Moza R5
        public const float FilterTime = 0.010f;        // s
        public const float FadeSpeed = 5f / 3.6f;      // m/s (5 km/h)
        public const float LowSpeedDamping = 0.1f;     // salida normalizada por (1/s) de velocidad de giro

        /// <summary>Torque en la columna después de la ganancia (Nm).</summary>
        public float ColumnTorque { get; private set; }
        /// <summary>Salida normalizada y filtrada, −1..1.</summary>
        public float Output { get; private set; }

        public void Reset() { ColumnTorque = 0f; Output = 0f; }

        /// <summary>
        /// Momento autoalineante de una rueda (N·m): Mz = −Fy · (avance mecánico + avance neumático · max(0, 1 − αn)).
        /// Al pasar el pico (αn ≥ 1) el avance neumático se va a 0 y el volante se afloja.
        /// </summary>
        public static float AligningMoment(float fy, float normalizedSlipAngle)
        {
            float trail = MechanicalTrail + PneumaticTrail * MathF.Max(0f, 1f - normalizedSlipAngle);
            return -fy * trail;
        }

        /// <summary>Relación de dirección = (grados totales / 2) / 35°.</summary>
        public static float SteeringRatio(float totalDegrees) => totalDegrees * 0.5f / 35f;

        public float Update(float fyLeft, float alphaNLeft, float fyRight, float alphaNRight,
            float totalDegrees, float gain, float speed, float steerRate, float dt)
        {
            float mz = AligningMoment(fyLeft, alphaNLeft) + AligningMoment(fyRight, alphaNRight);
            // T_volante = ΣMz / relación · ganancia
            ColumnTorque = mz / SteeringRatio(totalDegrees) * gain;
            float target = ColumnTorque / MaxWheelTorque;

            // Debajo de 5 km/h la fuerza baja a 0 y se suma amortiguación para que no oscile quieto.
            float fade = Math.Clamp(speed / FadeSpeed, 0f, 1f);
            target = target * fade - (1f - fade) * LowSpeedDamping * steerRate;
            target = Math.Clamp(target, -1f, 1f);

            // Filtro de primer orden: y += (x − y) · dt / (τ + dt)
            Output += (target - Output) * dt / (FilterTime + dt);
            return Output;
        }
    }
}
