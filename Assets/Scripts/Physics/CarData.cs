using System;
using System.Collections.Generic;

namespace HotLaps.Physics
{
    /// <summary>
    /// Datos fijos de un auto (R1 y R1b), en SI. Hay una instancia por auto; <see cref="CarSpecs"/> lee la del auto
    /// elegido. Los marcados "calibrable" se ajustan con el banco de aceleración.
    /// </summary>
    public sealed class CarData
    {
        public string Id;
        public string DisplayName;
        public string Drivetrain;          // texto para la tarjeta del menú

        // --- Auto real ---
        public float Mass;                 // kg
        public float Wheelbase;            // m
        public float[] GearRatios;
        public float ReverseRatio;
        public float RealZeroTo100;        // s, del auto real
        public float RealTopSpeedKmh;      // km/h, del auto real

        // --- Motor ---
        public float[] TorqueCurveRpm;
        public float[] TorqueCurveNm;
        public float IdleRpm;
        public float RedlineRpm;
        public float EngineInertia;        // kg·m²
        public float EngineBrakeBase;      // Nm
        public float EngineBrakePerRpm;    // Nm/rpm

        // --- Transmisión ---
        public float FinalDrive;
        public float DrivetrainEfficiency;
        public float ShiftTime;            // s
        public float ClutchCapacity;       // Nm

        // --- Aire y rodadura ---
        public float DragArea;             // Cd·A en m²
        public float AirDensity = 1.20f;   // kg/m³
        public float RollingCoefficient;

        // --- Ruedas ---
        public float WheelRadius;          // m
        public float WheelInertia;         // kg·m² por rueda
        public float TireRate;             // N/m, rigidez vertical de la cubierta (estimada, R1)
        public float TireRadius;           // m, radio sin carga del modelo (solo visual)
        public float RimRadius;            // m, borde de la llanta (solo visual)
        public float TrackFront, TrackRear;
        public float MaxSteerAngle;        // rad

        // --- Chasis ---
        public float CgHeight;             // m
        public float PitchInertia, YawInertia, RollInertia;   // kg·m²

        // --- Suspensión (en rueda) ---
        public float MotionRatio;
        public float DamperFront, DamperRear;          // N·s/m
        public float AntiRollFront, AntiRollRear;      // N/m de diferencia entre ruedas
        public float SuspensionTravel;                 // ± m

        // --- Frenos ---
        public float BrakeTorqueTotal;     // Nm entre las 4 ruedas al 100 %
        public float HandbrakeTorque;      // Nm por rueda trasera

        // --- Neumático (Pacejka) ---
        public float LongB, LongC, LongE;
        public float LatB, LatC, LatE;
        public float RelaxationLengthLong, RelaxationLengthLat;   // m

        /// <summary>Valores de fábrica del setup que difieren de los de R2 (los del MX-5).</summary>
        public Dictionary<ParamId, float> SetupFactory = new Dictionary<ParamId, float>();

        /// <summary>Torque a plena carga interpolado linealmente en la curva (Nm).</summary>
        public float FullLoadTorque(float rpm)
        {
            float[] x = TorqueCurveRpm;
            float[] y = TorqueCurveNm;
            if (rpm <= x[0]) return y[0] * MathF.Max(0f, rpm / x[0]);
            for (int i = 1; i < x.Length; i++)
            {
                if (rpm <= x[i])
                {
                    float t = (rpm - x[i - 1]) / (x[i] - x[i - 1]);
                    return y[i - 1] + t * (y[i] - y[i - 1]);
                }
            }
            return y[y.Length - 1];
        }

        private const float Deg = MathF.PI / 180f;

