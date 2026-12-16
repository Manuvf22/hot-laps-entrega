using HotLaps.Vehicle;
using UnityEngine;
using UnityEngine.InputSystem;

namespace HotLaps.Track
{
    /// <summary>
    /// Vuelta fantasma (Fase 9c): graba la pose del auto a 20 Hz con el tiempo de la vuelta en curso y repite la
    /// mejor vuelta válida como un auto translúcido. G lo prende y apaga. No tiene física ni colisiones.
    /// </summary>
    public sealed class GhostCar : MonoBehaviour
    {
        public const float SampleInterval = 0.05f;   // s (20 Hz, igual que la telemetría)

        public CarController Car;
        public TrackSession Session;
        public bool Visible = true;
        public Color Tint = new Color(0.35f, 0.75f, 1f, 0.35f);

        public GhostLap Best { get; private set; }
        public float BestTime { get; private set; } = float.PositiveInfinity;
        /// <summary>Última vuelta completa, válida o no (la usa la repetición).</summary>
        public GhostLap Last { get; private set; }
        /// <summary>La mejor vuelta antes de la actual mejor (para comparar una vuelta que acaba de ser récord).</summary>
        public GhostLap PreviousBest { get; private set; }

        private GhostLap recording;
        private float nextSample;
        private bool subscribed;
        private Transform ghost;
        private Material material;

        private void Start()
        {
            if (Car == null) Car = FindFirstObjectByType<CarController>();
            if (Session == null) Session = FindFirstObjectByType<TrackSession>();
            if (Car == null || Session == null || Session.Timer == null) { enabled = false; return; }
            Session.Stepped += OnStepped;
            Session.Timer.LapStarted += OnLapStarted;
            Session.Timer.LapCompleted += OnLapCompleted;
            subscribed = true;
        }

        private void OnDestroy()
        {
            if (subscribed)
            {
                Session.Stepped -= OnStepped;
                Session.Timer.LapStarted -= OnLapStarted;
                Session.Timer.LapCompleted -= OnLapCompleted;
            }
            if (material != null) Destroy(material);
        }

        private void OnLapStarted(int lap, float time)
        {
            recording = new GhostLap();
            nextSample = 0f;
        }

        private void OnStepped()
        {
            LapTimer timer = Session.Timer;
            if (recording == null || !timer.Running) return;
            float t = timer.CurrentLapTime(Session.Time);
            if (t < nextSample) return;
            recording.Add(t, Car.transform.position, Car.transform.rotation);
            nextSample = (Mathf.Floor(t / SampleInterval) + 1f) * SampleInterval;
        }

        private void OnLapCompleted(LapResult lap)
        {
            if (recording == null) return;
            recording.Add(lap.Time, Car.transform.position, Car.transform.rotation);
            Last = recording;
            if (lap.Valid && lap.Time < BestTime)
            {
                PreviousBest = Best;
                Best = recording;
                BestTime = lap.Time;
            }
            recording = null;
        }

        private void Update()
        {
            if (Keyboard.current != null && Keyboard.current.gKey.wasPressedThisFrame) Visible = !Visible;
            if (!subscribed) return;
            // Se arma recién cuando hay una vuelta para mostrar: ahí el piloto ya está sentado y entra en la copia
            if (ghost == null && Best != null && !LapReplay.Active) BuildGhost();
            if (ghost == null) return;
            LapTimer timer = Session.Timer;
            float t = timer.CurrentLapTime(Session.Time);
            bool show = Visible && Best != null && timer.Running && t <= Best.Duration && !LapReplay.Active;
            if (show && Best.Sample(t, out Vector3 p, out Quaternion r)) ghost.SetPositionAndRotation(p, r);
            if (ghost.gameObject.activeSelf != show) ghost.gameObject.SetActive(show);
        }

        /// <summary>Copia las mallas del auto (sin scripts, luces ni agujas) con un material translúcido.</summary>
        private void BuildGhost()
        {
            material = MakeTransparent(Tint);
            var driver = Car.GetComponent<DriverBody>();
            if (driver != null) driver.ShowFull();
            ghost = CopyMeshes(Car, material, "Ghost");
            ghost.gameObject.SetActive(false);
        }

