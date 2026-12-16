using System;

namespace HotLaps.Physics
{
    /// <summary>Frenos, ABS y control de tracción (R3).</summary>
    public static class BrakeModel
    {
        public const float AbsSlipThreshold = -0.15f;
        public const float AbsSlipRange = 0.10f;        // el freno de esa rueda llega a 0 con κ = −0,25
        public const float TcSlipThreshold = 0.15f;
        public const float TcSlipRange = 0.10f;         // el acelerador llega a 0 con κ = 0,25

        /// <summary>
        /// Torque de freno de una rueda (Nm): T_total · pedal · reparto del eje / 2.
        /// Con ABS, si κ &lt; −0,15 el freno de esa rueda baja linealmente: factor = 1 − (−0,15 − κ) / 0,10,
        /// cero con κ ≤ −0,25. Soltar del todo deja que la rueda vuelva a girar aunque tenga poca carga.
        /// </summary>
        public static float WheelBrakeTorque(float totalTorque, float biasFront, bool front, float pedal,
            bool abs, float slipRatio)
        {
            float axle = front ? biasFront : 1f - biasFront;
            float torque = totalTorque * Math.Clamp(pedal, 0f, 1f) * axle * 0.5f;
            if (abs && slipRatio < AbsSlipThreshold)
                torque *= 1f - Math.Clamp((AbsSlipThreshold - slipRatio) / AbsSlipRange, 0f, 1f);
            return torque;
        }

        /// <summary>
        /// Deslizamiento que mira el ABS. Una rueda sin carga (en el aire) no tiene κ de neumático, pero el sensor
        /// ve su giro contra la velocidad del auto: κ = (ω·R − v) / v (v en m/s; debajo de 3 m/s no actúa).
        /// </summary>
        public static float AbsSlip(float load, float tireSlip, float angularVelocity, float radius, float speed)
        {
            if (load > 0f || Math.Abs(speed) < 3f) return tireSlip;
            return (angularVelocity * radius - speed) / Math.Abs(speed);
        }

        /// <summary>Freno de mano: solo traseras, torque fijo por rueda (Nm).</summary>
        public static float HandbrakeTorque(float handbrake) => CarSpecs.HandbrakeTorque * Math.Clamp(handbrake, 0f, 1f);

        /// <summary>Control de tracción: reduce el acelerador linealmente si κ trasero &gt; 0,15.</summary>
        public static float TractionControl(float throttle, float rearSlipLeft, float rearSlipRight)
        {
            float slip = MathF.Max(rearSlipLeft, rearSlipRight);
            if (slip <= TcSlipThreshold) return throttle;
            float cut = Math.Clamp((slip - TcSlipThreshold) / TcSlipRange, 0f, 1f);
            return throttle * (1f - cut);
        }
    }
}
