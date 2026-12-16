using System;
using UnityEngine;

namespace HotLaps.Vehicle
{
    /// <summary>
    /// Cámaras de R4: cockpit, capó, exterior suave y libre (Fase 7c), más casco, paragolpes, techo, rueda trasera
    /// y suspensión delantera (D13). C / Y cambian. Mantener B / LB mira hacia atrás, y cada cámara tiene su vista:
    /// en cabina y casco la cabeza gira sobre el hombro, los paragolpes, el techo y el capó miran desde la cola, y las
    /// cámaras exteriores pasan adelante del auto a mirarlo de frente.
    /// </summary>
    public sealed class CameraRig : MonoBehaviour
    {
        public enum Mode { Cockpit, Hood, Chase, Orbit, Helmet, Bumper, Roof, RearWheel, Suspension }

        /// <summary>Orden en que las recorre la tecla de cámara.</summary>
        public static readonly Mode[] Order =
        {
            Mode.Cockpit, Mode.Helmet, Mode.Hood, Mode.Bumper, Mode.Roof,
            Mode.Chase, Mode.RearWheel, Mode.Suspension, Mode.Orbit
        };

        public static Mode Next(Mode mode) => Order[(Array.IndexOf(Order, mode) + 1) % Order.Length];

        public CarController Target;
        public Mode Current = Mode.Chase;
        /// <summary>La cámara está dentro del habitáculo.</summary>
        public bool IsInside => Current == Mode.Cockpit || Current == Mode.Helmet;
        public Vector3 CockpitOffset = new Vector3(-0.40f, 1.00f, -0.42f);   // ojo del piloto (m), medido sobre el modelo de R8
        public Vector3 HoodOffset = new Vector3(0f, 1.00f, 0.70f);
        public float ChaseDistance = 5.5f;
        public float ChaseHeight = 1.8f;
        public float ChaseSmoothTime = 0.15f;
        public float OrbitMinDistance = 2.5f, OrbitMaxDistance = 15f;   // m
        public float OrbitZoomStep = 0.8f;                              // m por muesca de la rueda
        public float DefaultFov = 60f;   // capó, exterior y libre
        private Camera cam;
        private DriverHead head;
        private float defaultNear;

        /// <summary>Mirar atrás sin tocar el mando (tests y capturas).</summary>
        public bool ForceLookBack;

        public const float MountNear = 0.1f;          // m: las cámaras pegadas a la carrocería no la cortan
        private const float ShoulderTurn = 158f;      // grados de la cabeza al mirar atrás (por el lado de adentro)
        private const float TurnTime = 0.15f;         // s en girar la cabeza
        private static readonly Vector3 ShoulderShift = new Vector3(0.20f, 0.03f, 0f);   // m: el ojo se asoma entre butacas
        private float headTurn;

        // Puntos de montaje sobre cada modelo, en el espacio del auto (m), siempre por fuera de la carrocería
        private Vector3 bumper = new Vector3(0f, 0.42f, 2.10f);
        private Vector3 rearBumper = new Vector3(0f, 0.55f, -2.14f);
        private Vector3 roof = new Vector3(0f, 1.45f, -0.45f);
        private Vector3 deck = new Vector3(0f, 1.22f, -1.55f);   // sobre el baúl: la vista atrás del capó

        private Vector3 chaseVelocity;
        private bool wasLookingBack, wasChasing;
        private Mode lastMode;
        private float orbitYaw;          // grados, relativo al frente del auto (180 = de frente)
        private float orbitPitch = 15f;  // grados sobre la horizontal
        private float orbitDistance = 6f;

        // Ojo del piloto en el E30 (m), medido sobre su modelo: volante centrado, techo y parabrisas a la vista
        public static readonly Vector3 E30CockpitOffset = new Vector3(-0.37f, 1.07f, -0.29f);

