using HotLaps.Physics;
using UnityEngine;

namespace HotLaps.Vehicle
{
    /// <summary>
    /// Mueve ruedas y volante a partir de la física. Las piezas se buscan por los nombres de R8
    /// (Body, SteeringWheel, Wheel_FL, Wheel_FR, Wheel_RL, Wheel_RR), así el modelo se cambia sin tocar código.
    /// </summary>
    public sealed class CarVisual : MonoBehaviour
    {
        public CarController Car;
        public Transform Body;
        public Transform SteeringWheel;
        public Transform WheelFL, WheelFR, WheelRL, WheelRR;
        public Transform PopUpLeft, PopUpRight;
        public float PopUpOpenAngle = 25f;   // grados que sube la tapa del faro sobre su bisagra
        public float PopUpTime = 0.5f;       // s para abrir o cerrar

        /// <summary>0 = tapas cerradas, 1 = abiertas.</summary>
        public float PopUpOpen { get; private set; }

        /// <summary>Faros arriba (o un modelo sin tapas): recién ahí se prenden las luces.</summary>
        public bool PopUpsUp => (PopUpLeft == null && PopUpRight == null) || PopUpOpen >= 0.99f;

        private Quaternion steeringWheelRest = Quaternion.identity;
        private Vector3 steeringAxis = Vector3.forward;
        private readonly Quaternion[] wheelRest = new Quaternion[4];
        private Quaternion popUpLeftRest = Quaternion.identity, popUpRightRest = Quaternion.identity;
        private CarLights lights;
        private readonly TireShape[] tires = new TireShape[4];

        private void Awake()
        {
            if (Car == null) Car = GetComponent<CarController>();
            if (WheelFL == null) AutoAssign();
            lights = GetComponent<CarLights>();
            if (Application.isPlaying && Car != null) AddExtras();
            if (PopUpLeft != null) popUpLeftRest = PopUpLeft.localRotation;
            if (PopUpRight != null) popUpRightRest = PopUpRight.localRotation;

            // El FBX trae los nodos girados (Max usa Z arriba): se guarda la pose de reposo
            // y el giro y la dirección se aplican encima.
            Transform[] parts = { WheelFL, WheelFR, WheelRL, WheelRR };
            for (int i = 0; i < 4; i++)
            {
                wheelRest[i] = parts[i] != null ? parts[i].localRotation : Quaternion.identity;
                if (Application.isPlaying && parts[i] != null) tires[i] = TireShape.Add(parts[i], transform);
            }

            if (SteeringWheel != null)
            {
                steeringWheelRest = SteeringWheel.localRotation;
                steeringAxis = ColumnAxis(SteeringWheel.InverseTransformDirection(transform.forward));
            }
        }

        /// <summary>Lo que se arma por código sobre el modelo al jugar (no queda guardado en la escena).</summary>
        private void AddExtras()
        {
            if (GetComponent<BrakeGlow>() == null) gameObject.AddComponent<BrakeGlow>();
            if (GetComponent<CarMirrors>() == null) gameObject.AddComponent<CarMirrors>();
            if (GetComponent<DriverHead>() == null) gameObject.AddComponent<DriverHead>();
            if (GetComponent<CarInterior>() == null) gameObject.AddComponent<CarInterior>();
            if (GetComponent<DriverBody>() == null) gameObject.AddComponent<DriverBody>();
            // Los ruidos van en un hijo: cada AudioSource genera su propio buffer
            if (GetComponentInChildren<CarAudio>() == null)
            {
                var sounds = new GameObject("CarSounds");
                sounds.transform.SetParent(transform, false);
                sounds.AddComponent<CarAudio>().Car = GetComponent<CarController>();
            }
        }

        /// <summary>Giro del volante sobre la columna (grados), en el espacio de su nodo; lo usa la copia de la repetición.</summary>
        public Quaternion SteeringTurn(float degrees) => Quaternion.AngleAxis(-degrees, steeringAxis);

        /// <summary>Eje local del volante más alineado con el frente del auto (la columna), con su signo.</summary>
        private static Vector3 ColumnAxis(Vector3 forwardLocal)
        {
            Vector3 a = new Vector3(Mathf.Abs(forwardLocal.x), Mathf.Abs(forwardLocal.y), Mathf.Abs(forwardLocal.z));
            if (a.x >= a.y && a.x >= a.z) return new Vector3(Mathf.Sign(forwardLocal.x), 0f, 0f);
            if (a.y >= a.z) return new Vector3(0f, Mathf.Sign(forwardLocal.y), 0f);
            return new Vector3(0f, 0f, Mathf.Sign(forwardLocal.z));
        }

        public void AutoAssign()
        {
            Body = FindPart("Body");
            SteeringWheel = FindPart("SteeringWheel");
            WheelFL = FindPart("Wheel_FL");
            WheelFR = FindPart("Wheel_FR");
            WheelRL = FindPart("Wheel_RL");
            WheelRR = FindPart("Wheel_RR");
            PopUpLeft = FindPart("PopUp_L");
            PopUpRight = FindPart("PopUp_R");
        }

        private Transform FindPart(string partName)
        {
            foreach (Transform t in GetComponentsInChildren<Transform>(true))
                if (t.name == partName) return t;
            return null;
        }

