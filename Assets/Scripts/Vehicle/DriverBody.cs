using HotLaps.Physics;
using HotLaps.Track;
using UnityEngine;

namespace HotLaps.Vehicle
{
    /// <summary>
    /// El piloto sentado en el auto (bloque F): posa el modelo elegido con IK de dos huesos. Las manos siguen el
    /// volante y la derecha va a la palanca al cambiar; los pies van a los pedales; el torso y la cabeza ceden con
    /// las G y la cabeza mira al vértice. No tiene colliders ni efecto en la física.
    /// </summary>
    [DefaultExecutionOrder(20)]   // después de la cabeza, la palanca y los pedales
    public sealed class DriverBody : MonoBehaviour
    {
        private const float MaxClavicle = 22f;        // grados que el hombro se adelanta para llegar
        private const float PalmOut = 0.028f;         // m del centro del aro a los nudillos: la mano va por fuera
        private const float ShiftHold = 0.45f;        // s que la mano queda en la palanca
        private const float ShiftMove = 0.15f;        // s en ir o volver

        public CarController Car;

        private PilotModel pilot;
        private CarInterior interior;
        private DriverHead head;
        private CameraRig rig;

        // Medidas de cada butaca (espacio del auto, m): cadera, base del cuello y aro del volante
        private Vector3 hipRest, neckRest, wheelCenter;
        private float wheelRadius, wheelTilt;
        private readonly WheelHands wheelHands = new WheelHands();
        private int lastGear;
        private float shiftTimer, shiftBlend;

        // Sobre qué auto se posa: el propio, o la copia que mueve la repetición
        private Transform frame;

        /// <summary>Raíz del modelo del piloto (null si no se pudo crear).</summary>
        public Transform PilotRoot => pilot?.Root;
        /// <summary>Giro del volante (grados) mientras está en la copia de la repetición.</summary>
        public float ReplayDegrees { get; set; }
        /// <summary>La cámara de la repetición mira desde los ojos: se sacan cabeza y torso como en la cabina.</summary>
        public bool ReplayInside { get; set; }
        private bool Away => frame != null && frame != transform;

        /// <summary>Pasa el piloto a la copia del auto; <see cref="Return"/> lo devuelve.</summary>
        public void MoveTo(Transform copy)
        {
            if (pilot == null) return;
            frame = copy;
            ReplayDegrees = 0f;
            ReplayInside = false;
            pilot.Root.SetParent(copy, false);
            wheelHands.Reset(0f);
            ShowFull();
        }

        public void Return()
        {
            if (pilot == null || !Away) return;
            frame = transform;
            ReplayInside = false;
            pilot.Root.SetParent(transform, false);
        }

        /// <summary>Con cabeza, casco y torso, posado ya (para copiarlo desde la cámara de cabina).</summary>
        public void ShowFull()
        {
            if (pilot == null) return;
            pilot.SetInside(false);
            Pose();
        }

        /// <summary>Distancia (m) que le faltó a la mano más lejana para llegar a su punto en el último cuadro.</summary>
        public float HandMiss { get; private set; }

        /// <summary>
        /// IK de dos huesos (hombro-codo-muñeca o cadera-rodilla-tobillo). Devuelve la articulación del medio y
        /// recorta <paramref name="target"/> si queda fuera de alcance. Ley del coseno: x = (a² − b² + d²) / 2d.
        /// </summary>
        public static Vector3 SolveJoint(Vector3 root, ref Vector3 target, float a, float b, Vector3 pole)
        {
            Vector3 to = target - root;
            float d = Mathf.Clamp(to.magnitude, Mathf.Abs(a - b) + 0.001f, a + b - 0.001f);
            Vector3 dir = to.sqrMagnitude > 1e-8f ? to.normalized : Vector3.forward;
            target = root + dir * d;
            float x = (a * a - b * b + d * d) / (2f * d);
            float h = Mathf.Sqrt(Mathf.Max(0f, a * a - x * x));
            Vector3 side = Vector3.ProjectOnPlane(pole, dir).normalized;
            return root + dir * x + side * h;
        }

