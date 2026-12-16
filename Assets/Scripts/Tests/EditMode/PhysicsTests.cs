using System;
using HotLaps.Physics;
using NUnit.Framework;
using UnityEngine;

namespace HotLaps.Tests
{
    public class TireTests
    {
        private static readonly TireModel Tire = TireModel.Default;
        private static float Fz0 => CarSpecs.NominalWheelLoad;

        [Test]
        public void ZeroSlipGivesZeroForce()
        {
            Assert.AreEqual(0f, Tire.LongitudinalCurve(0f), 1e-6f);
            Assert.AreEqual(0f, Tire.LateralCurve(0f), 1e-6f);
            (float fx, float fy) = Tire.Combined(0f, 0f, Fz0);
            Assert.AreEqual(0f, fx, 1e-6f);
            Assert.AreEqual(0f, fy, 1e-6f);
        }

        [Test]
        public void CurvesAreOdd()
        {
            for (float x = 0.01f; x < 1.5f; x += 0.05f)
            {
                Assert.AreEqual(-Tire.LongitudinalCurve(x), Tire.LongitudinalCurve(-x), 1e-5f);
                Assert.AreEqual(-Tire.LateralCurve(x), Tire.LateralCurve(-x), 1e-5f);
                (float fx, float fy) = Tire.Combined(x, 0.5f * x, Fz0);
                (float nfx, float nfy) = Tire.Combined(-x, -0.5f * x, Fz0);
                Assert.AreEqual(-fx, nfx, 1e-3f);
                Assert.AreEqual(-fy, nfy, 1e-3f);
            }
        }

        [Test]
        public void PeakEqualsMuTimesLoad()
        {
            const float mu = 1.0f;
            float d = TireModel.PeakForce(mu, Fz0);
            float maxFx = 0f, maxFy = 0f;
            for (float x = 0f; x <= 2f; x += 0.0005f)
            {
                maxFx = MathF.Max(maxFx, Tire.Combined(x, 0f, d).fx);
                maxFy = MathF.Max(maxFy, Tire.Combined(0f, x, d).fy);
            }
            Assert.AreEqual(mu * Fz0, maxFx, 0.03f * mu * Fz0);
            Assert.AreEqual(mu * Fz0, maxFy, 0.03f * mu * Fz0);
        }

        [Test]
        public void CombinedForceNeverExceedsMuTimesLoad()
        {
            float d = TireModel.PeakForce(1.2f, Fz0);
            for (float k = -2f; k <= 2f; k += 0.02f)
            for (float a = -1.2f; a <= 1.2f; a += 0.02f)
            {
                (float fx, float fy) = Tire.Combined(k, a, d);
                Assert.LessOrEqual(MathF.Sqrt(fx * fx + fy * fy), d * 1.0001f, $"κ={k} α={a}");
            }
            Assert.LessOrEqual(d, 1.2f * Fz0 * 1.0001f);
        }

        [Test]
        public void MoreLoadMoreForceButLessPerNewton()
        {
            float prevForce = 0f, prevRatio = float.MaxValue;
            for (float fz = 500f; fz <= 8000f; fz += 250f)
            {
                float d = TireModel.PeakForce(1f, fz);
                float force = Tire.Combined(Tire.PeakSlipRatio, 0f, d).fx;
                float ratio = force / fz;
                Assert.Greater(force, prevForce, $"Fz={fz}");
                Assert.LessOrEqual(ratio, prevRatio + 1e-6f, $"Fz={fz}");
                prevForce = force;
                prevRatio = ratio;
            }
            Assert.Less(TireModel.PeakForce(1f, 2f * Fz0) / (2f * Fz0), TireModel.PeakForce(1f, Fz0) / Fz0);
        }

        [Test]
        public void LockedWheelStopsWithoutReversing()
        {
            var setup = new CarSetup();
            setup.Set(ParamId.BrakeForce, 150f);
            setup.Set(ParamId.BrakeBias, 80f);
            float brake = BrakeModel.WheelBrakeTorque(setup.BrakeTorqueTotal, setup.BrakeBiasFront, true, 1f, false, 0f);

            const float v = 20f;
            var s = new TireState { AngularVelocity = v / CarSpecs.WheelRadius };
            const float dt = 0.005f / 4f;
            bool reachedZero = false;
            for (int i = 0; i < 4 * 200 * 3; i++)
            {
                Tire.Step(s, new TireInput
                {
                    Fz = Fz0, Vx = v, BrakeTorque = brake, Inertia = CarSpecs.WheelInertia, Grip = 1f
                }, dt);
                Assert.GreaterOrEqual(s.AngularVelocity, 0f, $"paso {i}");
                if (s.AngularVelocity == 0f) reachedZero = true;
            }
            Assert.IsTrue(reachedZero);
            Assert.AreEqual(0f, s.AngularVelocity);
        }
    }

    public class PowertrainTests
    {
        [Test]
        public void LaunchFromStandstillIsStable()
        {
            var r = AccelerationBench.Run(new CarSetup(), 10f);
            Assert.IsFalse(r.HasNaN, "NaN");
            Assert.IsFalse(r.WheelOmegaSignFlip, "ω cambió de signo");
        }

