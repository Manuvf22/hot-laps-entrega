using HotLaps.Physics;
using HotLaps.Track;
using UnityEngine;
using UnityEngine.InputSystem;

namespace HotLaps.Vehicle
{
    /// <summary>Lo mismo para cualquier dispositivo (R9.1). El controlador nunca sabe de dónde viene.</summary>
    public struct CarControls
    {
        public float Steer;       // −1..1 (positivo = derecha)
        public float Throttle;    // 0..1
        public float Brake;       // 0..1
        public float Clutch;      // 0..1
        public float Handbrake;   // 0..1
        public bool ShiftUp;
        public bool ShiftDown;
        public bool ToggleAutomatic;
        public bool ResetCar;
        public bool RestartLap;
        public bool ToggleDebug;
    }

    /// <summary>Lee teclado y joystick (R4). Suaviza y limita el giro por velocidad solo con teclado.</summary>
    public sealed class CarInput : MonoBehaviour
    {
        // Teclado: velocidades de las rampas (1/s)
        public float SteerRate = 2.5f;
        public float SteerReturnRate = 4f;
        public float PedalRate = 4f;
        public float PedalReleaseRate = 6f;
        // Límite de giro con teclado: fracción = 1 / (1 + v / v_ref)
        public float SteerLimitSpeed = 12f;   // m/s
        public float StickDeadZone = 0.08f;   // fracción del recorrido del stick

        /// <summary>Velocidad del auto (m/s), la escribe el controlador.</summary>
        public float Speed { get; set; }
        public float MouseOrbitSensitivity = 0.15f;  // grados por píxel
        public float StickOrbitRate = 120f;          // grados/s con el stick derecho a fondo

        /// <summary>Último cuadro en que un menú usó el mando: mientras tanto sus botones no le llegan al auto.</summary>
        public static int PadBlockedFrame = -10;
        public static bool PadBlocked => Time.frameCount - PadBlockedFrame <= 1;

        /// <summary>Mirar atrás mientras se mantiene B / LB.</summary>
        public bool LookBack { get; private set; }

        private float keyboardSteer, keyboardThrottle, keyboardBrake;
        private bool shiftUp, shiftDown, toggleAutomatic, resetCar, restartLap, cycleCamera, toggleDebug, toggleHeadlights;
        private Vector2 orbitDelta;   // grados (x = giro, y = altura)
        private float zoomDelta;      // muescas de la rueda

        private void Update()
        {
            float dt = Time.deltaTime;
            Keyboard kb = Keyboard.current;
            Gamepad gp = Gamepad.current;

            float steerTarget = 0f, throttleTarget = 0f, brakeTarget = 0f;
            if (kb != null)
            {
                steerTarget = (kb.dKey.isPressed ? 1f : 0f) - (kb.aKey.isPressed ? 1f : 0f);
                throttleTarget = kb.wKey.isPressed ? 1f : 0f;
                brakeTarget = kb.sKey.isPressed ? 1f : 0f;

                shiftUp |= kb.eKey.wasPressedThisFrame;
                shiftDown |= kb.qKey.wasPressedThisFrame;
                toggleAutomatic |= kb.tKey.wasPressedThisFrame;
                cycleCamera |= kb.cKey.wasPressedThisFrame;
                resetCar |= kb.rKey.wasPressedThisFrame;
                restartLap |= kb.backspaceKey.wasPressedThisFrame;
                toggleDebug |= kb.f3Key.wasPressedThisFrame;
                toggleHeadlights |= kb.lKey.wasPressedThisFrame;
            }

            Mouse mouse = Mouse.current;
            if (mouse != null)
            {
                orbitDelta += mouse.delta.ReadValue() * MouseOrbitSensitivity;
                zoomDelta += mouse.scroll.ReadValue().y / 120f;
            }

            bool returning = Mathf.Abs(steerTarget) < Mathf.Abs(keyboardSteer) || steerTarget * keyboardSteer < 0f;
            float sensitivity = GameSettings.SteerSensitivity;   // opción del jugador (Fase 9d)
            keyboardSteer = Mathf.MoveTowards(keyboardSteer, steerTarget, (returning ? SteerReturnRate : SteerRate) * sensitivity * dt);
            keyboardThrottle = Mathf.MoveTowards(keyboardThrottle, throttleTarget,
                (throttleTarget > keyboardThrottle ? PedalRate : PedalReleaseRate) * dt);
            keyboardBrake = Mathf.MoveTowards(keyboardBrake, brakeTarget,
                (brakeTarget > keyboardBrake ? PedalRate : PedalReleaseRate) * dt);

            if (gp != null && !PadBlocked)
            {
                shiftUp |= gp.buttonEast.wasPressedThisFrame;
                shiftDown |= gp.buttonWest.wasPressedThisFrame;
                cycleCamera |= gp.buttonNorth.wasPressedThisFrame;
                resetCar |= gp.selectButton.wasPressedThisFrame;
                restartLap |= gp.dpad.up.wasPressedThisFrame;
                orbitDelta += gp.rightStick.ReadValue() * StickOrbitRate * dt;
            }

            LookBack = (kb != null && kb.bKey.isPressed) || (gp != null && !PadBlocked && gp.leftShoulder.isPressed);
            Rumble(gp);
        }

