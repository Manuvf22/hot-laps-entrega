using HotLaps.Physics;
using HotLaps.Vehicle;
using UnityEngine;
using UnityEngine.InputSystem;

namespace HotLaps.Track
{
    /// <summary>F9 prende y apaga el piloto automático: sigue la trazada recomendada si la hay; si no, la central a 60 km/h.</summary>
    [DefaultExecutionOrder(-100)]   // antes que el auto, así el paso físico usa los controles de este cuadro
    public sealed class AutopilotDriver : MonoBehaviour
    {
        public CarController Car;
        public TrackSession Session;
        public float MaxSpeed = Autopilot.DefaultMaxSpeed;   // m/s

        public bool Active { get; private set; }
        /// <summary>Seguir la trazada recomendada (Fase 9h) en vez de la central a velocidad limitada.</summary>
        public bool FollowLine = false;   // Fase 9h: el seguidor de trazada todavía se sale en curvas lentas; queda apagado
        /// <summary>Fracción del perfil de velocidad que se usa: deja margen porque el perfil supone el agarre al límite.</summary>
        public float LineSpeedFactor = 0.75f;
        private RacingLineView line;

        private void Start()
        {
            if (Car == null) Car = FindFirstObjectByType<CarController>();
            if (Session == null) Session = FindFirstObjectByType<TrackSession>();
            line = FindFirstObjectByType<RacingLineView>();
        }

        private void Update()
        {
            Keyboard kb = Keyboard.current;
            if (kb != null && kb.f9Key.wasPressedThisFrame) SetActive(!Active);
        }

        public void SetActive(bool on)
        {
            if (Car == null || Session == null) return;
            Active = on;
            Car.UseExternalControls = on;
            if (!on) Car.ExternalControls = default;
            Debug.Log(on ? "Piloto automático de depuración: prendido (F9 para apagar)" : "Piloto automático: apagado");
        }

        private void FixedUpdate()
        {
            if (!Active || Car == null || Session == null || Session.Path == null) return;
            // Con trazada calculada, el piloto la sigue a su perfil de velocidad; si no, el de depuración por la central.
            if (FollowLine && line != null && line.Line != null)
                Car.ExternalControls = Autopilot.DriveLine(Session.Path, Session.Distance, Car.transform, Car.Speed,
                    line.Line, s => line.OffsetAt(Session.Path, s), LineSpeedFactor);
            else
                Car.ExternalControls = Autopilot.Drive(Session.Path, Session.Distance, Car.transform, Car.Speed, MaxSpeed);
        }
    }
}
