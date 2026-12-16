using HotLaps.Physics;
using HotLaps.Vehicle;
using NUnit.Framework;
using UnityEngine;

namespace HotLaps.Tests
{
    /// <summary>Tests del auto completo con Physics.simulationMode = Script y Physics.Simulate(0,005).</summary>
    public class CarPlayModeTests
    {
        private const float Dt = 0.005f;
        private GameObject ground;
        private CarController car;

        [SetUp]
        public void SetUp()
        {
            UnityEngine.Physics.simulationMode = SimulationMode.Script;
        }

        [TearDown]
        public void TearDown()
        {
            if (car != null) Object.DestroyImmediate(car.gameObject);
            if (ground != null) Object.DestroyImmediate(ground);
            UnityEngine.Physics.simulationMode = SimulationMode.FixedUpdate;
        }

        private void Build(float slopePercent)
        {
            float angle = Mathf.Atan(slopePercent / 100f) * Mathf.Rad2Deg;
            Quaternion tilt = Quaternion.Euler(-angle, 0f, 0f);
            ground = GameObject.CreatePrimitive(PrimitiveType.Plane);
            ground.transform.SetPositionAndRotation(Vector3.zero, tilt);
            ground.transform.localScale = new Vector3(100f, 1f, 100f);
            car = CarController.CreatePrimitiveCar(Vector3.zero, tilt);
            car.UseExternalControls = true;
            car.DrawGizmos = false;
            UnityEngine.Physics.SyncTransforms();
        }

        private void Run(float seconds, System.Action perStep = null)
        {
            int steps = Mathf.RoundToInt(seconds / Dt);
            for (int i = 0; i < steps; i++)
            {
                car.Step(Dt);
                UnityEngine.Physics.Simulate(Dt);
                perStep?.Invoke();
            }
        }

        private float TotalLoad()
        {
            float sum = 0f;
            foreach (WheelData w in car.Wheels) sum += w.Fz;
            return sum;
        }

        [Test]
        public void StandingStillDoesNotDriftOrVibrate()
        {
            Build(0f);
            Vector3 start = car.transform.position;
            float maxSpeedAfterSettle = 0f;
            float t = 0f;
            Run(5f, () =>
            {
                t += Dt;
                if (t > 1f) maxSpeedAfterSettle = Mathf.Max(maxSpeedAfterSettle, car.Body.linearVelocity.magnitude);
            });

            float drift = (car.transform.position - start).magnitude;
            float weight = car.Setup.Mass * CarSpecs.Gravity;
            Debug.Log($"[Quieto] deriva {drift * 100f:F2} cm, vel. máx. {maxSpeedAfterSettle:F4} m/s, cargas {TotalLoad():F0} N de {weight:F0} N");
            Assert.Less(drift, 0.02f, "deriva");
            Assert.Less(maxSpeedAfterSettle, 0.01f, "vibra");
            Assert.AreEqual(weight, TotalLoad(), 0.02f * weight, "suma de cargas");
        }

        [Test]
        public void BrakedOnTenPercentRampHolds()
        {
            Build(10f);
            // Caja manual: con la automática, el freno pisado y detenido pone reversa (R4).
            car.Powertrain.Automatic = false;
            car.ExternalControls = new CarControls { Brake = 1f };
            Vector3 start = car.transform.position;
            Run(5f);
            float drift = (car.transform.position - start).magnitude;
            Debug.Log($"[Rampa 10 %] deriva {drift * 100f:F2} cm");
            Assert.Less(drift, 0.05f);
        }

        [Test]
        public void BrakingMovesLoadForward()
        {
            Build(0f);
            car.SetInitialSpeed(20f, 3);
            car.ExternalControls = new CarControls { Brake = 1f };
            Run(0.5f);
            float front = car.Wheels[0].Fz + car.Wheels[1].Fz;
            float rear = car.Wheels[2].Fz + car.Wheels[3].Fz;
            Debug.Log($"[Frenando] delante {front:F0} N, detrás {rear:F0} N, {car.Speed * 3.6f:F0} km/h");
            Assert.Greater(front, rear * 1.2f);
        }

        /// <summary>Resultado de frenar desde 60 km/h hasta parar y seguir frenando 5 s.</summary>
        private struct StopResult
        {
            public float YawTotal;          // grados, desde el inicio
            public float LateralTotal;      // m, desde el inicio (positivo = derecha)
            public float YawAfterStop;      // grados, desde que se detuvo
            public float DriftAfterStop;    // m, desde que se detuvo
            public bool Stopped;
            public bool ReverseEngaged;
        }

