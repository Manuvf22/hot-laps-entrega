using HotLaps.Physics;
using HotLaps.Vehicle;
using NUnit.Framework;
using UnityEngine;

namespace HotLaps.Tests
{
    /// <summary>Fase 6: validación con el auto completo del juego y setups extremos.</summary>
    public class ValidationPlayModeTests
    {
        private const float Dt = 0.005f;
        private GameObject ground;
        private CarController car;
        private ValidationRun run;

        [SetUp]
        public void SetUp() => UnityEngine.Physics.simulationMode = SimulationMode.Script;

        [TearDown]
        public void TearDown()
        {
            if (run != null) Object.DestroyImmediate(run.gameObject);
            if (car != null) Object.DestroyImmediate(car.gameObject);
            if (ground != null) Object.DestroyImmediate(ground);
            UnityEngine.Physics.simulationMode = SimulationMode.FixedUpdate;
            Time.timeScale = 1f;
        }

        /// <summary>Piso de asfalto: caja de ancho × largo con la cara superior en y = 0, desde z = −50.</summary>
        private void Build(float width, float length)
        {
            ground = GameObject.CreatePrimitive(PrimitiveType.Cube);
            ground.transform.position = new Vector3(0f, -0.5f, -50f + length * 0.5f);
            ground.transform.localScale = new Vector3(width, 1f, length);
            car = CarController.CreatePrimitiveCar(Vector3.zero, Quaternion.identity);
            car.DrawGizmos = false;
            UnityEngine.Physics.SyncTransforms();
        }

        [Test]
        public void FactoryCarMatchesRealCar()
        {
            Build(12f, 8000f);
            run = new GameObject("Validation").AddComponent<ValidationRun>();
            run.Car = car;

            // Como en la escena: el auto queda un rato quieto sin pedales antes de apretar el botón
            // (así se arma el cambio de sentido de la caja automática, R4).
            car.UseExternalControls = true;
            for (int i = 0; i < 200; i++)
            {
                car.Step(Dt);
                UnityEngine.Physics.Simulate(Dt);
            }
            run.Begin(accelerated: false);

            int guard = 0;
            while (run.State != ValidationRun.Phase.Done && guard++ < 40000)
            {
                car.Step(Dt);
                UnityEngine.Physics.Simulate(Dt);
                run.Tick(Dt);
            }

            Debug.Log($"[Validación] 0-100: {run.ZeroTo100:F2} s | máxima: {run.TopSpeedKmh:F1} km/h | " +
                      $"marcha: {car.Powertrain.Gear} | desvío lateral: {car.transform.position.x:F2} m");
            Assert.IsFalse(run.HasNaN, "NaN");
            Assert.AreEqual(ValidationRun.RealZeroTo100, run.ZeroTo100, ValidationRun.ZeroTo100Tolerance, "0-100 km/h");
            Assert.AreEqual(ValidationRun.RealTopSpeedKmh, run.TopSpeedKmh, ValidationRun.TopSpeedTolerance, "máxima km/h");
            Assert.IsTrue(run.Passed);
        }

        [Test]
        public void E30FactoryCarMatchesRealCar()
        {
            CarData previous = CarSpecs.Current;
            CarSpecs.Current = CarData.E30M3;
            try { FactoryCarMatchesRealCar(); }
            finally { CarSpecs.Current = previous; }
        }

        [TestCase(false)]
        [TestCase(true)]
        public void ExtremeSetupStaysFiniteAndOnTheGround(bool max)
        {
            Build(1000f, 1000f);
            car.UseExternalControls = true;
            foreach (ParamDef d in CarSetup.Definitions) car.Setup.Set(d.Id, max ? d.Max : d.Min);

            float t = 0f, maxHeight = 0f, maxSpin = 0f, minUp = 1f;
            bool nan = false;
            void Drive(float seconds, float throttle, float brake, float steerAmplitude)
            {
                for (int i = 0; i < Mathf.RoundToInt(seconds / Dt); i++)
                {
                    // Volantazos de lado a lado cada 2 s mientras acelera o frena.
                    car.ExternalControls = new CarControls
                    {
                        Throttle = throttle, Brake = brake, Steer = steerAmplitude * Mathf.Sin(Mathf.PI * t)
                    };
                    car.Step(Dt);
                    UnityEngine.Physics.Simulate(Dt);
                    t += Dt;

                    Rigidbody rb = car.Body;
                    if (!IsFinite(rb.position) || !IsFinite(rb.linearVelocity) || !IsFinite(rb.angularVelocity)) { nan = true; return; }
                    foreach (WheelData w in car.Wheels)
                        if (float.IsNaN(w.Fz) || float.IsNaN(w.Fx) || float.IsNaN(w.Fy)) { nan = true; return; }
                    maxHeight = Mathf.Max(maxHeight, rb.position.y);
                    maxSpin = Mathf.Max(maxSpin, rb.angularVelocity.magnitude);
                    minUp = Mathf.Min(minUp, car.transform.up.y);
                }
            }

            Drive(2f, 0f, 0f, 0f);       // asentarse
            Drive(10f, 1f, 0f, 0.5f);    // a fondo con volantazos
            Drive(5f, 0f, 1f, 0.5f);     // frenada fuerte doblando
            Drive(3f, 0f, 0f, 0f);       // quieto

            Debug.Log($"[Extremo {(max ? "máx" : "mín")}] altura máx {maxHeight:F2} m | giro máx {maxSpin:F2} rad/s | " +
                      $"up.y mín {minUp:F2} | velocidad final {car.Speed:F2} m/s");
            Assert.IsFalse(nan, "NaN");
            Assert.Less(maxHeight, 0.5f, "el auto se levantó del piso");
            Assert.Less(maxSpin, 6f, "giro descontrolado");
            Assert.Greater(minUp, 0.5f, "el auto volcó");
            Assert.Less(car.Speed, 0.5f, "no quedó quieto");
        }

        private static bool IsFinite(Vector3 v) =>
            !float.IsNaN(v.x) && !float.IsNaN(v.y) && !float.IsNaN(v.z) &&
            !float.IsInfinity(v.x) && !float.IsInfinity(v.y) && !float.IsInfinity(v.z);
    }
}
