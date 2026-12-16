using System;
using HotLaps.Vehicle;
using UnityEngine;
using UnityEngine.InputSystem;

namespace HotLaps.Track
{
    /// <summary>
    /// Boxes: el auto queda retenido en su pose de salida (freno y freno de mano a fondo, controles del
    /// jugador ignorados) y solo ahí se puede tocar el setup. "Salir a pista" lo suelta.
    /// En pista, Tab o Start lo devuelven a boxes y descartan la vuelta en curso.
    /// </summary>
    public sealed class Pits : MonoBehaviour
    {
        public CarController Car;
        public bool StartInPits = true;

        public bool InPits { get; private set; }
        public event Action Changed;

        private TrackSession session;

        private void Start()
        {
            if (Car == null) Car = FindFirstObjectByType<CarController>();
            session = FindFirstObjectByType<TrackSession>();
            if (StartInPits) Enter();
        }

        private void Update()
        {
            if (InPits) return;
            bool key = Keyboard.current != null && Keyboard.current.tabKey.wasPressedThisFrame;
            bool pad = !Vehicle.CarInput.PadBlocked && Gamepad.current != null && Gamepad.current.dpad.down.wasPressedThisFrame;
            if (key || pad) Enter();
        }

        /// <summary>Lleva el auto a boxes y lo retiene.</summary>
        public void Enter()
        {
            if (Car == null) return;
            if (session == null) session = FindFirstObjectByType<TrackSession>();
            Car.ResetToSpawn();
            if (session != null) session.AbortLap();
            Car.UseExternalControls = true;
            Car.ExternalControls = new CarControls { Brake = 1f, Handbrake = 1f };
            InPits = true;
            Changed?.Invoke();
        }

        /// <summary>Suelta el auto. Descarta lo que se tocó en el teclado mientras estaba retenido.</summary>
        public void Exit()
        {
            if (Car == null) return;
            if (Car.Input != null) Car.Input.Consume();
            Car.ExternalControls = default;
            Car.UseExternalControls = false;
            InPits = false;
            Changed?.Invoke();
        }
    }
}