        /// <summary>
        /// Copia las mallas del auto en un objeto nuevo; con material null deja los originales. Las mallas de cada rueda
        /// cuelgan de un pivote (Wheel_FL, Wheel_FR, Wheel_RL, Wheel_RR) en el centro de la rueda, con los ejes del auto
        /// y sin el giro de dirección que tenía al copiarse, para que la repetición las pueda hacer girar. El volante
        /// cuelga de un pivote "SteeringWheel". Las mallas con huesos (el piloto) se hornean en su pose actual.
        /// </summary>
        public static Transform CopyMeshes(CarController car, Material material, string name, Transform exclude = null)
        {
            Transform copy = new GameObject(name).transform;
            Transform root = car.transform;
            var pivots = new System.Collections.Generic.Dictionary<Transform, Transform>();
            Quaternion unsteer = Quaternion.Euler(0f, -car.SteerAngle * Mathf.Rad2Deg, 0f);
            BakedMeshes baked = null;
            foreach (Renderer r in car.GetComponentsInChildren<Renderer>())
            {
                if (exclude != null && r.transform.IsChildOf(exclude)) continue;
                Mesh mesh = null;
                if (r is MeshRenderer)
                {
                    var filter = r.GetComponent<MeshFilter>();
                    // Las ruedas se copian sin el aplastamiento del auto que se maneja
                    if (filter != null)
                        mesh = filter.TryGetComponent(out TireShape tire) ? tire.Original : filter.sharedMesh;
                }
                else if (r is SkinnedMeshRenderer skin && skin.enabled && skin.sharedMesh != null)
                {
                    if (baked == null) baked = copy.gameObject.AddComponent<BakedMeshes>();
                    mesh = new Mesh { name = skin.name };
                    skin.BakeMesh(mesh, false);
                    baked.Meshes.Add(mesh);
                }
                if (mesh == null || IsGauge(r.transform)) continue;
                var part = new GameObject(r.name);
                part.transform.SetParent(copy, false);
                part.transform.localPosition = root.InverseTransformPoint(r.transform.position);
                part.transform.localRotation = Quaternion.Inverse(root.rotation) * r.transform.rotation;
                // La malla horneada ya trae la escala de los huesos
                part.transform.localScale = r is SkinnedMeshRenderer ? Vector3.one : r.transform.lossyScale;
                part.AddComponent<MeshFilter>().sharedMesh = mesh;
                var renderer = part.AddComponent<MeshRenderer>();
                if (material == null) renderer.sharedMaterials = r.sharedMaterials;
                else
                {
                    var mats = new Material[mesh.subMeshCount];
                    for (int i = 0; i < mats.Length; i++) mats[i] = material;
                    renderer.sharedMaterials = mats;
                    renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                }

                Transform wheel = WheelOf(r.transform, root);
                if (wheel == null) continue;
                if (!pivots.TryGetValue(wheel, out Transform pivot))
                {
                    pivot = new GameObject(wheel.name).transform;
                    pivot.SetParent(copy, false);
                    pivot.localPosition = root.InverseTransformPoint(wheel.position);
                    if (wheel.name == "SteeringWheel") pivot.localRotation = Quaternion.Inverse(root.rotation) * wheel.rotation;
                    pivots.Add(wheel, pivot);
                }
                part.transform.SetParent(pivot, true);
                if (wheel.name.EndsWith("FL") || wheel.name.EndsWith("FR"))
                {
                    part.transform.localPosition = unsteer * part.transform.localPosition;
                    part.transform.localRotation = unsteer * part.transform.localRotation;
                }
            }
            return copy;
        }

        private static Transform WheelOf(Transform t, Transform root)
        {
            for (; t != null && t != root; t = t.parent)
                if (t.name == "Wheel_FL" || t.name == "Wheel_FR" || t.name == "Wheel_RL" || t.name == "Wheel_RR"
                    || t.name == "SteeringWheel") return t;
            return null;
        }

        private static bool IsGauge(Transform t)
        {
            for (; t != null; t = t.parent)
                if (t.name == "Speedometer" || t.name == "Tachometer") return true;
            return false;
        }

        private static Material MakeTransparent(Color color)
        {
            var m = new Material(Shader.Find("Universal Render Pipeline/Lit"));
            m.SetFloat("_Surface", 1f);   // transparente
            m.SetFloat("_Blend", 0f);     // alfa
            m.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha);
            m.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
            m.SetFloat("_ZWrite", 0f);
            m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            m.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent;
            m.SetColor("_BaseColor", color);
            m.SetFloat("_Smoothness", 0.6f);
            return m;
        }
    }
}