        private CarController car;
        private Gamepad rumbling;   // el mando que quedó vibrando

        /// <summary>Vibra según las ruedas; en menús, en pausa o en la repetición queda quieto.</summary>
        private void Rumble(Gamepad gp)
        {
            if (car == null) car = GetComponent<CarController>();
            float low = 0f, high = 0f;
            if (gp != null && car != null && car.Body != null && !car.Body.isKinematic && !PadBlocked && Time.timeScale > 0f
                && GameSettings.PadRumble)
                foreach (WheelData w in car.Wheels)
                {
                    if (w == null || !w.Grounded) continue;
                    PadRumble.AddWheel(ref low, ref high, w.Surface == SurfaceType.Curb,
                        w.Surface == SurfaceType.Grass || w.Surface == SurfaceType.Dirt,
                        Mathf.Sqrt(w.Vx * w.Vx + w.Vy * w.Vy),
                        TireModel.Default.CombinedSlip(w.Tire.SlipRatio, w.Tire.TanSlipAngle));
                }
            if (low <= 0f && high <= 0f) { StopRumble(); return; }
            rumbling = gp;
            gp.SetMotorSpeeds(low, high);
        }

        private void StopRumble()
        {
            if (rumbling != null && rumbling.added) rumbling.SetMotorSpeeds(0f, 0f);
            rumbling = null;
        }

        private void OnDisable() => StopRumble();

        /// <summary>Devuelve los controles actuales y limpia los botones ya leídos.</summary>
        public CarControls Consume()
        {
            Keyboard kb = Keyboard.current;
            Gamepad gp = Gamepad.current;

            // Teclado: límite de giro por velocidad.
            float limit = 1f / (1f + Mathf.Abs(Speed) / SteerLimitSpeed);
            var c = new CarControls
            {
                Steer = keyboardSteer * limit,
                Throttle = keyboardThrottle,
                Brake = keyboardBrake,
                Handbrake = kb != null && kb.spaceKey.isPressed ? 1f : 0f
            };

            if (gp != null)
            {
                // Joystick: directo, sin suavizado.
                // Zona muerta del stick: un stick que no vuelve justo al centro no debe doblar solo.
                float raw = gp.leftStick.x.ReadValue();
                float steer = Mathf.Abs(raw) <= StickDeadZone
                    ? 0f
                    : Mathf.Sign(raw) * (Mathf.Abs(raw) - StickDeadZone) / (1f - StickDeadZone);
                if (Mathf.Abs(steer) > Mathf.Abs(c.Steer)) c.Steer = steer;
                c.Throttle = Mathf.Max(c.Throttle, gp.rightTrigger.ReadValue());
                c.Brake = Mathf.Max(c.Brake, gp.leftTrigger.ReadValue());
                c.Handbrake = Mathf.Max(c.Handbrake, !PadBlocked && gp.buttonSouth.isPressed ? 1f : 0f);
            }

            c.ShiftUp = shiftUp;
            c.ShiftDown = shiftDown;
            c.ToggleAutomatic = toggleAutomatic;
            c.ResetCar = resetCar;
            c.RestartLap = restartLap;
            c.ToggleDebug = toggleDebug;
            shiftUp = shiftDown = toggleAutomatic = resetCar = restartLap = toggleDebug = false;
            return c;
        }

        /// <summary>La cámara lee su botón aparte (se consume en Update, no en FixedUpdate).</summary>
        public bool ConsumeCameraToggle()
        {
            bool v = cycleCamera;
            cycleCamera = false;
            return v;
        }

        public bool ConsumeHeadlightToggle()
        {
            bool v = toggleHeadlights;
            toggleHeadlights = false;
            return v;
        }

        /// <summary>Giro acumulado para la cámara libre (grados) y muescas de la rueda.</summary>
        public (Vector2 orbit, float zoom) ConsumeOrbit()
        {
            var result = (orbitDelta, zoomDelta);
            orbitDelta = Vector2.zero;
            zoomDelta = 0f;
            return result;
        }
    }
}
