using System.Collections.Generic;
using HotLaps.Physics;
using HotLaps.Vehicle;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UIElements;

namespace HotLaps.Track
{
    /// <summary>
    /// Repetición de la última vuelta (Fase 9e). Congela el juego (timeScale 0), oculta el auto real y mueve una copia
    /// con la grabación de 20 Hz del fantasma. La cámara salta a la cámara de TV más cercana y ajusta el zoom
    /// para que el auto ocupe lo mismo a cualquier distancia: fov = 2·atan(tamaño / distancia).
    /// </summary>
    [RequireComponent(typeof(UIDocument))]
    public sealed class LapReplay : MonoBehaviour
    {
        /// <summary>C cambia de cámara (Fase 9g).</summary>
        public enum View { Tv, Onboard, Helicopter }
        public const float HeliHeight = 28f;      // m sobre el auto
        public const float HeliBack = 30f;        // m detrás del auto

        public const float CameraSpacing = 150f;   // m entre cámaras de TV
        public const float CameraOffset = 24f;     // m al costado de la línea central
        public const float CameraHeight = 6f;      // m
        public const float FramedSize = 7f;        // m que tiene que ocupar el cuadro

        public static bool Active { get; private set; }
        /// <summary>Copia del auto que se está moviendo en la repetición (null fuera de ella).</summary>
        public static Transform ReplayCar { get; private set; }
        /// <summary>Cuadro en que terminó: ese Esc no abre la pausa.</summary>
        public static int StopFrame { get; private set; } = -1;

        public CarController Car;
        public GhostCar Ghost;
        public TrackSession Session;

        private readonly List<Vector3> cameras = new List<Vector3>();
        private Transform copy;
        private readonly Transform[] wheels = new Transform[4];   // FL, FR, RL, RR
        private Transform steeringWheel;
        private Quaternion steeringWheelBase;   // sin giro
        private DriverBody driver;
        private Vector3 lastPosition;
        private Quaternion lastRotation;
        private bool hasLast;
        private float spin, steer;   // grados
        private GhostLap lap;
        private float time;
        private float previousTimeScale = 1f;
        private float previousFov;
        private Vector3 previousCamPos;
        private Quaternion previousCamRot;
        private Behaviour rig;
        private readonly List<Renderer> hidden = new List<Renderer>();
        private readonly List<UIDocument> hiddenUi = new List<UIDocument>();
        private VisualElement overlay;
        private Label clock, viewLabel;
        private SpeedGraph graph;
        public View CurrentView { get; private set; } = View.Tv;
        // Cámara de TV: al cambiar de poste la posición se interpola BlendTime y la mirada sigue al auto con suavizado.
        public const float BlendTime = 0.4f;   // s
        public const float LookTau = 0.12f;    // s
        private int tvCamera = -1;
        private Vector3 blendFrom;
        private float blendStart;
        private Quaternion tvRotation;
        private float tvFov;

        public bool CanPlay => Ghost != null && Ghost.Last != null && Ghost.Last.Duration > 1f;

        private void OnEnable()
        {
            if (Car == null) Car = FindFirstObjectByType<CarController>();
            if (Ghost == null) Ghost = FindFirstObjectByType<GhostCar>();
            if (Session == null) Session = FindFirstObjectByType<TrackSession>();
            BuildUi(GetComponent<UIDocument>().rootVisualElement);
        }

        private void OnDisable()
        {
            if (Active) Stop();
        }