        private void Start()
        {
            if (Physics.CarSpecs.Current.Id != "e30") return;
            CockpitOffset = E30CockpitOffset;
            HoodOffset = new Vector3(0f, 1.12f, 0.92f);   // el parabrisas del E30 llega más adelante
            bumper = new Vector3(0f, 0.45f, 2.23f);
            rearBumper = new Vector3(0f, 0.62f, -2.43f);
            roof = new Vector3(0f, 1.72f, -0.3f);   // por encima de la antena
            deck = new Vector3(0f, 1.38f, -1.75f);
        }

        private void LateUpdate()
        {
            if (Target == null) return;
            CarInput input = Target.Input;
            if (input != null && input.ConsumeCameraToggle())
                Current = Next(Current);
            bool lookBack = ForceLookBack || input != null && input.LookBack;
            (Vector2 orbit, float zoom) = input != null ? input.ConsumeOrbit() : (Vector2.zero, 0f);
            // Mirando atrás, las cámaras exteriores van adelante del auto
            bool mounted = Current == Mode.Hood || Current == Mode.Bumper || Current == Mode.Roof
                || !lookBack && (Current == Mode.RearWheel || Current == Mode.Suspension);
            bool front = Current == Mode.Chase || lookBack && (Current == Mode.Orbit || Current == Mode.RearWheel || Current == Mode.Suspension);
            bool chase = Current == Mode.Chase || front;

            if (cam == null) cam = GetComponent<Camera>();
            if (cam != null)
            {
                if (defaultNear <= 0f) defaultNear = cam.nearClipPlane;
                cam.fieldOfView = IsInside ? GameSettings.CockpitFov : DefaultFov;
                cam.nearClipPlane = IsInside ? Mathf.Min(0.05f, defaultNear)
                    : mounted ? Mathf.Min(MountNear, defaultNear) : defaultNear;
            }
            // La cabeza gira (no salta) hacia el hombro; con el juego en pausa también
            headTurn = IsInside && lastMode == Current ? Mathf.MoveTowards(headTurn, lookBack ? 1f : 0f, Time.unscaledDeltaTime / TurnTime)
                : lookBack ? 1f : 0f;
            float turned = Mathf.SmoothStep(0f, 1f, headTurn);
            Quaternion shoulder = Quaternion.Euler(0f, ShoulderTurn * turned, 0f);
            Quaternion behind = Quaternion.Euler(0f, 180f, 0f);
            Transform car = Target.transform;

            if (chase)
            {
                Vector3 flatForward = Vector3.ProjectOnPlane(car.forward, Vector3.up).normalized;
                float side = lookBack ? 1f : -1f;
                Vector3 desired = car.position + flatForward * (side * ChaseDistance) + Vector3.up * ChaseHeight;
                if (lookBack != wasLookingBack || !wasChasing) { transform.position = desired; chaseVelocity = Vector3.zero; }
                transform.position = Vector3.SmoothDamp(transform.position, desired, ref chaseVelocity, ChaseSmoothTime);
                transform.LookAt(car.position + Vector3.up * 0.8f);
            }
            else switch (Current)
            {
                case Mode.Cockpit:
                {
                    // Cabina: la cabeza cede con las G (cabeceo e inclinación), sin mirar al vértice
                    if (head == null) head = Target.GetComponent<DriverHead>();
                    (Vector3 sway, float pitch, float roll) = DriverHead.Sway(head != null ? head.Acceleration : Vector3.zero);
                    float amount = GameSettings.HeadMotion;
                    transform.SetPositionAndRotation(car.TransformPoint(Eye() + sway * amount + ShoulderShift * turned),
                        car.rotation * shoulder * Quaternion.Euler(6f + pitch * amount, 0f, roll * amount));
                    break;
                }
                case Mode.Hood:
                    if (lookBack) Mount(car, deck, behind * Quaternion.Euler(8f, 0f, 0f));
                    else Mount(car, HoodOffset, Quaternion.Euler(3f, 0f, 0f));
                    break;
                case Mode.Helmet:
                    if (head == null) head = Target.GetComponent<DriverHead>();
                    float motion = GameSettings.HeadMotion;
                    Vector3 offset = head != null ? head.Offset * motion : Vector3.zero;
                    Quaternion turn = head != null ? Quaternion.Slerp(Quaternion.identity, head.Rotation, motion) : Quaternion.identity;
                    transform.SetPositionAndRotation(car.TransformPoint(Eye() + offset + ShoulderShift * turned),
                        car.rotation * shoulder * turn * Quaternion.Euler(6f, 0f, 0f));
                    break;
                case Mode.Bumper:
                    if (lookBack) Mount(car, rearBumper, behind * Quaternion.Euler(1f, 0f, 0f));
                    else Mount(car, bumper, Quaternion.Euler(1f, 0f, 0f));
                    break;
                case Mode.Roof:
                    Mount(car, roof, (lookBack ? behind : Quaternion.identity) * Quaternion.Euler(7f, 0f, 0f));
                    break;
                case Mode.RearWheel:
                    Mount(car, new Vector3(-1.15f, 0.55f, -1.85f), Quaternion.Euler(4f, 6f, 0f));
                    break;
                case Mode.Suspension:
                    Mount(car, new Vector3(-1.85f, 0.38f, 1.95f), Quaternion.LookRotation(new Vector3(1.15f, -0.03f, -0.82f)));
                    break;
                case Mode.Orbit:
                    orbitYaw += orbit.x;
                    orbitPitch = Mathf.Clamp(orbitPitch - orbit.y, -5f, 80f);
                    orbitDistance = Mathf.Clamp(orbitDistance - zoom * OrbitZoomStep, OrbitMinDistance, OrbitMaxDistance);
                    // Gira alrededor del auto siguiendo su rumbo, no su rolido ni cabeceo
                    float carYaw = car.eulerAngles.y;
                    Vector3 pivot = car.position + Vector3.up * 0.6f;
                    Quaternion look = Quaternion.Euler(orbitPitch, carYaw + orbitYaw, 0f);
                    transform.SetPositionAndRotation(pivot - look * Vector3.forward * orbitDistance, look);
                    break;
            }
            if (Current != Mode.Orbit && Time.timeScale > 0f) ShakeOnCurbs();
            wasLookingBack = lookBack;
            wasChasing = chase;
            lastMode = Current;
        }