        private void Start()
        {
            frame = transform;
            if (Car == null) Car = GetComponent<CarController>();
            interior = GetComponent<CarInterior>();
            head = GetComponent<DriverHead>();

            bool e30 = CarSpecs.Current.Id == "e30";
            hipRest = e30 ? new Vector3(-0.37f, 0.42f, -0.12f) : new Vector3(-0.40f, 0.36f, -0.33f);
            neckRest = e30 ? new Vector3(-0.37f, 0.89f, -0.27f) : new Vector3(-0.40f, 0.83f, -0.45f);
            // Centro, radio e inclinación del aro medidos sobre cada modelo
            wheelCenter = e30 ? new Vector3(-0.335f, 0.805f, 0.303f) : new Vector3(-0.399f, 0.690f, 0.083f);
            wheelRadius = e30 ? 0.176f : 0.150f;
            wheelTilt = e30 ? 26f : 12f;
            lastGear = Car != null ? Car.Powertrain.Gear : 0;

            pilot = PilotModel.Create(transform);
            if (pilot == null) { enabled = false; return; }
            pilot.CurlFingers();
            Pose();
        }

        private void LateUpdate()
        {
            if (pilot == null) return;
            if (rig == null && Camera.main != null) rig = Camera.main.GetComponent<CameraRig>();
            // Cabeza, casco y torso se sacan solo cuando se mira desde los ojos: cabina o casco del auto en vivo
            bool inside = Away ? ReplayInside
                : rig != null && rig.enabled && rig.IsInside && !LapReplay.Active && !HotLaps.UI.PhotoMode.Active;
            pilot.SetInside(inside);
            Pose();
        }

        private void OnDestroy() => pilot?.Destroy();

        /// <summary>Todo en el espacio del auto (la raíz del modelo está en el origen del auto o de su copia).</summary>
        private void Pose()
        {
            Vector3 headScale = pilot["Head"].localScale;
            pilot.ResetPose();
            pilot["Head"].localScale = headScale;
            Vector3 offset = head != null && !Away ? head.Offset : Vector3.zero;
            Quaternion look = head != null && !Away ? head.Rotation : Quaternion.identity;

            // Cadera en la butaca; la columna apunta a la base del cuello, que acompaña más de la mitad del corrimiento
            pilot["Hips"].position = frame.TransformPoint(hipRest);
            Vector3 neck = neckRest + offset * 0.6f;
            pilot.Aim("Spine", "Neck", neck - ToCar(pilot["Spine"].position), Vector3.forward, Vector3.forward);
            pilot.Orient("Neck", Quaternion.Slerp(Quaternion.identity, look, 0.4f));
            pilot.Orient("Head", look);

            UpdateShift();
            float degrees = Car != null && Car.WheelSettings != null
                ? Car.SteerAngle * Mathf.Rad2Deg * SteeringFeel.SteeringRatio(Car.WheelSettings.totalDegrees) : 0f;
            if (Away) degrees = ReplayDegrees;
            wheelHands.Update(degrees, Time.deltaTime);

            var up = new Vector3(0f, Mathf.Cos(wheelTilt * Mathf.Deg2Rad), Mathf.Sin(wheelTilt * Mathf.Deg2Rad));
            var into = new Vector3(0f, -up.z, up.y);   // eje de la columna, hacia el tablero

            HandMiss = 0f;
            for (int i = 0; i < 2; i++)
            {
                string side = i == 0 ? "Left" : "Right";
                float sign = i == 0 ? -1f : 1f;

                // Las nueve y cuarto: la palma abraza el aro desde afuera, los nudillos hacia el tablero y los dedos
                // cerrando por detrás. Al cambiar de agarre la mano se separa hacia afuera y hacia el piloto.
                float a = wheelHands.Angle(i) * Mathf.Deg2Rad;
                float lift = wheelHands.Lift(i);
                Vector3 radial = Vector3.right * Mathf.Sin(a) + up * Mathf.Cos(a);
                Vector3 tangent = Vector3.right * Mathf.Cos(a) - up * Mathf.Sin(a);
                if (tangent.y < 0f) tangent = -tangent;   // la mano sube un poco desde la muñeca, no baja
                Vector3 knuckle = wheelCenter + radial * (wheelRadius + PalmOut + 0.03f * lift) - into * (0.07f * lift);
                Vector3 along = (into * 0.8f + tangent * 0.45f).normalized;
                Vector3 palm = -radial;
                if (i == 1 && !Away && shiftBlend > 0f && interior != null && interior.LeverKnob != null)
                {
                    float w = Mathf.SmoothStep(0f, 1f, shiftBlend);
                    Vector3 knob = transform.InverseTransformPoint(interior.LeverKnob.position);
                    knuckle = Vector3.Lerp(knuckle, knob + new Vector3(0f, 0.035f, 0.02f), w);
                    along = Vector3.Slerp(along, new Vector3(0f, -0.35f, 1f).normalized, w);
                    palm = Vector3.Slerp(palm, Vector3.down, w);
                }
                Arm(side, sign, knuckle, along, palm);
                Leg(side, sign, i);
            }
        }

