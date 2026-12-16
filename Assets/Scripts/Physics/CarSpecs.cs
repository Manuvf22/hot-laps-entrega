using System;

namespace HotLaps.Physics
{
    /// <summary>
    /// Datos fijos del auto elegido (R1 / R1b), en SI. Fase 9i: cada auto es un <see cref="CarData"/> y acá se lee
    /// el de <see cref="Current"/>; la física es la misma para todos.
    /// </summary>
    public static class CarSpecs
    {
        public const float Gravity = 9.81f;

        /// <summary>Auto elegido. Lo fija GameSettings al arrancar y el menú al elegir auto.</summary>
        public static CarData Current { get; set; } = CarData.Mx5;

        // --- Auto real ---
        public static float Mass => Current.Mass;
        public static float Wheelbase => Current.Wheelbase;
        public static float[] GearRatios => Current.GearRatios;
        public static float ReverseRatio => Current.ReverseRatio;

        // --- Motor ---
        public static float[] TorqueCurveRpm => Current.TorqueCurveRpm;
        public static float[] TorqueCurveNm => Current.TorqueCurveNm;
        public static float IdleRpm => Current.IdleRpm;
        public static float RedlineRpm => Current.RedlineRpm;
        public static float EngineInertia => Current.EngineInertia;
        // Freno motor al soltar: T = base + k · rpm
        public static float EngineBrakeBase => Current.EngineBrakeBase;
        public static float EngineBrakePerRpm => Current.EngineBrakePerRpm;

        // --- Transmisión ---
        public static float FinalDrive => Current.FinalDrive;
        public static float DrivetrainEfficiency => Current.DrivetrainEfficiency;
        public static float ShiftTime => Current.ShiftTime;
        public static float ClutchCapacity => Current.ClutchCapacity;

        // --- Aire y rodadura ---
        public static float DragArea => Current.DragArea;
        public static float AirDensity => Current.AirDensity;
        public static float RollingCoefficient => Current.RollingCoefficient;

        // --- Ruedas ---
        public static float WheelRadius => Current.WheelRadius;
        public static float TireRate => Current.TireRate;
        public static float TireRadius => Current.TireRadius;
        public static float RimRadius => Current.RimRadius;
        public static float WheelInertia => Current.WheelInertia;
        public static float TrackFront => Current.TrackFront;
        public static float TrackRear => Current.TrackRear;
        public static float MaxSteerAngle => Current.MaxSteerAngle;

        // --- Chasis ---
        public static float CgHeight => Current.CgHeight;
        public static float PitchInertia => Current.PitchInertia;
        public static float YawInertia => Current.YawInertia;
        public static float RollInertia => Current.RollInertia;

        // --- Suspensión (en rueda) ---
        public static float MotionRatio => Current.MotionRatio;
        public static float DamperFront => Current.DamperFront;
        public static float DamperRear => Current.DamperRear;
        public static float AntiRollFront => Current.AntiRollFront;
        public static float AntiRollRear => Current.AntiRollRear;
        public static float SuspensionTravel => Current.SuspensionTravel;

        // --- Frenos ---
        public static float BrakeTorqueTotal => Current.BrakeTorqueTotal;
        public static float HandbrakeTorque => Current.HandbrakeTorque;

        // --- Neumático (Pacejka) ---
        public static float LongB => Current.LongB;
        public static float LongC => Current.LongC;
        public static float LongE => Current.LongE;
        public static float LatB => Current.LatB;
        public static float LatC => Current.LatC;
        public static float LatE => Current.LatE;
        public static float RelaxationLengthLong => Current.RelaxationLengthLong;
        public static float RelaxationLengthLat => Current.RelaxationLengthLat;

        /// <summary>Carga estática de fábrica por rueda: Fz0 = m·g/4 (reparto 50/50).</summary>
        public static float NominalWheelLoad => Mass * Gravity / 4f;

        /// <summary>Torque a plena carga interpolado linealmente en la curva (Nm).</summary>
        public static float FullLoadTorque(float rpm) => Current.FullLoadTorque(rpm);
    }
}
