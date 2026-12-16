using HotLaps.Physics;
using UnityEngine;

namespace HotLaps.Vehicle
{
    /// <summary>
    /// Prueba automática con el auto real del juego (setup de fábrica, caja automática):
    /// acelerador a fondo en una recta larga, mide 0–100 km/h y velocidad máxima (Fase 6).
    /// Corre después del auto en cada FixedUpdate, así lee la velocidad ya integrada.
    /// </summary>
    [DefaultExecutionOrder(100)]
    public sealed class ValidationRun : MonoBehaviour
    {
        // Datos del auto real elegido (CarData); la tolerancia es la misma para los dos.
        public static float RealZeroTo100 => CarSpecs.Current.RealZeroTo100;      // s
        public static float RealTopSpeedKmh => CarSpecs.Current.RealTopSpeedKmh;  // km/h
        public const float ZeroTo100Tolerance = 0.4f;
        public const float TopSpeedTolerance = 5f;

        public enum Phase { Idle, Settling, Running, Done }

        public CarController Car;
        /// <summary>Recta que se repite (solo en la escena; los tests usan un piso largo).</summary>
        public RunwayLoop Loop;
        public float SettleTime = 1f;      // s quieto antes de acelerar (la suspensión se asienta)
        public float RunDuration = 120f;   // s a fondo: la velocidad máxima se acerca de forma asintótica
        public float TimeScale = 4f;       // la prueba corre 4 veces más rápido (dt de física igual: 5 ms)

        public Phase State { get; private set; } = Phase.Idle;
        public float Elapsed { get; private set; }          // s desde que se pisó el acelerador
        public float ZeroTo100 { get; private set; } = float.NaN;   // s
        public float TopSpeed { get; private set; }          // m/s
        public bool HasNaN { get; private set; }

        public float TopSpeedKmh => TopSpeed * 3.6f;
        public bool Passed => !HasNaN
            && Mathf.Abs(ZeroTo100 - RealZeroTo100) <= ZeroTo100Tolerance
            && Mathf.Abs(TopSpeedKmh - RealTopSpeedKmh) <= TopSpeedTolerance;

        private float timer;
        private float previousSpeed;
        private bool stopping;   // terminada o cancelada la prueba, el auto frena solo

        private void Awake()
        {
            if (Car == null) Car = FindFirstObjectByType<CarController>();
        }

        private void FixedUpdate()
        {
            if (UnityEngine.Physics.simulationMode == SimulationMode.FixedUpdate) Tick(Time.fixedDeltaTime);
        }

        private void OnDisable()
        {
            if (State == Phase.Settling || State == Phase.Running) Time.timeScale = 1f;
        }

        /// <summary>Vuelve el auto al inicio con el setup de fábrica y arranca la prueba.</summary>
        public void Begin(bool accelerated = true)
        {
            Car.Setup = new CarSetup();
            Car.ResetToSpawn();
            if (Loop != null) Loop.Clear();
            stopping = false;
            Car.Powertrain.Automatic = true;
            Car.UseExternalControls = true;
            // Freno de mano y no pedal: S sostenido con el auto quieto mete la marcha atrás (R4).
            Car.ExternalControls = new CarControls { Handbrake = 1f };

            ZeroTo100 = float.NaN;
            TopSpeed = 0f;
            HasNaN = false;
            Elapsed = timer = previousSpeed = 0f;
            State = Phase.Settling;
            if (accelerated) Time.timeScale = TimeScale;
        }

        /// <summary>Corta la prueba: vuelve a estar sin correr y sin resultados.</summary>
        public void Cancel()
        {
            Finish();
            State = Phase.Idle;
            ZeroTo100 = float.NaN;
            TopSpeed = Elapsed = 0f;
            HasNaN = false;
        }

        /// <summary>Un paso de la prueba. Los tests lo llaman a mano después de car.Step y Physics.Simulate.</summary>
        public void Tick(float dt)
        {
            // Frena hasta casi parar y ahí devuelve los controles (soltar antes dejaría el auto solo a fondo de inercia;
            // seguir apretando el freno ya quieto metería la marcha atrás).
            if (stopping)
            {
                if (Car.ForwardSpeed > 1f) return;
                stopping = false;
                Car.ExternalControls = default;
                Car.UseExternalControls = false;
            }
            if (State == Phase.Settling)
            {
                timer += dt;
                if (timer >= SettleTime)
                {
                    Car.ExternalControls = new CarControls { Throttle = 1f };
                    State = Phase.Running;
                }
                return;
            }
            if (State != Phase.Running) return;

            float v = Car.ForwardSpeed;
            if (float.IsNaN(v) || float.IsNaN(Car.Body.position.y)) { HasNaN = true; Finish(); return; }

            Elapsed += dt;
            const float target = 100f / 3.6f;   // m/s
            if (float.IsNaN(ZeroTo100) && v >= target)
            {
                // Instante exacto del cruce: interpolación lineal dentro del último paso.
                float f = (target - previousSpeed) / Mathf.Max(v - previousSpeed, 1e-6f);
                ZeroTo100 = Elapsed - dt + f * dt;
            }
            TopSpeed = Mathf.Max(TopSpeed, v);
            previousSpeed = v;

            if (Elapsed >= RunDuration) Finish();
        }

        private void Finish()
        {
            if (State == Phase.Settling || State == Phase.Running) State = Phase.Done;
            stopping = true;
            Car.ExternalControls = new CarControls { Brake = 1f };
            Time.timeScale = 1f;
        }

        /// <summary>Error relativo en %, (simulado − real) / real · 100.</summary>
        public static float ErrorPercent(float simulated, float real) => (simulated - real) / real * 100f;
    }
}