        private void LateUpdate()
        {
            UpdatePopUps();
            if (Car == null || Car.Wheels[0] == null) return;

            Transform[] parts = { WheelFL, WheelFR, WheelRL, WheelRR };
            float steerDegrees = Car.SteerAngle * Mathf.Rad2Deg;
            for (int i = 0; i < 4; i++)
            {
                if (parts[i] == null) continue;
                WheelData w = Car.Wheels[i];
                // Dirección sobre Y del auto, giro sobre el eje X (el eje de la rueda), después la pose de reposo
                parts[i].localRotation = Quaternion.Euler(w.SpinAngle, w.Front ? steerDegrees : 0f, 0f) * wheelRest[i];
                PlaceWheel(i, parts[i], w);
            }

            if (SteeringWheel != null && Car.WheelSettings != null)
            {
                // Ángulo del volante = ángulo de ruedas · relación de dirección
                float wheelDegrees = steerDegrees * SteeringFeel.SteeringRatio(Car.WheelSettings.totalDegrees);
                SteeringWheel.localRotation = steeringWheelRest * Quaternion.AngleAxis(-wheelDegrees, steeringAxis);
            }
        }

        /// <summary>
        /// La rueda se apoya en el piso real bajo ella (con el chasis ya interpolado), a la altura del radio bajo
        /// carga: radio sin carga − Fz / rigidez. La goma se deforma; la llanta no baja nunca de su propio radio.
        /// </summary>
        private void PlaceWheel(int i, Transform wheel, WheelData w)
        {
            float travel = CarSpecs.SuspensionTravel;
            Vector3 up = transform.up;
            Vector3 origin = transform.TransformPoint(w.LocalCenter + Vector3.up * travel);
            float length = 2f * travel + CarSpecs.WheelRadius + 0.05f;
            bool grounded = UnityEngine.Physics.Raycast(origin, -up, out RaycastHit hit, length, UnityEngine.Physics.DefaultRaycastLayers,
                QueryTriggerInteraction.Ignore);
            if (grounded)
            {
                float height = Mathf.Max(CarSpecs.RimRadius + 0.02f, CarSpecs.TireRadius - w.TireDeflection);
                wheel.position = hit.point + up * (height / Mathf.Max(0.8f, Vector3.Dot(up, hit.normal)));
            }
            else wheel.position = transform.TransformPoint(w.LocalCenter - Vector3.up * travel);
            if (tires[i] != null)
                tires[i].Shape(wheel.position, transform.right, grounded, hit.point, hit.normal, w.Fy, w.TireDeflection);
        }

        /// <summary>Las tapas giran sobre la bisagra (eje X del auto); negativo levanta el frente.</summary>
        private void UpdatePopUps()
        {
            bool wantOpen = lights != null && lights.HeadlightsOn;
            PopUpOpen = Mathf.MoveTowards(PopUpOpen, wantOpen ? 1f : 0f, Time.deltaTime / PopUpTime);
            float angle = -PopUpOpenAngle * Mathf.SmoothStep(0f, 1f, PopUpOpen);
            if (PopUpLeft != null) PopUpLeft.localRotation = Quaternion.Euler(angle, 0f, 0f) * popUpLeftRest;
            if (PopUpRight != null) PopUpRight.localRotation = Quaternion.Euler(angle, 0f, 0f) * popUpRightRest;
        }

        /// <summary>Modelo provisorio con primitivas, con los mismos nombres y pivotes que pide R8.</summary>
        public static void BuildPrimitiveModel(Transform root, Material bodyMaterial, Material wheelMaterial)
        {
            Transform body = new GameObject("Body").transform;
            body.SetParent(root, false);
            AddPrimitive(PrimitiveType.Cube, body, "Shell", new Vector3(0f, 0.5f, 0f), Quaternion.identity,
                new Vector3(1.65f, 0.7f, 3.95f), bodyMaterial);

            Transform steering = new GameObject("SteeringWheel").transform;
            steering.SetParent(root, false);
            steering.localPosition = new Vector3(-0.37f, 0.92f, -0.05f);
            steering.localRotation = Quaternion.Euler(-25f, 0f, 0f);
            AddPrimitive(PrimitiveType.Cylinder, steering, "Rim", Vector3.zero, Quaternion.Euler(90f, 0f, 0f),
                new Vector3(0.37f, 0.012f, 0.37f), wheelMaterial);
            AddPrimitive(PrimitiveType.Cube, steering, "Spoke", new Vector3(0f, 0f, -0.015f), Quaternion.identity,
                new Vector3(0.36f, 0.04f, 0.02f), bodyMaterial);

            string[] names = { "Wheel_FL", "Wheel_FR", "Wheel_RL", "Wheel_RR" };
            float diameter = 2f * CarSpecs.WheelRadius;
            for (int i = 0; i < 4; i++)
            {
                Transform wheel = new GameObject(names[i]).transform;
                wheel.SetParent(root, false);
                wheel.localPosition = CarController.WheelLocalCenter(i);
                AddPrimitive(PrimitiveType.Cylinder, wheel, "Tire", Vector3.zero, Quaternion.Euler(0f, 0f, 90f),
                    new Vector3(diameter, 0.0925f, diameter), wheelMaterial);
                AddPrimitive(PrimitiveType.Cube, wheel, "Marker", Vector3.zero, Quaternion.identity,
                    new Vector3(0.19f, diameter * 0.8f, 0.06f), bodyMaterial);
            }
        }

        private static void AddPrimitive(PrimitiveType type, Transform parent, string name, Vector3 position,
            Quaternion rotation, Vector3 scale, Material material)
        {
            GameObject go = GameObject.CreatePrimitive(type);
            go.name = name;
            Object.DestroyImmediate(go.GetComponent<Collider>());
            go.transform.SetParent(parent, false);
            go.transform.localPosition = position;
            go.transform.localRotation = rotation;
            go.transform.localScale = scale;
            if (material != null) go.GetComponent<Renderer>().sharedMaterial = material;
        }
    }
}