        private StopResult BrakeToStop(string label, float brake, float handbrake, float steer)
        {
            Build(0f);
            car.SetInitialSpeed(60f / 3.6f, 3);
            car.ExternalControls = new CarControls { Brake = brake, Handbrake = handbrake, Steer = steer };
            Vector3 start = car.transform.position;
            Vector3 startRight = car.transform.right;
            float startYaw = car.transform.eulerAngles.y;

            var r = new StopResult();
            Vector3 stopPos = Vector3.zero;
            float stopYaw = 0f, t = 0f, holdUntil = float.MaxValue, nextLog = 0f;
            var log = new System.Text.StringBuilder($"[{label}] t | marcha freno dir | v | por rueda FL FR RL RR: ω κ tanα Fx Fy Fz\n");

            while (t < holdUntil && t < 20f)
            {
                Run(Dt);
                t += Dt;
                if (car.Powertrain.Gear == -1) r.ReverseEngaged = true;
                if (!r.Stopped && car.Speed < 0.05f)
                {
                    r.Stopped = true;
                    stopPos = car.transform.position;
                    stopYaw = car.transform.eulerAngles.y;
                    holdUntil = t + 5f;
                    nextLog = t;
                }
                if (r.Stopped && t >= nextLog)
                {
                    nextLog += 1f;
                    log.Append($"{t:F2} | {car.Powertrain.Gear} {brake:F1} {car.SteerAngle * Mathf.Rad2Deg:F2}° | {car.Speed:F3} |");
                    foreach (WheelData w in car.Wheels)
                        log.Append($" {w.Name}: {w.Tire.AngularVelocity:F2} {w.Tire.SlipRatio:F3} {w.Tire.TanSlipAngle:F3} {w.Fx:F0} {w.Fy:F0} {w.Fz:F0};");
                    log.Append('\n');
                }
            }

            r.YawTotal = Mathf.DeltaAngle(startYaw, car.transform.eulerAngles.y);
            r.LateralTotal = Vector3.Dot(car.transform.position - start, startRight);
            r.YawAfterStop = Mathf.DeltaAngle(stopYaw, car.transform.eulerAngles.y);
            r.DriftAfterStop = (car.transform.position - stopPos).magnitude;
            log.Append($"giro total {r.YawTotal:F2}°, lateral {r.LateralTotal:F3} m, detenido: giro {r.YawAfterStop:F3}°, deriva {r.DriftAfterStop * 100f:F2} cm, reversa {r.ReverseEngaged}");
            Debug.Log(log.ToString());

            Object.DestroyImmediate(car.gameObject);
            Object.DestroyImmediate(ground);
            return r;
        }

        private static void AssertHolds(StopResult r)
        {
            Assert.IsTrue(r.Stopped, "no se detuvo");
            Assert.IsFalse(r.ReverseEngaged, "entró la marcha atrás con el freno pisado");
            Assert.Less(Mathf.Abs(r.YawAfterStop), 0.5f, "giro detenido (°)");
            Assert.Less(r.DriftAfterStop, 0.05f, "deriva detenido (m)");
        }

        [Test]
        public void BrakingToStopStaysStill()
        {
            AssertHolds(BrakeToStop("Freno", 1f, 0f, 0f));
        }

        [Test]
        public void HandbrakeToStopStaysStill()
        {
            AssertHolds(BrakeToStop("Freno de mano", 0f, 1f, 0f));
        }

        [Test]
        public void BrakingWhileSteeringIsMirrored()
        {
            StopResult left = BrakeToStop("Freno + izquierda", 1f, 0f, -0.3f);
            StopResult right = BrakeToStop("Freno + derecha", 1f, 0f, 0.3f);
            AssertHolds(left);
            AssertHolds(right);
            // Espejado: mismo módulo y signo opuesto, ±5 %.
            Assert.AreEqual(-left.YawTotal, right.YawTotal, 0.05f * Mathf.Abs(left.YawTotal), "giro no espejado");
            Assert.AreEqual(-left.LateralTotal, right.LateralTotal, 0.05f * Mathf.Abs(left.LateralTotal), "desplazamiento no espejado");
        }

        [Test]
        public void ReverseNeedsBrakeReleasedAndPressedAgain()
        {
            Build(0f);
            car.ExternalControls = new CarControls { Brake = 1f };
            Run(1f);
            Assert.AreNotEqual(-1, car.Powertrain.Gear, "entró reversa sin soltar S");
            car.ExternalControls = new CarControls();
            Run(0.2f);
            car.ExternalControls = new CarControls { Brake = 1f };
            Run(0.5f);
            Assert.AreEqual(-1, car.Powertrain.Gear, "no entró reversa al volver a pisar S");
        }

        /// <summary>
        /// Frenada en curva a 90 km/h (~0,8 g lateral) con ABS: la caja rebaja sola y el embrague vuelve a acoplar.
        /// Las traseras no tienen que bloquearse (κ = −1): con el punta-taco y el ABS quedan cerca del pico.
        /// </summary>
        [TestCase(1f)]
        [TestCase(0.6f)]
        public void TrailBrakingWithAbsDoesNotLockRearWheels(float pedal)
        {
            Build(0f);
            car.Setup.Set(ParamId.Abs, 1f);
            car.SetInitialSpeed(25f, 3);
            car.ExternalControls = new CarControls { Steer = 0.045f, Throttle = 0.35f };
            Run(2f);
            float minRear = 0f;
            car.ExternalControls = new CarControls { Steer = 0.045f, Brake = pedal };
            Run(1.5f, () => minRear = Mathf.Min(minRear, Mathf.Min(car.Wheels[2].Tire.SlipRatio, car.Wheels[3].Tire.SlipRatio)));
            Debug.Log($"[Frenada en curva] pedal {pedal}: κ trasero mínimo {minRear:F2}");
            Assert.Greater(minRear, -0.5f, "se bloquearon las traseras");
        }

        [Test]
        public void TurningMovesLoadToOutsideWheels()
        {
            Build(0f);
            car.SetInitialSpeed(15f, 2);
            car.ExternalControls = new CarControls { Steer = 0.3f, Throttle = 0.3f };
            Run(2f);
            float left = car.Wheels[0].Fz + car.Wheels[2].Fz;
            float right = car.Wheels[1].Fz + car.Wheels[3].Fz;
            float yawRate = car.Body.angularVelocity.y;
            Debug.Log($"[Doblando a la derecha] izquierda {left:F0} N, derecha {right:F0} N, guiñada {yawRate:F2} rad/s");
            Assert.Greater(yawRate, 0.1f, "no dobla a la derecha");
            Assert.Greater(left, right * 1.2f, "la carga no pasó afuera");
        }
    }
}