        private void BuildUi(VisualElement root)
        {
            root.Clear();
            HotLaps.UI.HudStyle.ApplyFont(root);
            root.pickingMode = PickingMode.Ignore;
            root.style.position = Position.Absolute;
            root.style.left = root.style.right = root.style.top = root.style.bottom = 0;
            overlay = new VisualElement { pickingMode = PickingMode.Ignore };
            overlay.style.position = Position.Absolute;
            overlay.style.left = 24;
            overlay.style.top = 24;
            overlay.style.flexDirection = FlexDirection.Row;
            overlay.style.display = DisplayStyle.None;
            root.Add(overlay);
            var tag = new Label("REPETICIÓN") { pickingMode = PickingMode.Ignore };
            tag.style.backgroundColor = new Color(0.86f, 0.05f, 0.05f);
            tag.style.color = Color.white;
            tag.style.fontSize = 24;
            tag.style.unityFontStyleAndWeight = FontStyle.Bold;
            tag.style.paddingLeft = tag.style.paddingRight = 12;
            tag.style.paddingTop = tag.style.paddingBottom = 4;
            overlay.Add(tag);
            clock = new Label("") { pickingMode = PickingMode.Ignore };
            clock.style.backgroundColor = new Color(0.07f, 0.07f, 0.08f, 0.9f);
            clock.style.color = Color.white;
            clock.style.fontSize = 24;
            clock.style.paddingLeft = clock.style.paddingRight = 12;
            clock.style.paddingTop = clock.style.paddingBottom = 4;
            overlay.Add(clock);
            var hint = new Label("Esc sale") { pickingMode = PickingMode.Ignore };
            hint.style.color = new Color(1f, 1f, 1f, 0.8f);
            hint.style.fontSize = 16;
            hint.style.marginLeft = 12;
            hint.style.alignSelf = Align.Center;
            overlay.Add(hint);
            viewLabel = new Label("") { pickingMode = PickingMode.Ignore };
            viewLabel.style.color = Color.white;
            viewLabel.style.fontSize = 18;
            viewLabel.style.marginLeft = 16;
            viewLabel.style.alignSelf = Align.Center;
            overlay.Add(viewLabel);

            graph = new SpeedGraph();
            graph.style.position = Position.Absolute;
            graph.style.left = Length.Percent(50);
            graph.style.translate = new Translate(Length.Percent(-50), 0);
            graph.style.bottom = 28;
            graph.style.width = 900;
            graph.style.height = 130;
            graph.style.display = DisplayStyle.None;
            root.Add(graph);
        }

        public void Play()
        {
            if (Active || !CanPlay) return;
            lap = Ghost.Last;
            Active = true;
            time = 0f;
            previousTimeScale = Time.timeScale > 0f ? Time.timeScale : 1f;
            Time.timeScale = 0f;
            AudioListener.pause = true;

            // El piloto de verdad se muda a la copia: se ve entero y acompaña al volante
            driver = Car.GetComponent<DriverBody>();
            Transform pilot = driver != null ? driver.PilotRoot : null;
            copy = GhostCar.CopyMeshes(Car, null, "ReplayCar", pilot);
            hidden.Clear();
            foreach (Renderer r in Car.GetComponentsInChildren<Renderer>())
                if (r.enabled && (pilot == null || !r.transform.IsChildOf(pilot))) { r.enabled = false; hidden.Add(r); }
            if (driver != null) driver.MoveTo(copy);
            ReplayCar = copy;
            string[] names = { "Wheel_FL", "Wheel_FR", "Wheel_RL", "Wheel_RR" };
            for (int i = 0; i < 4; i++) wheels[i] = copy.Find(names[i]);
            steeringWheel = copy.Find("SteeringWheel");
            var visual = Car.GetComponent<CarVisual>();
            if (steeringWheel != null && visual != null)
                steeringWheelBase = steeringWheel.localRotation * Quaternion.Inverse(visual.SteeringTurn(WheelDegrees(Car.SteerAngle * Mathf.Rad2Deg)));
            hasLast = false;
            spin = steer = 0f;
            lap.SpeedProfile(out float[] graphTime, out float[] graphSpeed);
            graph.SetData(graphTime, graphSpeed);
            // Delta contra la mejor vuelta, si la repetida no es la mejor
            if (Ghost.Best != null && Ghost.Best != lap && Ghost.Best.Count > 1)
            {
                float[] d = lap.DeltaTo(Ghost.Best);
                var dt = new float[d.Length];
                for (int i = 0; i < d.Length; i++) dt[i] = lap.TimeAt(i);
                graph.SetDelta(dt, d);
            }
            else graph.SetDelta(null, null);
            tvCamera = -1;
            graph.style.display = DisplayStyle.Flex;
            CurrentView = View.Tv;

            hiddenUi.Clear();
            foreach (UIDocument doc in FindObjectsByType<UIDocument>(FindObjectsSortMode.None))
            {
                if (doc.gameObject == gameObject || doc.rootVisualElement == null) continue;
                if (doc.rootVisualElement.style.display == DisplayStyle.None) continue;
                doc.rootVisualElement.style.display = DisplayStyle.None;
                hiddenUi.Add(doc);
            }
            overlay.style.display = DisplayStyle.Flex;

            Camera cam = Camera.main;
            if (cam != null)
            {
                previousFov = cam.fieldOfView;
                previousCamPos = cam.transform.position;
                previousCamRot = cam.transform.rotation;
                rig = cam.GetComponent<CameraRig>();
                if (rig != null) rig.enabled = false;
            }
            PlaceCameras();
        }

