using System;

namespace HotLaps.Physics
{
    public struct PowertrainInput
    {
        public float Throttle;          // 0..1
        public float ClutchPedal;       // 0..1 (1 = pisado, desacoplado)
        public float WheelOmegaLeft;    // ω rueda trasera izquierda (rad/s)
        public float WheelOmegaRight;   // ω rueda trasera derecha (rad/s)
        public float PowerScale;        // potencia / 100
        public float FinalDrive;
        public float DifferentialLock;  // 0..1
        public float VehicleSpeed;      // m/s del auto hacia adelante; la caja automática decide con esto
    }

    public struct PowertrainOutput
    {
        public float TorqueLeft;        // Nm en la rueda
        public float TorqueRight;
        public float WheelInertia;      // kg·m² por rueda motriz (incluye motor reflejado si el embrague está trabado)
    }

    /// <summary>Motor, embrague, caja y diferencial (R3).</summary>
    public sealed class Powertrain
    {
        public const int MaxGear = 5;
        public const float UpshiftRpm = 7100f;
        public const float DownshiftRpm = 3000f;
        public const float DownshiftMaxRpmAfter = 6000f;

        private const float RpmToRad = 2f * MathF.PI / 60f;
        private const float IdleGovernorBand = 0.05f;   // fracción del ralentí en la que el gobernador abre de 0 a 100 %
        private const float LimiterHysteresisRpm = 100f;
        private const float RevMatchBand = 0.05f;       // fracción de ω_in en la que el punta-taco abre de 0 a 100 %

        public int Gear { get; private set; }
        public bool Automatic = true;
        public float EngineAngularVelocity { get; private set; }
        public float EngineRpm => EngineAngularVelocity / RpmToRad;
        public float InputShaftRpm { get; private set; }
        public float ClutchEngagement { get; private set; }
        public bool ClutchLocked { get; private set; }
        public bool IsShifting => shiftTimer > 0f;
        public float EngineTorque { get; private set; }
        public float ClutchTorque { get; private set; }

        private float shiftTimer;
        private bool limiterCut;

        public Powertrain() => Reset();

        public void Reset()
        {
            Gear = 1;
            EngineAngularVelocity = CarSpecs.IdleRpm * RpmToRad;
            ClutchEngagement = 0f;
            ClutchLocked = false;
            shiftTimer = 0f;
            limiterCut = false;
        }

        public static float GearRatio(int gear)
        {
            if (gear > 0) return CarSpecs.GearRatios[gear - 1];
            if (gear < 0) return -CarSpecs.ReverseRatio;
            return 0f;
        }

        /// <summary>Cambio pedido (+1 / −1). Corta embrague y acelerador durante el tiempo de cambio.</summary>
        public bool Shift(int delta, float finalDrive)
        {
            int target = Math.Clamp(Gear + delta, -1, MaxGear);
            if (target == Gear) return false;
            if (target > 0 && Gear > 0)
            {
                // No bajar si el motor pasaría el corte.
                float after = InputShaftRpm * GearRatio(target) / GearRatio(Gear);
                if (after > CarSpecs.RedlineRpm) return false;
            }
            SetGear(target);
            return true;
        }

        public void SetGear(int gear)
        {
            Gear = Math.Clamp(gear, -1, MaxGear);
            shiftTimer = CarSpecs.ShiftTime;
            ClutchLocked = false;
        }

        /// <summary>Torque del motor (Nm): acelerador · curva · potencia − (1 − acelerador) · freno motor.</summary>
        public static float EngineTorqueAt(float rpm, float throttle, float powerScale)
        {
            float drive = throttle * CarSpecs.FullLoadTorque(rpm) * powerScale;
            // Freno motor al soltar: 20 Nm + 0,004 Nm/rpm · rpm
            float brake = (1f - throttle) * (CarSpecs.EngineBrakeBase + CarSpecs.EngineBrakePerRpm * rpm);
            return drive - brake;
        }

        public PowertrainOutput Step(in PowertrainInput input, float dt)
        {
            float ratio = GearRatio(Gear) * input.FinalDrive;
            // Velocidad del lado de la caja reflejada al motor: ω_in = ω_ruedas_media · relación total
            float omegaIn = 0.5f * (input.WheelOmegaLeft + input.WheelOmegaRight) * ratio;
            InputShaftRpm = MathF.Abs(omegaIn) / RpmToRad;

            if (shiftTimer > 0f) shiftTimer -= dt;
            bool shifting = shiftTimer > 0f;

            float rpm = EngineRpm;
            if (rpm >= CarSpecs.RedlineRpm) limiterCut = true;
            else if (rpm < CarSpecs.RedlineRpm - LimiterHysteresisRpm) limiterCut = false;

            float throttle = (shifting || limiterCut) ? 0f : Math.Clamp(input.Throttle, 0f, 1f);

            // Gobernador de ralentí: abre el acelerador linealmente cuando ω cae debajo del ralentí.
            float idleOmega = CarSpecs.IdleRpm * RpmToRad;
            float idleThrottle = Math.Clamp((idleOmega - EngineAngularVelocity) / (idleOmega * IdleGovernorBand), 0f, 1f);
            // Punta-taco automático: durante el cambio, con el embrague abierto, el acelerador abre
            // linealmente si ω_motor < ω_in de la marcha nueva, para que al acoplar no frene las ruedas motrices.
            float revMatchThrottle = shifting && Gear > 0
                ? Math.Clamp((MathF.Abs(omegaIn) - EngineAngularVelocity) / (MathF.Abs(omegaIn) * RevMatchBand + 1e-3f), 0f, 1f)
                : 0f;
            float engineThrottle = MathF.Max(MathF.Max(throttle, idleThrottle), revMatchThrottle);
            EngineTorque = EngineTorqueAt(rpm, engineThrottle, input.PowerScale);

            ClutchEngagement = AutoClutch(shifting, throttle, rpm) * (1f - Math.Clamp(input.ClutchPedal, 0f, 1f));
            StepClutch(omegaIn, dt);

            // Torque en el diferencial = T_embrague · relación total · eficiencia
            float torqueOut = ClutchTorque * ratio * CarSpecs.DrivetrainEfficiency;

            float inertia = CarSpecs.WheelInertia;
            if (ClutchLocked)
            {
                // Con el embrague trabado el motor gira con las ruedas: I_reflejada = I_motor · relación² (repartida en 2)
                inertia += 0.5f * CarSpecs.EngineInertia * ratio * ratio;
            }

            (float tl, float tr) = Differential(torqueOut, input.WheelOmegaLeft, input.WheelOmegaRight,
                input.DifferentialLock, inertia, dt);

            if (Automatic) AutoShift(input.FinalDrive, input.VehicleSpeed);

            return new PowertrainOutput { TorqueLeft = tl, TorqueRight = tr, WheelInertia = inertia };
        }

