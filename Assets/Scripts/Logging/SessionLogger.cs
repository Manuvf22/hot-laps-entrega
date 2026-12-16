using System;
using HotLaps.Physics;
using HotLaps.Track;
using HotLaps.Vehicle;
using UnityEngine;

namespace HotLaps.Logging
{
    /// <summary>
    /// Conecta el auto y el cronometraje con SessionLog: muestrea la telemetría a 20 Hz con el reloj de la
    /// simulación, guarda la vuelta al cruzar meta y registra los cambios de setup cuando el panel los confirma.
    /// La carpeta de la sesión se crea con el primer uso.
    /// </summary>
    public sealed class SessionLogger : MonoBehaviour
    {
        public CarController Car;
        public TrackSession Session;
        /// <summary>Dónde se crean las carpetas de sesión; vacío = Application.persistentDataPath.</summary>
        public string RootFolder;

        public event Action<LapRecord> LapRecorded;

        private SessionLog log;
        private CarSetup committed;              // último setup registrado en cambios.csv
        private readonly TelemetryRecorder telemetry = new TelemetryRecorder();
        private float maxSpeed;                  // m/s en la vuelta en curso
        private Vector3 lastVelocity;
        private float lastSampleTime = float.NaN;

        /// <summary>La sesión si ya se creó (no la crea).</summary>
        public SessionLog Current => log;

        public SessionLog Log
        {
            get
            {
                if (log == null)
                {
                    string root = string.IsNullOrEmpty(RootFolder) ? Vehicle.UserData.Root : RootFolder;
                    log = new SessionLog(root, DateTime.Now, Session != null ? Session.TrackId : Track.TrackCatalog.OwnId);
                    committed ??= Car != null ? Car.Setup.Clone() : new CarSetup();
                    Debug.Log("Sesión registrada en " + log.Folder);
                }
                return log;
            }
        }

        private bool subscribed;

        private void OnEnable() => Subscribe();

        // Unity no garantiza que el Awake de TrackSession (que crea el cronómetro) corra antes de este OnEnable:
        // si todavía no había cronómetro, se engancha acá, cuando ya corrieron todos los Awake.
        private void Start() => Subscribe();

        private void Subscribe()
        {
            if (subscribed) return;
            if (Car == null) Car = FindFirstObjectByType<CarController>();
            if (Session == null) Session = FindFirstObjectByType<TrackSession>();
            if (Car != null && committed == null) committed = Car.Setup.Clone();
            if (Session == null || Session.Timer == null) return;
            Session.Stepped += OnStepped;
            Session.Timer.LapStarted += OnLapStarted;
            Session.Timer.LapCompleted += OnLapCompleted;
            subscribed = true;
        }

        private void OnDisable()
        {
            if (!subscribed) return;
            subscribed = false;
            Session.Stepped -= OnStepped;
            Session.Timer.LapStarted -= OnLapStarted;
            Session.Timer.LapCompleted -= OnLapCompleted;
        }

        /// <summary>
        /// El panel llama acá al soltar un slider, cambiar una opción, aplicar un preset o cargar un archivo:
        /// una línea por parámetro que cambió desde la última confirmación.
        /// </summary>
        public void CommitSetupChanges()
        {
            if (Car == null) return;
            committed ??= new CarSetup();
            if (SessionLog.SameValues(committed, Car.Setup)) return;
            LapTimer timer = Session != null ? Session.Timer : null;
            int lap = timer == null ? 1 : timer.Running ? timer.LapNumber : timer.LapNumber + 1;
            Log.LogChanges(committed, Car.Setup, lap, DateTime.Now);
            committed = Car.Setup.Clone();
        }

        private void OnLapStarted(int number, float time)
        {
            telemetry.Begin();
            maxSpeed = 0f;
        }

        private void OnStepped()
        {
            if (Car == null || Car.Body == null || !Session.Timer.Running) return;
            maxSpeed = Mathf.Max(maxSpeed, Car.Speed);

            float now = Session.Time;
            float lapTime = Session.Timer.CurrentLapTime(now);
            if (!telemetry.Due(lapTime)) return;

            // g = Δv/Δt entre una muestra y la anterior (≈ 50 ms), proyectada en el marco del auto, en g
            Vector3 v = Car.Body.linearVelocity;
            float gLat = 0f, gLong = 0f;
            float dt = now - lastSampleTime;
            if (dt > 1e-4f && dt < 0.5f)
            {
                Vector3 a = (v - lastVelocity) / dt;
                gLat = Vector3.Dot(a, Car.transform.right) / CarSpecs.Gravity;
                gLong = Vector3.Dot(a, Car.transform.forward) / CarSpecs.Gravity;
            }
            lastVelocity = v;
            lastSampleTime = now;

            CarControls c = Car.LastControls;
            telemetry.Add(new TelemetrySample
            {
                Time = lapTime,
                Distance = Session.Timer.LapDistance,
                Speed = Car.Speed,
                Rpm = Car.Powertrain.EngineRpm,
                Gear = Car.Powertrain.Gear,
                Throttle = c.Throttle,
                Brake = c.Brake,
                Steer = c.Steer,
                GLat = gLat,
                GLong = gLong
            });
        }

        private void OnLapCompleted(LapResult lap)
        {
            if (Car == null) return;
            CommitSetupChanges();
            LapRecord record = Log.AddLap(lap, maxSpeed, Car.Setup, telemetry, Session.Path.Length);
            LapRecorded?.Invoke(record);
        }
    }
}
