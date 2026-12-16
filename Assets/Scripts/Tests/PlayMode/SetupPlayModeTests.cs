using System.Collections.Generic;
using HotLaps.Physics;
using HotLaps.Vehicle;
using NUnit.Framework;
using UnityEngine;

namespace HotLaps.Tests
{
    /// <summary>
    /// Cada parámetro de R2, en su mínimo y en su máximo, tiene que cambiar lo que hace el auto.
    /// Misma maniobra para todos; se compara la trayectoria completa y las cargas de las ruedas.
    /// </summary>
    public class SetupPlayModeTests
    {
        private const float Dt = 0.005f;
        private const float Duration = 9f;   // s

        private struct Sample
        {
            public Vector3 Position;
            public float Yaw, Roll, Speed;
            public float Fz0, Fz1, Fz2, Fz3;
        }

        [SetUp]
        public void SetUp() => UnityEngine.Physics.simulationMode = SimulationMode.Script;

        [TearDown]
        public void TearDown() => UnityEngine.Physics.simulationMode = SimulationMode.FixedUpdate;

        /// <summary>
        /// Maniobra: arranque a fondo doblando (patina la rueda interior: TC y diferencial), recta a fondo
        /// (potencia, relación, arrastre), volantazo a velocidad (resortes, amortiguadores, barras, agarre,
        /// reparto de pesos), y frenada a fondo derecho (fuerza, reparto y ABS).
        /// </summary>
        private static CarControls Maneuver(float t)
        {
            if (t < 2f) return new CarControls { Throttle = 1f, Steer = 0.7f };
            if (t < 5f) return new CarControls { Throttle = 1f };
            if (t < 6.5f) return new CarControls { Throttle = 0.6f, Steer = t < 5.5f ? 0.6f : -0.6f };
            return new CarControls { Brake = 1f };
        }

        private static List<Sample> Run(CarSetup setup)
        {
            GameObject ground = GameObject.CreatePrimitive(PrimitiveType.Plane);
            ground.transform.localScale = new Vector3(200f, 1f, 200f);
            CarController car = CarController.CreatePrimitiveCar(Vector3.zero, Quaternion.identity);
            car.UseExternalControls = true;
            car.DrawGizmos = false;
            car.Setup = setup;
            UnityEngine.Physics.SyncTransforms();

            var trace = new List<Sample>();
            try
            {
                int steps = Mathf.RoundToInt(Duration / Dt);
                for (int i = 0; i < steps; i++)
                {
                    car.ExternalControls = Maneuver(i * Dt);
                    car.Step(Dt);
                    UnityEngine.Physics.Simulate(Dt);
                    if (i % 20 != 0) continue;
                    Vector3 e = car.transform.eulerAngles;
                    WheelData[] w = car.Wheels;
                    trace.Add(new Sample
                    {
                        Position = car.transform.position, Yaw = e.y, Roll = Mathf.DeltaAngle(0f, e.z), Speed = car.Speed,
                        Fz0 = w[0].Fz, Fz1 = w[1].Fz, Fz2 = w[2].Fz, Fz3 = w[3].Fz
                    });
                }
            }
            finally
            {
                Object.DestroyImmediate(car.gameObject);
                Object.DestroyImmediate(ground);
            }
            return trace;
        }

        /// <summary>Mayor diferencia entre dos trazas: posición (m), ángulos (°), velocidad (m/s) y cargas (N / 100).</summary>
        private static float Difference(List<Sample> a, List<Sample> b)
        {
            float max = 0f;
            for (int i = 0; i < Mathf.Min(a.Count, b.Count); i++)
            {
                Sample x = a[i], y = b[i];
                max = Mathf.Max(max, (x.Position - y.Position).magnitude);
                max = Mathf.Max(max, Mathf.Abs(Mathf.DeltaAngle(x.Yaw, y.Yaw)));
                max = Mathf.Max(max, Mathf.Abs(x.Roll - y.Roll));
                max = Mathf.Max(max, Mathf.Abs(x.Speed - y.Speed));
                max = Mathf.Max(max, Mathf.Abs(x.Fz0 - y.Fz0) / 100f, Mathf.Abs(x.Fz1 - y.Fz1) / 100f);
                max = Mathf.Max(max, Mathf.Abs(x.Fz2 - y.Fz2) / 100f, Mathf.Abs(x.Fz3 - y.Fz3) / 100f);
            }
            return max;
        }

        /// <summary>
        /// Setup base de cada prueba: de fábrica, salvo el parámetro del que depende el probado.
        /// El bloqueo solo actúa con autoblocante, y el tipo de diferencial solo se nota con bloqueo mayor que cero.
        /// </summary>
        private static CarSetup Base(ParamId id)
        {
            var s = new CarSetup();
            if (id == ParamId.DifferentialLock) s.Set(ParamId.DifferentialType, 1f);
            if (id == ParamId.DifferentialType) s.Set(ParamId.DifferentialLock, 100f);
            return s;
        }

        [Test]
        public void SimulationIsDeterministic()
        {
            Assert.AreEqual(0f, Difference(Run(new CarSetup()), Run(new CarSetup())),
                "la misma configuración tiene que dar la misma traza para que la comparación valga");
        }

        [Test]
        public void EveryParameterMinAndMaxChangeTheSimulation()
        {
            var failures = new List<string>();
            var report = new System.Text.StringBuilder("[Setup] diferencia mín-máx: ");
            foreach (ParamDef d in CarSetup.Definitions)
            {
                CarSetup min = Base(d.Id), max = Base(d.Id);
                min.Set(d.Id, d.Min);
                max.Set(d.Id, d.Max);
                Assert.AreEqual(d.Min, min.Get(d.Id), d.Key);
                Assert.AreEqual(d.Max, max.Get(d.Id), d.Key);

                float diff = Difference(Run(min), Run(max));
                report.Append($"{d.Key} {diff:F3} | ");
                if (diff < 0.05f) failures.Add($"{d.Key} ({diff:F4})");
            }
            Debug.Log(report.ToString());
            Assert.IsEmpty(failures, "sin efecto: " + string.Join(", ", failures));
        }
    }
}