        private void Arm(string side, float sign, Vector3 knuckle, Vector3 along, Vector3 palm)
        {
            float upper = pilot.Length(side + "Arm", side + "ForeArm"), lower = pilot.Length(side + "ForeArm", side + "Hand");
            float hand = pilot.Length(side + "Hand", side + "HandMiddle1");

            // La muñeca queda a un largo de mano de los nudillos. Si no llega, el hombro (clavícula) se adelanta
            Vector3 shoulder = ToCar(pilot[side + "Arm"].position);
            Vector3 wrist = knuckle - along * hand;
            if (Vector3.Distance(shoulder, wrist) > upper + lower - 0.02f)
            {
                Transform clavicle = pilot[side + "Shoulder"];
                Vector3 root = ToCar(clavicle.position);
                Quaternion turn = Quaternion.RotateTowards(Quaternion.identity,
                    Quaternion.FromToRotation(shoulder - root, wrist - root), MaxClavicle);
                clavicle.rotation = frame.rotation * turn * Quaternion.Inverse(frame.rotation) * clavicle.rotation;
                shoulder = ToCar(pilot[side + "Arm"].position);
            }

            Vector3 reach = wrist;
            // Codo siempre hacia su costado y abajo: así los brazos no se atraviesan al cruzar las manos
            Vector3 elbow = SolveJoint(shoulder, ref wrist, upper, lower, new Vector3(sign, -0.8f, 0f));
            HandMiss = Mathf.Max(HandMiss, Vector3.Distance(reach, wrist));
            Vector3 bend = Vector3.ProjectOnPlane(elbow - shoulder, wrist - shoulder);
            pilot.Aim(side + "Arm", side + "ForeArm", elbow - shoulder, bend, Vector3.back);
            pilot.Aim(side + "ForeArm", side + "Hand", wrist - elbow, palm, pilot.RestPalm(side));
            pilot.Aim(side + "Hand", side + "HandMiddle1", along, palm, pilot.RestPalm(side));
        }

        private void Leg(string side, float sign, int i)
        {
            float thigh = pilot.Length(side + "UpLeg", side + "Leg"), shin = pilot.Length(side + "Leg", side + "Foot");
            Vector3 hip = ToCar(pilot[side + "UpLeg"].position);
            Vector3 ankle = AnkleTarget(i);
            var pole = new Vector3(sign * 0.3f, 1f, 0f);
            Vector3 knee = SolveJoint(hip, ref ankle, thigh, shin, pole);
            pilot.Aim(side + "UpLeg", side + "Leg", knee - hip, pole, Vector3.forward);
            pilot.Aim(side + "Leg", side + "Foot", ankle - knee, Vector3.up, Vector3.forward);
            pilot.Aim(side + "Foot", side + "ToeBase", new Vector3(0f, 0.45f, 0.9f), new Vector3(0f, 0.9f, -0.45f), Vector3.up);
        }

        private Vector3 ToCar(Vector3 world) => frame.InverseTransformPoint(world);

        private void UpdateShift()
        {
            if (Car == null) return;
            if (Car.Powertrain.Gear != lastGear)
            {
                lastGear = Car.Powertrain.Gear;
                shiftTimer = ShiftHold;
            }
            shiftTimer = Mathf.Max(0f, shiftTimer - Time.deltaTime);
            shiftBlend = Mathf.MoveTowards(shiftBlend, shiftTimer > 0f ? 1f : 0f, Time.deltaTime / ShiftMove);
        }

        /// <summary>Izquierdo: al embrague cuando se pisa. Derecho: al freno si se frena, si no al acelerador.</summary>
        private Vector3 AnkleTarget(int i)
        {
            Transform pedal = null;
            if (interior != null)
                pedal = i == 0 ? interior.ClutchPedal : Car != null && Car.BrakePedal > 0.05f ? interior.BrakePedal : interior.ThrottlePedal;
            if (pedal == null) return hipRest + new Vector3(i == 0 ? -0.12f : 0.08f, 0.05f, 0.75f);
            Vector3 target = transform.InverseTransformPoint(pedal.position) + new Vector3(0f, -0.09f, -0.10f);
            float pressed = Mathf.Clamp01(-Mathf.DeltaAngle(0f, pedal.localEulerAngles.x) / 16f);
            target += new Vector3(0f, 0f, 0.04f) * pressed;   // el pie acompaña al pedal hundido
            return target;
        }
    }
}