        public void Stop()
        {
            if (!Active) return;
            Active = false;
            StopFrame = Time.frameCount;
            Time.timeScale = previousTimeScale;
            AudioListener.pause = false;
            foreach (Renderer r in hidden) if (r != null) r.enabled = true;
            hidden.Clear();
            ReplayCar = null;
            if (driver != null) driver.Return();   // antes de destruir la copia, o se iría con ella
            if (copy != null) Destroy(copy.gameObject);
            foreach (UIDocument doc in hiddenUi) if (doc != null) doc.rootVisualElement.style.display = DisplayStyle.Flex;
            hiddenUi.Clear();
            overlay.style.display = DisplayStyle.None;
            graph.style.display = DisplayStyle.None;
            Camera cam = Camera.main;
            if (cam != null)
            {
                cam.fieldOfView = previousFov;
                cam.transform.SetPositionAndRotation(previousCamPos, previousCamRot);
            }
            if (rig != null) rig.enabled = true;
            if (Car != null && Car.Input != null) Car.Input.Consume();
        }

        /// <summary>
        /// La vuelta grabada guarda solo la pose del auto, así que las ruedas se animan con lo que avanza:
        /// giro Δθ = Δs / R (Δs = avance en la dirección del auto, R = radio de la rueda) y dirección por la
        /// geometría de Ackermann, δ = atan(L·κ), con κ = Δψ / Δs (cambio de rumbo por metro) y L la distancia entre ejes.
        /// </summary>
        private void AnimateWheels(Vector3 p, Quaternion r, float dt)
        {
            Vector3 forward = r * Vector3.forward;
            if (hasLast && (p - lastPosition).sqrMagnitude < 400f)   // más de 20 m: volvió a empezar la vuelta
            {
                float ds = Vector3.Dot(p - lastPosition, forward);
                spin = Mathf.Repeat(spin + ds / CarSpecs.WheelRadius * Mathf.Rad2Deg, 360f);
                if (Mathf.Abs(ds) > 0.02f)
                {
                    float dPsi = Vector3.SignedAngle(lastRotation * Vector3.forward, forward, r * Vector3.up) * Mathf.Deg2Rad;
                    float target = Mathf.Clamp(Mathf.Atan(CarSpecs.Wheelbase * dPsi / ds) * Mathf.Rad2Deg, -35f, 35f);
                    steer = HotLaps.UI.HudStyle.Smooth(steer, target, 0.1f, dt);
                }
            }
            lastPosition = p;
            lastRotation = r;
            hasLast = true;
            for (int i = 0; i < 4; i++)
                if (wheels[i] != null)
                    wheels[i].localRotation = Quaternion.Euler(spin, i < 2 ? steer : 0f, 0f);
            float degrees = WheelDegrees(steer);
            var visual = Car.GetComponent<CarVisual>();
            if (steeringWheel != null && visual != null) steeringWheel.localRotation = steeringWheelBase * visual.SteeringTurn(degrees);
            if (driver != null) driver.ReplayDegrees = degrees;
        }

        /// <summary>Ángulo del volante para un ángulo de ruedas (grados).</summary>
        private float WheelDegrees(float steerDegrees)
            => Car.WheelSettings != null ? steerDegrees * SteeringFeel.SteeringRatio(Car.WheelSettings.totalDegrees) : 0f;

        /// <summary>Una cámara cada 150 m, alternando el lado, a 24 m del centro y 6 m de alto.</summary>
        private void PlaceCameras()
        {
            cameras.Clear();
            TrackPath path = Session != null ? Session.Path : null;
            if (path == null) return;
            int n = Mathf.Max(4, Mathf.RoundToInt(path.Length / CameraSpacing));
            for (int k = 0; k < n; k++)
            {
                int i = Mathf.RoundToInt(k * path.Count / (float)n);
                float side = k % 2 == 0 ? 1f : -1f;
                cameras.Add(path.At(i, side * CameraOffset) + Vector3.up * CameraHeight);
            }
        }