        private Vector3 Eye() => CockpitOffset + new Vector3(0f, GameSettings.SeatHeight, GameSettings.SeatForward);

        /// <summary>Amplitud de la vibración sobre los pianos (m): crece con la velocidad hasta 1 cm a 50 m/s.</summary>
        public static float CurbShake(float speed) => 0.010f * Mathf.Clamp01(Mathf.Abs(speed) / 50f);

        /// <summary>Solo de la cámara: la física no se entera.</summary>
        private void ShakeOnCurbs()
        {
            int onCurb = 0;
            foreach (WheelData w in Target.Wheels)
                if (w.Grounded && w.Surface == HotLaps.Track.SurfaceType.Curb) onCurb++;
            if (onCurb == 0) return;
            float amplitude = CurbShake(Target.Speed) * (0.5f + 0.25f * onCurb);
            float t = Time.time * 28f;   // Hz: los dientes del piano
            float up = Mathf.PerlinNoise(t, 0.3f) * 2f - 1f, side = Mathf.PerlinNoise(0.7f, t) * 2f - 1f;
            transform.position += Target.transform.up * (up * amplitude) + Target.transform.right * (side * amplitude * 0.4f);
        }

        /// <summary>Cámara fija a la carrocería: la siguen posición y rotación completas.</summary>
        private void Mount(Transform car, Vector3 local, Quaternion rotation)
            => transform.SetPositionAndRotation(car.TransformPoint(local), car.rotation * rotation);
    }
}