        /// <summary>Mazda MX-5 NA 1.6 (R1).</summary>
        public static readonly CarData Mx5 = new CarData
        {
            Id = "mx5", DisplayName = "Mazda MX-5 NA 1.6", Drivetrain = "tracción trasera, caja de 5",
            Mass = 955f, Wheelbase = 2.265f,
            GearRatios = new[] { 3.136f, 1.888f, 1.330f, 1.000f, 0.814f }, ReverseRatio = 3.758f,
            RealZeroTo100 = 8.7f, RealTopSpeedKmh = 185f,
            TorqueCurveRpm = new[] { 1000f, 2000f, 3000f, 4000f, 5500f, 6500f, 7200f },
            TorqueCurveNm = new[] { 85f, 110f, 126f, 134f, 135f, 126f, 105f },
            IdleRpm = 850f, RedlineRpm = 7200f, EngineInertia = 0.12f,
            EngineBrakeBase = 20f, EngineBrakePerRpm = 0.004f,
            FinalDrive = 4.30f, DrivetrainEfficiency = 0.92f, ShiftTime = 0.25f, ClutchCapacity = 220f,
            DragArea = 0.82f, RollingCoefficient = 0.010f,
            WheelRadius = 0.289f, TireRate = 200000f, TireRadius = 0.2945f, RimRadius = 0.19f, WheelInertia = 0.9f, TrackFront = 1.41f, TrackRear = 1.43f, MaxSteerAngle = 35f * Deg,
            CgHeight = 0.46f, PitchInertia = 1200f, YawInertia = 1350f, RollInertia = 350f,
            MotionRatio = 0.72f, DamperFront = 1500f, DamperRear = 1300f,
            AntiRollFront = 8000f, AntiRollRear = 4000f, SuspensionTravel = 0.09f,
            BrakeTorqueTotal = 3200f, HandbrakeTorque = 1200f,
            LongB = 10f, LongC = 1.65f, LongE = 0.97f, LatB = 9f, LatC = 1.30f, LatE = -0.5f,
            RelaxationLengthLong = 0.30f, RelaxationLengthLat = 0.40f,
        };

        /// <summary>BMW M3 E30 Sport Evolution 1990 (R1b). El neumático usa el mismo modelo que el MX-5.</summary>
        public static readonly CarData E30M3 = new CarData
        {
            Id = "e30", DisplayName = "BMW M3 E30 Sport Evolution", Drivetrain = "tracción trasera, autoblocante, caja de 5",
            Mass = 1200f, Wheelbase = 2.562f,
            GearRatios = new[] { 3.72f, 2.40f, 1.77f, 1.26f, 1.00f }, ReverseRatio = 4.23f,
            RealZeroTo100 = 6.5f, RealTopSpeedKmh = 248f,   // fábrica (catálogo ADAC)
            // 175 kW a 7000 rpm: T = P/ω = 175000 / (7000·2π/60) ≈ 239 Nm.
            TorqueCurveRpm = new[] { 1000f, 2000f, 3000f, 4000f, 4750f, 6000f, 7000f, 7250f },
            TorqueCurveNm = new[] { 115f, 165f, 198f, 226f, 240f, 240f, 239f, 225f },
            IdleRpm = 900f, RedlineRpm = 7250f, EngineInertia = 0.15f,
            EngineBrakeBase = 25f, EngineBrakePerRpm = 0.005f,
            FinalDrive = 3.25f, DrivetrainEfficiency = 0.90f, ShiftTime = 0.25f, ClutchCapacity = 340f,
            DragArea = 0.72f, RollingCoefficient = 0.011f,
            // 225/45 R16: r = 16·0,0254/2 + 0,45·0,225 ≈ 0,305 m
            WheelRadius = 0.305f, TireRate = 250000f, TireRadius = 0.304f, RimRadius = 0.215f, WheelInertia = 1.1f, TrackFront = 1.412f, TrackRear = 1.424f, MaxSteerAngle = 35f * Deg,
            CgHeight = 0.50f, PitchInertia = 1650f, YawInertia = 1850f, RollInertia = 450f,
            MotionRatio = 0.72f, DamperFront = 1900f, DamperRear = 1700f,
            AntiRollFront = 10000f, AntiRollRear = 5000f, SuspensionTravel = 0.09f,
            BrakeTorqueTotal = 4000f, HandbrakeTorque = 1400f,
            LongB = 10f, LongC = 1.65f, LongE = 0.97f, LatB = 9f, LatC = 1.30f, LatE = -0.5f,
            RelaxationLengthLong = 0.30f, RelaxationLengthLat = 0.40f,
            SetupFactory = new Dictionary<ParamId, float>
            {
                { ParamId.Mass, 1200f }, { ParamId.CgHeight, 0.50f }, { ParamId.FrontWeight, 52f },
                { ParamId.FinalDrive, 3.25f }, { ParamId.DifferentialType, 1f }, { ParamId.DifferentialLock, 25f },
                { ParamId.SpringFront, 32f }, { ParamId.SpringRear, 38f },
            },
        };

        public static readonly CarData[] All = { Mx5, E30M3 };

        public static CarData ById(string id) => Array.Find(All, c => c.Id == id) ?? Mx5;
    }
}
