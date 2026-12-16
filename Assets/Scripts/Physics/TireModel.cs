using System;

namespace HotLaps.Physics
{
    /// <summary>Estado de una rueda que se integra entre pasos.</summary>
    public sealed class TireState
    {
        public float AngularVelocity;   // ω (rad/s), positiva hacia adelante
        public float SlipRatio;         // κ (estado de relajación)
        public float TanSlipAngle;      // tan α (estado de relajación)
        public float Fx;                // N, último valor calculado
        public float Fy;                // N, último valor calculado

        public void Reset()
        {
            AngularVelocity = SlipRatio = TanSlipAngle = Fx = Fy = 0f;
        }
    }

    /// <summary>Entradas de un paso de rueda.</summary>
    public struct TireInput
    {
        public float Fz;            // carga normal (N)
        public float Vx;            // velocidad longitudinal del contacto (m/s)
        public float Vy;            // velocidad lateral del contacto (m/s)
        public float DriveTorque;   // torque del motor en la rueda (Nm)
        public float BrakeTorque;   // torque de freno, módulo (Nm)
        public float Inertia;       // kg·m², incluye la inercia reflejada del motor si está acoplado
        public float Grip;          // μ · superficie · condición
    }

    /// <summary>Neumático con fórmula mágica de Pacejka, relajación y giro de rueda (R3).</summary>
    public sealed class TireModel
    {
        // Amortiguación de baja velocidad: c = 2 s/m · Fz (N por m/s de deslizamiento), se desvanece a 3 m/s.
        public const float LowSpeedDampingPerLoad = 2f;
        public const float LowSpeedLimit = 3f;
        public const float SlipLimit = 2f;

        public readonly float LongB, LongC, LongE;
        public readonly float LatB, LatC, LatE;

        /// <summary>κ donde la curva longitudinal hace pico (adimensional).</summary>
        public readonly float PeakSlipRatio;
        /// <summary>α donde la curva lateral hace pico (rad).</summary>
        public readonly float PeakSlipAngle;
        /// <summary>Deformación elástica máxima: κ_el = 1/(B·C) y tanα_el = 1/(B·C) (ver LimitStoredSlip).</summary>
        public readonly float ElasticSlipRatio, ElasticTanSlip;

        public static readonly TireModel Default = new TireModel(
            CarSpecs.LongB, CarSpecs.LongC, CarSpecs.LongE,
            CarSpecs.LatB, CarSpecs.LatC, CarSpecs.LatE);

        public TireModel(float longB, float longC, float longE, float latB, float latC, float latE)
        {
            LongB = longB; LongC = longC; LongE = longE;
            LatB = latB; LatC = latC; LatE = latE;
            PeakSlipRatio = FindPeak(longB, longC, longE, 1.5f);
            PeakSlipAngle = FindPeak(latB, latC, latE, 1.5f);
            ElasticSlipRatio = 1f / (longB * longC);
            ElasticTanSlip = 1f / (latB * latC);
        }

        /// <summary>
        /// Fórmula mágica normalizada (D = 1): y = sin(C·atan(B·x − E·(B·x − atan(B·x)))).
        /// </summary>
        public static float MagicFormula(float b, float c, float e, float x)
        {
            float bx = b * x;
            return MathF.Sin(c * MathF.Atan(bx - e * (bx - MathF.Atan(bx))));
        }

        public float LongitudinalCurve(float kappa) => MagicFormula(LongB, LongC, LongE, kappa);
        public float LateralCurve(float alpha) => MagicFormula(LatB, LatC, LatE, alpha);

        /// <summary>
        /// Fuerza pico D (N) = μ·superficie·condición · Fz · (1 − 0,08·(Fz − Fz0)/Fz0),
        /// con el paréntesis limitado a 0,7–1,15 (sensibilidad a la carga).
        /// </summary>
        public static float PeakForce(float grip, float fz, float fz0 = 0f)
        {
            if (fz0 <= 0f) fz0 = CarSpecs.NominalWheelLoad;
            if (fz <= 0f) return 0f;
            float loadFactor = Math.Clamp(1f - 0.08f * (fz - fz0) / fz0, 0.7f, 1.15f);
            return grip * fz * loadFactor;
        }

        /// <summary>
        /// Fuerza combinada. Cada deslizamiento se normaliza por su pico: κn = κ/κp, αn = α/αp,
        /// ρ = √(κn² + αn²). Se evalúa cada curva en ρ y se reparte con κn/ρ y αn/ρ,
        /// así |F| ≤ D siempre.
        /// </summary>
        public (float fx, float fy) Combined(float kappa, float alpha, float peakForce)
        {
            float kn = kappa / PeakSlipRatio;
            float an = alpha / PeakSlipAngle;
            float rho = MathF.Sqrt(kn * kn + an * an);
            if (rho < 1e-6f) return (0f, 0f);
            float fx = peakForce * LongitudinalCurve(rho * PeakSlipRatio) * kn / rho;
            float fy = peakForce * LateralCurve(rho * PeakSlipAngle) * an / rho;
            return (fx, fy);
        }

        /// <summary>Deriva normalizada αn = |α| / α_pico (la usa SteeringFeel).</summary>
        /// <summary>ρ = √(κn² + αn²): 1 es el pico de agarre, más de 1 desliza.</summary>
        public float CombinedSlip(float slipRatio, float tanAlpha)
        {
            float kn = slipRatio / PeakSlipRatio;
            float an = NormalizedSlipAngle(tanAlpha);
            return MathF.Sqrt(kn * kn + an * an);
        }

