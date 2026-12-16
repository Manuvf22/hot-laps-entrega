using System;

namespace HotLaps.Physics
{
    public enum WheelCondition { Normal, Locked, Spinning }

    public enum Balance { Neutral, Understeer, Oversteer }

    /// <summary>Lecturas para el HUD a partir del estado de la física. No modifican nada.</summary>
    public static class DrivingIndicators
    {
        /// <summary>Velocidad mínima del suelo para hablar de bloqueo (m/s).</summary>
        public const float LockMinSpeed = 1f;
        /// <summary>Bloqueada si la periferia gira a menos de esta fracción de la velocidad del suelo.</summary>
        public const float LockSpeedFraction = 0.2f;

        /// <summary>
        /// Bloqueada: el suelo pasa a más de 1 m/s y |ω·R| &lt; 0,2·|Vx|.
        /// Patina: tracción pasada del pico, κ &gt; κ_pico con ω·R &gt; Vx.
        /// </summary>
        public static WheelCondition Classify(bool grounded, float omega, float vx, float slipRatio, float peakSlipRatio)
        {
            if (!grounded) return WheelCondition.Normal;
            float rim = omega * CarSpecs.WheelRadius;   // m/s
            float ground = MathF.Abs(vx);
            if (ground > LockMinSpeed && MathF.Abs(rim) < LockSpeedFraction * ground) return WheelCondition.Locked;
            if (rim - vx > 0f && slipRatio > peakSlipRatio) return WheelCondition.Spinning;
            return WheelCondition.Normal;
        }

        /// <summary>
        /// Velocidad de deslizamiento del contacto (m/s): v_s = √((ω·R − Vx)² + Vy²).
        /// Es cuánto se arrastra la goma sobre el piso: alta al bloquear, al patinar o al derrapar de costado.
        /// </summary>
        public static float SlipSpeed(float omega, float vx, float vy)
        {
            float longitudinal = omega * CarSpecs.WheelRadius - vx;
            return MathF.Sqrt(longitudinal * longitudinal + vy * vy);
        }
    }

    /// <summary>
    /// Subviraje / sobreviraje comparando la deriva media delantera y trasera:
    /// |α_del| − |α_tras| &gt; umbral → subvira; &lt; −umbral → sobrevira.
    /// Solo a más de 20 km/h y con una duración mínima para que el aviso no titile.
    /// </summary>
    public sealed class BalanceDetector
    {
        public const float MinSpeed = 20f / 3.6f;     // m/s
        public const float MinSlipDegrees = 2f;       // alguna de las dos derivas tiene que pasar esto
        public const float ThresholdDegrees = 1.5f;   // diferencia delantera − trasera
        public const float MinDuration = 0.3f;        // s que el estado nuevo tiene que sostenerse

        public Balance Current { get; private set; } = Balance.Neutral;

        private Balance candidate = Balance.Neutral;
        private float candidateTime;

        public static Balance Instant(float frontSlipDegrees, float rearSlipDegrees, float speed)
        {
            float front = MathF.Abs(frontSlipDegrees);
            float rear = MathF.Abs(rearSlipDegrees);
            if (speed < MinSpeed || MathF.Max(front, rear) < MinSlipDegrees) return Balance.Neutral;
            float diff = front - rear;
            if (diff > ThresholdDegrees) return Balance.Understeer;
            if (diff < -ThresholdDegrees) return Balance.Oversteer;
            return Balance.Neutral;
        }

        public Balance Update(float frontSlipDegrees, float rearSlipDegrees, float speed, float dt)
        {
            Balance now = Instant(frontSlipDegrees, rearSlipDegrees, speed);
            if (now != candidate)
            {
                candidate = now;
                candidateTime = 0f;
            }
            candidateTime += dt;
            if (candidate != Current && candidateTime >= MinDuration) Current = candidate;
            return Current;
        }

        public void Reset()
        {
            Current = candidate = Balance.Neutral;
            candidateTime = 0f;
        }
    }
}
