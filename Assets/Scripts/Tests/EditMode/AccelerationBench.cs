using System;
using HotLaps.Physics;

namespace HotLaps.Tests
{
    /// <summary>
    /// Banco de aceleración en línea recta: masa puntual + transferencia de carga longitudinal,
    /// con las mismas clases de física que usa el auto.
    /// </summary>
    public static class AccelerationBench
    {
        public struct Result
        {
            public float ZeroTo100;     // s (NaN si no llegó)
            public float TopSpeed;      // m/s
            public bool HasNaN;
            public bool WheelOmegaSignFlip;
            public int FinalGear;
        }

        public static Result Run(CarSetup setup, float duration, float dt = 0.005f, int substeps = 4)
        {
            var powertrain = new Powertrain { Automatic = true };
            var tire = TireModel.Default;
            var front = new[] { new TireState(), new TireState() };
            var rear = new[] { new TireState(), new TireState() };
            var all = new[] { front[0], front[1], rear[0], rear[1] };
            var lastOmega = new float[4];

            float m = setup.Mass;
            float grip = setup.TireGrip * setup.ConditionFactor;
            float v = 0f, a = 0f, t = 0f;
            float sub = dt / substeps;
            var result = new Result { ZeroTo100 = float.NaN };

            while (t < duration)
            {
                // Transferencia longitudinal: ΔFz = m · a · h / L (por eje), la mitad por rueda.
                float transfer = m * a * setup.CgHeight / CarSpecs.Wheelbase;
                float fzFront = MathF.Max(0f, setup.StaticWheelLoad(true) - 0.5f * transfer);
                float fzRear = MathF.Max(0f, setup.StaticWheelLoad(false) + 0.5f * transfer);

                float fxSum = 0f;
                for (int i = 0; i < substeps; i++)
                {
                    PowertrainOutput drive = powertrain.Step(new PowertrainInput
                    {
                        Throttle = 1f,
                        WheelOmegaLeft = rear[0].AngularVelocity,
                        WheelOmegaRight = rear[1].AngularVelocity,
                        PowerScale = setup.PowerScale,
                        FinalDrive = setup.FinalDrive,
                        DifferentialLock = setup.DifferentialLock,
                        VehicleSpeed = v
                    }, sub);

                    for (int w = 0; w < 2; w++)
                    {
                        tire.Step(front[w], new TireInput
                        {
                            Fz = fzFront, Vx = v, Inertia = CarSpecs.WheelInertia, Grip = grip
                        }, sub);
                        tire.Step(rear[w], new TireInput
                        {
                            Fz = fzRear, Vx = v, Grip = grip,
                            DriveTorque = w == 0 ? drive.TorqueLeft : drive.TorqueRight,
                            Inertia = drive.WheelInertia
                        }, sub);
                    }

                    for (int w = 0; w < 4; w++)
                    {
                        float omega = all[w].AngularVelocity;
                        if (float.IsNaN(omega) || float.IsNaN(all[w].Fx)) result.HasNaN = true;
                        if (omega * lastOmega[w] < 0f) result.WheelOmegaSignFlip = true;
                        lastOmega[w] = omega;
                        fxSum += all[w].Fx / substeps;
                    }
                }

                // m · a = ΣFx − ½ρCdA v²
                a = (fxSum - AeroModel.DragForce(setup.DragArea, v)) / m;
                v += a * dt;
                t += dt;

                if (float.IsNaN(v)) { result.HasNaN = true; break; }
                if (float.IsNaN(result.ZeroTo100) && v >= 100f / 3.6f) result.ZeroTo100 = t;
                result.TopSpeed = MathF.Max(result.TopSpeed, v);
            }

            result.FinalGear = powertrain.Gear;
            return result;
        }
    }
}