        public float NormalizedSlipAngle(float tanAlpha) => MathF.Abs(MathF.Atan(tanAlpha)) / PeakSlipAngle;

        /// <summary>
        /// Un subpaso de relajación + giro de rueda. Devuelve Fx, Fy en el contacto (N).
        /// </summary>
        public void Step(TireState s, in TireInput input, float dt)
        {
            float r = CarSpecs.WheelRadius;

            if (input.Fz <= 0f)
            {
                // Rueda en el aire: sin fuerza, los estados de deslizamiento vuelven a 0.
                s.SlipRatio = 0f;
                s.TanSlipAngle = 0f;
                s.Fx = s.Fy = 0f;
                SpinWheel(s, input.DriveTorque, 0f, input.BrakeTorque, input.Inertia, dt);
                return;
            }

            float absVx = MathF.Abs(input.Vx);
            float slipVelocity = s.AngularVelocity * r - input.Vx;   // ωR − Vx (m/s)

            // Relajación con el término |Vx| implícito:
            // κ ← (κ + dt·(ωR − Vx)/Lx) / (1 + dt·|Vx|/Lx)
            // tanα ← (tanα + dt·(−Vy)/Ly) / (1 + dt·|Vx|/Ly)
            float lx = CarSpecs.RelaxationLengthLong;
            float ly = CarSpecs.RelaxationLengthLat;
            s.SlipRatio = (s.SlipRatio + dt * slipVelocity / lx) / (1f + dt * absVx / lx);
            s.TanSlipAngle = (s.TanSlipAngle + dt * (-input.Vy) / ly) / (1f + dt * absVx / ly);
            s.SlipRatio = Math.Clamp(s.SlipRatio, -SlipLimit, SlipLimit);
            s.TanSlipAngle = Math.Clamp(s.TanSlipAngle, -SlipLimit, SlipLimit);
            if (absVx < LowSpeedLimit) LimitStoredSlip(s, absVx);

            float d = PeakForce(input.Grip, input.Fz);
            (float fx, float fy) = Combined(s.SlipRatio, MathF.Atan(s.TanSlipAngle), d);

            if (absVx < LowSpeedLimit)
            {
                // Amortiguación sobre la velocidad de deslizamiento: F = c·(1 − |Vx|/3)·v_desl,
                // con c = 2 s/m · Fz. Después se vuelve a limitar |F| ≤ D.
                float fade = 1f - absVx / LowSpeedLimit;
                float c = LowSpeedDampingPerLoad * input.Fz * fade;
                fx += c * slipVelocity;
                fy += c * (-input.Vy);
                float mag = MathF.Sqrt(fx * fx + fy * fy);
                if (mag > d && mag > 0f)
                {
                    fx *= d / mag;
                    fy *= d / mag;
                }
            }

            s.Fx = fx;
            s.Fy = fy;

            // Rodadura como torque de fricción seca: T = Crr · Fz · R
            float rolling = CarSpecs.RollingCoefficient * input.Fz * r;
            SpinWheel(s, input.DriveTorque - r * fx, rolling, input.BrakeTorque, input.Inertia, dt);
        }

        /// <summary>
        /// Con el auto casi quieto, κ y tanα son la deformación guardada de la cubierta (u = κ·Lx, v = tanα·Ly).
        /// La goma solo guarda la deformación elástica: rigidez inicial k = B·C·D, así que llega a D con
        /// κ_el = 1/(B·C) (≈ 0,06 → 1,8 cm) y tanα_el = 1/(B·C) (≈ 0,085 → 3,4 cm). Más allá desliza.
        /// Límite: κ_máx = κ_el + (2 − κ_el)·|Vx|/3; a 0 m/s es el elástico y a 3 m/s vuelve al tope de ±2.
        /// Sin esto, una rueda bloqueada llega a 0 km/h con κ = −1 y el auto retrocede Lx·Δκ ≈ 30 cm después de parar.
        /// </summary>
        private void LimitStoredSlip(TireState s, float absVx)
        {
            float blend = absVx / LowSpeedLimit;
            float kappaMax = ElasticSlipRatio + (SlipLimit - ElasticSlipRatio) * blend;
            float tanMax = ElasticTanSlip + (SlipLimit - ElasticTanSlip) * blend;
            s.SlipRatio = Math.Clamp(s.SlipRatio, -kappaMax, kappaMax);
            s.TanSlipAngle = Math.Clamp(s.TanSlipAngle, -tanMax, tanMax);
        }

        /// <summary>
        /// I·dω/dt = T_neto − T_freno − T_rodadura. Freno y rodadura son fricción seca:
        /// llevan ω hacia 0 pero nunca la invierten.
        /// </summary>
        private static void SpinWheel(TireState s, float netTorque, float rolling, float brake, float inertia, float dt)
        {
            float omega = s.AngularVelocity + dt * netTorque / inertia;
            float frictionStep = dt * (MathF.Abs(brake) + rolling) / inertia;
            if (MathF.Abs(omega) <= frictionStep) omega = 0f;
            else omega -= MathF.Sign(omega) * frictionStep;
            s.AngularVelocity = omega;
        }

        private static float FindPeak(float b, float c, float e, float maxX)
        {
            const int samples = 15000;
            float best = 0f, bestX = 0f;
            for (int i = 1; i <= samples; i++)
            {
                float x = maxX * i / samples;
                float y = MagicFormula(b, c, e, x);
                if (y > best) { best = y; bestX = x; }
            }
            return bestX;
        }
    }
}