        [Test]
        public void OpenDifferentialSplitsHalf()
        {
            (float l, float r) = Powertrain.Differential(300f, 10f, 25f, 0f, 1f, 0.00125f);
            Assert.AreEqual(150f, l, 1e-4f);
            Assert.AreEqual(150f, r, 1e-4f);
        }

        [Test]
        public void FullyLockedDifferentialEqualizesSpeeds()
        {
            const float dt = 0.00125f;
            float inertia = CarSpecs.WheelInertia;
            float wl = 10f, wr = 25f;
            float startDiff = MathF.Abs(wl - wr);
            for (int i = 0; i < 10; i++)
            {
                (float tl, float tr) = Powertrain.Differential(300f, wl, wr, 1f, inertia, dt);
                float before = wl - wr;
                wl += dt * tl / inertia;
                wr += dt * tr / inertia;
                Assert.GreaterOrEqual((wl - wr) * before, -1e-6f, "invirtió la diferencia");
            }
            Assert.Less(MathF.Abs(wl - wr), 0.01f * startDiff);
        }

        [Test]
        public void DownshiftBlipsEngineTowardGearboxSpeed()
        {
            // 2ª a 4000 rpm, rebaja a 1ª con las ruedas a velocidad constante: el motor tiene que subir de vueltas.
            var p = new Powertrain { Automatic = false };
            float ratio2 = Powertrain.GearRatio(2) * CarSpecs.FinalDrive;
            float omegaWheel = 4000f * 2f * MathF.PI / 60f / ratio2;
            var input = new PowertrainInput
            {
                WheelOmegaLeft = omegaWheel, WheelOmegaRight = omegaWheel, PowerScale = 1f,
                FinalDrive = CarSpecs.FinalDrive, VehicleSpeed = omegaWheel * CarSpecs.WheelRadius
            };
            p.SetGear(2);
            for (int i = 0; i < 400; i++) p.Step(input, 0.00125f);   // 0,5 s: termina el cambio y traba el embrague
            Assert.IsTrue(p.ClutchLocked);
            float before = p.EngineRpm;
            p.Shift(-1, CarSpecs.FinalDrive);
            while (p.IsShifting) p.Step(input, 0.00125f);
            Assert.Greater(p.EngineRpm, before + 1000f, "el punta-taco no subió el motor durante el cambio");
        }

        [Test]
        public void AbsReleasesBrakeCompletelyWhenWheelLocks()
        {
            Assert.AreEqual(0f, BrakeModel.WheelBrakeTorque(3200f, 0.65f, false, 1f, true, -0.30f));
            float full = BrakeModel.WheelBrakeTorque(3200f, 0.65f, false, 1f, true, -0.10f);
            Assert.AreEqual(full * 0.5f, BrakeModel.WheelBrakeTorque(3200f, 0.65f, false, 1f, true, -0.20f), 1e-3f);
        }
    }

    public class SteeringFeelTests
    {
        private static readonly TireModel Tire = TireModel.Default;

        private static float FrontFy(float alpha) =>
            Tire.Combined(0f, alpha, TireModel.PeakForce(1f, CarSpecs.NominalWheelLoad)).fy;

        private static float Moment(float alpha) =>
            SteeringFeel.AligningMoment(FrontFy(alpha), MathF.Abs(alpha) / Tire.PeakSlipAngle);

        [Test]
        public void StraightGivesZero()
        {
            var feel = new SteeringFeel();
            float output = 0f;
            for (int i = 0; i < 100; i++)
                output = feel.Update(0f, 0f, 0f, 0f, 540f, 1f, 30f, 0f, 0.005f);
            Assert.AreEqual(0f, output, 1e-6f);
        }

        [Test]
        public void AlwaysTendsToCenter()
        {
            for (float a = -1.2f; a <= 1.2f; a += 0.01f)
            {
                if (MathF.Abs(a) < 1e-4f) continue;
                Assert.Less(Moment(a) * a, 0f, $"α={a}");
            }
        }

        [Test]
        public void LightensPastPeakGrip()
        {
            float peak = Tire.PeakSlipAngle;
            float before = MathF.Abs(Moment(0.7f * peak));
            float after = MathF.Abs(Moment(1.3f * peak));
            Assert.Less(after, before);

            float maxBelowPeak = 0f;
            for (float a = 0.01f; a < peak; a += 0.001f) maxBelowPeak = MathF.Max(maxBelowPeak, MathF.Abs(Moment(a)));
            Assert.Less(MathF.Abs(Moment(peak)), maxBelowPeak);
        }
    }

    public class AccelerationBenchTests
    {
        [Test]
        public void ZeroToHundredAndTopSpeed()
        {
            var r = AccelerationBench.Run(new CarSetup(), 180f);
            float top = r.TopSpeed * 3.6f;
            Debug.Log($"[Banco] 0-100: {r.ZeroTo100:F2} s | máxima: {top:F1} km/h | marcha final: {r.FinalGear}");
            TestContext.WriteLine($"0-100 = {r.ZeroTo100:F2} s, Vmax = {top:F1} km/h");
            Assert.IsFalse(r.HasNaN);
            Assert.AreEqual(8.7f, r.ZeroTo100, 0.4f, "0-100 km/h");
            Assert.AreEqual(185f, top, 5f, "velocidad máxima");
        }
    }
}