        /// <summary>
        /// Diferencial. Abierto: T/2 a cada rueda. Autoblocante: suma un torque que tiende a igualar ω,
        /// T_bloqueo = bloqueo · I · (ωi − ωd) / (2·dt). Con bloqueo = 1 iguala ω en un paso sin invertir la diferencia.
        /// </summary>
        public static (float left, float right) Differential(float torque, float omegaLeft, float omegaRight,
            float lockFraction, float wheelInertia, float dt)
        {
            float half = 0.5f * torque;
            float transfer = Math.Clamp(lockFraction, 0f, 1f) * wheelInertia * (omegaLeft - omegaRight) / (2f * dt);
            return (half - transfer, half + transfer);
        }

        /// <summary>
        /// Embrague automático: en marcha y con el auto andando queda acoplado. Al arrancar acopla
        /// a medida que sube el régimen: e = (rpm − 1000) / (1000 + 2500·acelerador).
        /// </summary>
        private float AutoClutch(bool shifting, float throttle, float rpm)
        {
            if (Gear == 0 || shifting) return 0f;
            float rolling = Math.Clamp((InputShaftRpm - CarSpecs.IdleRpm) / 300f, 0f, 1f);
            float launch = throttle > 0.02f ? Math.Clamp((rpm - 1000f) / (1000f + 2500f * throttle), 0f, 1f) : 0f;
            return MathF.Max(rolling, launch);
        }

        /// <summary>
        /// Embrague como fricción limitada por capacidad: T = e · 220 Nm · signo(ω_motor − ω_in),
        /// sin pasar la igualdad de ω en un paso. Cuando iguala y el torque entra en la capacidad, se traba.
        /// </summary>
        private void StepClutch(float omegaIn, float dt)
        {
            float ie = CarSpecs.EngineInertia;
            float capacity = ClutchEngagement * CarSpecs.ClutchCapacity;

            if (ClutchLocked && (ClutchEngagement < 0.999f || MathF.Abs(EngineTorque) > capacity))
                ClutchLocked = false;

            if (ClutchLocked)
            {
                EngineAngularVelocity = omegaIn;
                ClutchTorque = EngineTorque;
                return;
            }

            float slip = EngineAngularVelocity - omegaIn;
            float clutch = capacity * MathF.Sign(slip);
            // I_motor · dω/dt = T_motor − T_embrague
            float next = EngineAngularVelocity + dt * (EngineTorque - clutch) / ie;

            if (capacity > 0f && MathF.Sign(next - omegaIn) != MathF.Sign(slip))
            {
                // Torque justo para llegar a ω_in en este paso, limitado por la capacidad.
                clutch = Math.Clamp(EngineTorque - ie * (omegaIn - EngineAngularVelocity) / dt, -capacity, capacity);
                next = EngineAngularVelocity + dt * (EngineTorque - clutch) / ie;
                if (ClutchEngagement >= 0.999f && MathF.Abs(EngineTorque) <= capacity)
                {
                    ClutchLocked = true;
                    next = omegaIn;
                }
            }

            ClutchTorque = clutch;
            EngineAngularVelocity = MathF.Max(0f, next);
        }

        /// <summary>
        /// Caja automática. Sube con el régimen de la caja (el corte está en el motor). Baja con el régimen
        /// que corresponde a la velocidad del auto, rpm = v / R · relación total · 60 / 2π, no con el de las
        /// ruedas traseras: una rueda trasera frenada de más no tiene que disparar otra rebaja.
        /// </summary>
        private void AutoShift(float finalDrive, float vehicleSpeed)
        {
            if (IsShifting || Gear < 1) return;
            float rpm = MathF.Abs(vehicleSpeed) / CarSpecs.WheelRadius * GearRatio(Gear) * finalDrive / RpmToRad;
            if (Gear < MaxGear && InputShaftRpm > UpshiftRpm)
            {
                Shift(+1, finalDrive);
            }
            else if (Gear > 1 && rpm < DownshiftRpm && ClutchEngagement > 0.99f)
            {
                float after = rpm * GearRatio(Gear - 1) / GearRatio(Gear);
                if (after < DownshiftMaxRpmAfter) Shift(-1, finalDrive);
            }
        }
    }
}