        private void Update()
        {
            if (!Active) return;
            Keyboard kb = Keyboard.current;
            if (kb != null && kb.escapeKey.wasPressedThisFrame) { Stop(); return; }
            if (kb != null && kb.cKey.wasPressedThisFrame) CycleView();

            time += Time.unscaledDeltaTime;
            if (time > lap.Duration) time = 0f;
            if (!lap.Sample(time, out Vector3 p, out Quaternion r)) return;
            copy.SetPositionAndRotation(p, r);
            AnimateWheels(p, r, Time.unscaledDeltaTime);
            int seconds = (int)time;
            clock.text = $"{seconds / 60}:{seconds % 60:00}.{(int)((time - seconds) * 10f)}";

            graph.Cursor = time;
            if (driver != null) driver.ReplayInside = CurrentView == View.Onboard;
            viewLabel.text = "C: " + (CurrentView == View.Tv ? "cámaras de TV" : CurrentView == View.Onboard ? "a bordo" : "helicóptero");

            Camera cam = Camera.main;
            if (cam == null) return;
            if (CurrentView == View.Onboard)
            {
                // Ojo del piloto, el mismo de la cámara de cabina
                Vector3 eye = rigOffset;
                cam.transform.SetPositionAndRotation(copy.TransformPoint(eye), r * Quaternion.Euler(6f, 0f, 0f));
                cam.fieldOfView = 72f;
                lastView = CurrentView;
                return;
            }
            if (CurrentView == View.Helicopter)
            {
                Vector3 back = r * Vector3.forward;
                back.y = 0f;
                Vector3 heli = p - back.normalized * HeliBack + Vector3.up * HeliHeight;
                cam.transform.SetPositionAndRotation(heli, Quaternion.LookRotation(p - heli));
                cam.fieldOfView = 45f;
                lastView = CurrentView;
                return;
            }
            Vector3 target = p + Vector3.up * 0.6f;
            int bestIndex = -1;
            float bestDistance = float.MaxValue;
            for (int k = 0; k < cameras.Count; k++)
            {
                float d = (cameras[k] - target).sqrMagnitude;
                if (d < bestDistance) { bestDistance = d; bestIndex = k; }
            }
            Vector3 post = bestIndex >= 0 ? cameras[bestIndex] : target + Vector3.up * 10f;
            float now = Time.unscaledTime;
            bool fresh = tvCamera == -1 || CurrentView != lastView;
            if (bestIndex != tvCamera)
            {
                blendFrom = fresh ? post : cam.transform.position;
                blendStart = now;
                tvCamera = bestIndex;
            }
            // Paso de un poste al otro con curva suave: u = 3x² − 2x³, x = tiempo / BlendTime
            float x = Mathf.Clamp01((now - blendStart) / BlendTime);
            Vector3 position = Vector3.Lerp(blendFrom, post, x * x * (3f - 2f * x));
            Quaternion look = Quaternion.LookRotation(target - position);
            // Mirada con filtro de primer orden: q ← slerp(q, objetivo, 1 − e^(−dt/τ))
            tvRotation = fresh ? look : Quaternion.Slerp(tvRotation, look, 1f - Mathf.Exp(-Time.unscaledDeltaTime / LookTau));
            float distance = (target - position).magnitude;
            // fov = 2·atan(tamaño/2 / distancia), entre 6° y 60°, también suavizado
            float fov = Mathf.Clamp(2f * Mathf.Atan(FramedSize * 0.5f / Mathf.Max(distance, 1f)) * Mathf.Rad2Deg, 6f, 60f);
            tvFov = fresh ? fov : Mathf.Lerp(tvFov, fov, 1f - Mathf.Exp(-Time.unscaledDeltaTime / LookTau));
            cam.transform.SetPositionAndRotation(position, tvRotation);
            cam.fieldOfView = tvFov;
            lastView = CurrentView;
        }

        private View lastView = View.Tv;

        /// <summary>TV → a bordo → helicóptero → TV.</summary>
        public void CycleView() => CurrentView = (View)(((int)CurrentView + 1) % 3);

        private Vector3 rigOffset => rig is CameraRig cr ? cr.CockpitOffset : new Vector3(-0.40f, 1.00f, -0.42f);
    }
}
