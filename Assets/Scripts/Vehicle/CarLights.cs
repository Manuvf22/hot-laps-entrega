using System.Collections.Generic;
using HotLaps.Physics;
using UnityEngine;
using UnityEngine.Rendering;

namespace HotLaps.Vehicle
{
    public enum HeadlightMode { Off, Low, High }

    /// <summary>
    /// Luces del auto (Fase 7c y pulido 11): cada faro sale de su óptica, con un haz de baja (corte asimétrico) y
    /// uno de alta; las traseras encienden su propia lente y dejan una luz corta en el piso detrás de cada una.
    /// </summary>
    [DefaultExecutionOrder(20)]   // después de CarVisual, que levanta las tapas
    public sealed class CarLights : MonoBehaviour
    {
        public CarController Car;
        public float BrakeThreshold = 0.05f;          // fracción del pedal
        public float LowIntensity = 220f, HighIntensity = 900f;
        public float LowRange = 65f, HighRange = 150f;   // m

        /// <summary>L pasa por apagadas → bajas → altas.</summary>
        public HeadlightMode Mode;

        public bool HeadlightsOn
        {
            get => Mode != HeadlightMode.Off;
            set => Mode = !value ? HeadlightMode.Off : Mode == HeadlightMode.Off ? HeadlightMode.Low : Mode;
        }

        private static readonly Color Halogen = new Color(1f, 0.76f, 0.54f);   // ~3200 K
        private static Texture2D lowCookie, highCookie;

        private readonly List<Light> lows = new List<Light>(), highs = new List<Light>(), tails = new List<Light>();
        private readonly List<Material> headLenses = new List<Material>(), tailLenses = new List<Material>();
        private readonly List<(Transform streak, Vector3 lamp, bool front)> streaks =
            new List<(Transform, Vector3, bool)>();
        private Material frontStreak, rearStreak;
        private Mesh quad;
        private CarVisual visual;
        private bool night;

        private void Awake()
        {
            if (Car == null) Car = GetComponent<CarController>();
            visual = GetComponent<CarVisual>();
            // Luz de cabina, sonda de reflexión y exposición interior (bloque E)
            if (GetComponent<CarAmbience>() == null) gameObject.AddComponent<CarAmbience>();
            if (GetComponent<CarDetails>() == null) gameObject.AddComponent<CarDetails>();
        }

        // En Start: CarModelSwitch ya dejó solo el modelo del auto elegido
        private void Start()
        {
            bool e30 = CarSpecs.Current.Id == "e30";
            // Discos de las ópticas medidos sobre cada modelo, en el espacio del auto (m); x > 0, el otro lado es espejo
            Vector4[] discs = e30
                ? new[] { new Vector4(0.566f, 0.609f, 1.878f, 0.067f), new Vector4(0.398f, 0.608f, 1.910f, 0.067f) }
                : new[] { new Vector4(0.499f, 0.553f, 1.661f, 0.077f) };
            Vector3 discNormal = e30 ? Vector3.forward : new Vector3(0.12f, -0.37f, 0.92f).normalized;

            BuildLenses(e30, discs, discNormal);
            BuildBeams(discs, discNormal);
            BuildTails(e30);
        }

        private void BuildLenses(bool e30, Vector4[] discs, Vector3 normal)
        {
            var head = Resources.Load<Shader>("Lights/Headlamp");
            var tail = Resources.Load<Shader>("Lights/TailLamp");
            var lamps = new Vector4[4];
            for (int i = 0; i < discs.Length; i++)
            {
                lamps[2 * i] = discs[i];
                lamps[2 * i + 1] = new Vector4(-discs[i].x, discs[i].y, discs[i].z, discs[i].w);
            }

            foreach (Renderer r in GetComponentsInChildren<Renderer>(true))
            {
                Material[] mats = r.sharedMaterials;
                bool popUp = r.name.StartsWith("PopUp");
                bool changed = false;
                Matrix4x4 toCar = transform.worldToLocalMatrix * r.transform.localToWorldMatrix;
                for (int i = 0; i < mats.Length; i++)
                {
                    if (mats[i] == null) continue;
                    string n = mats[i].name;
                    if (head != null && (n.Contains("E30_LightClear") || n.Contains("LightA_") || popUp && n.Contains("MX5_Glass")))
                    {
                        var m = new Material(head) { name = "Headlamp" };
                        m.SetMatrix("_ToCar", toCar);
                        m.SetMatrix("_FromCar", toCar.inverse);
                        m.SetVectorArray("_Lamps", lamps);
                        m.SetVector("_Normal", normal);
                        m.SetColor("_LightColor", Halogen);
                        headLenses.Add(m);
                        mats[i] = m;
                        changed = true;
                    }
                    else if (tail != null && (n.Contains("LightRear") || n.Contains("TailGlass")))
                    {
                        var m = new Material(tail) { name = "TailLamp" };
                        m.SetMatrix("_ToCar", toCar);
                        // Zonas medidas sobre cada modelo (|x|, y en m): marcha atrás abajo y adentro
                        m.SetVector("_ReverseMin", e30 ? new Vector4(0.30f, 0.64f) : new Vector4(0.36f, 0.55f));
                        m.SetVector("_ReverseMax", e30 ? new Vector4(0.43f, 0.705f) : new Vector4(0.47f, 0.61f));
                        tailLenses.Add(m);
                        mats[i] = m;
                        changed = true;
                    }
                }
                if (changed) r.sharedMaterials = mats;
            }
        }

        private void BuildBeams(Vector4[] discs, Vector3 normal)
        {
            if (lowCookie == null) lowCookie = Cookie(false);
            if (highCookie == null) highCookie = Cookie(true);
            for (int side = -1; side <= 1; side += 2)
            {
                // Con tapas rebatibles la luz cuelga de la tapa: sube y apunta con ella
                Transform popUp = visual != null ? side < 0 ? visual.PopUpLeft : visual.PopUpRight : null;
                Vector3 flipped = new Vector3(side * normal.x, normal.y, normal.z);
                Vector3 low = new Vector3(side * discs[0].x, discs[0].y, discs[0].z) + flipped * 0.03f;
                Vector3 high = discs.Length > 1   // E30: la de afuera es la baja y la de adentro la alta
                    ? new Vector3(side * discs[1].x, discs[1].y, discs[1].z) + flipped * 0.03f : low;
                lows.Add(Beam("Headlight_" + (side < 0 ? "L" : "R"), low, popUp, lowCookie, 110f));
                highs.Add(Beam("HighBeam_" + (side < 0 ? "L" : "R"), high, popUp, highCookie, 75f));
                // Con tapas, el reflejo sale de donde queda el faro abierto
                Vector3 open = popUp != null ? transform.InverseTransformPoint(Opened(popUp, transform.TransformPoint(low))) : low;
                AddStreak(open, true);
            }
        }

        /// <summary>Dónde queda un punto de la tapa cerrada cuando termina de subir.</summary>
        private Vector3 Opened(Transform popUp, Vector3 closedWorld)
        {
            Quaternion open = popUp.parent.rotation * Quaternion.Euler(-visual.PopUpOpenAngle, 0f, 0f) * popUp.localRotation;
            return popUp.position + open * Quaternion.Inverse(popUp.rotation) * (closedWorld - popUp.position);
        }

        private Light Beam(string name, Vector3 position, Transform popUp, Texture2D cookie, float angle)
        {
            var go = new GameObject(name);
            go.transform.SetParent(transform, false);
            go.transform.localPosition = position;
            go.transform.localRotation = Quaternion.identity;
            if (popUp != null)
            {
                // Giro de la tapa abierta respecto de cerrada, para apuntar derecho cuando termina de subir
                Quaternion closed = popUp.rotation;
                Quaternion open = popUp.parent.rotation * Quaternion.Euler(-visual.PopUpOpenAngle, 0f, 0f) * popUp.localRotation;
                go.transform.SetParent(popUp, true);
                go.transform.rotation = closed * Quaternion.Inverse(open) * transform.rotation;
            }
            var light = go.AddComponent<Light>();
            light.type = LightType.Spot;
            light.color = Halogen;
            light.spotAngle = angle;
            light.innerSpotAngle = angle * 0.95f;
            light.cookie = cookie;
            light.shadowNearPlane = 0.3f;
            light.enabled = false;
            return light;
        }

        private void BuildTails(bool e30)
        {
            Vector3 lamp = e30 ? new Vector3(0.51f, 0.72f, -2.23f) : new Vector3(0.525f, 0.632f, -1.90f);
            for (int side = -1; side <= 1; side += 2)
            {
                var go = new GameObject("TailLight_" + (side < 0 ? "L" : "R"));
                go.transform.SetParent(transform, false);
                Vector3 at = new Vector3(side * lamp.x, lamp.y, lamp.z);
                go.transform.localPosition = at;
                go.transform.localRotation = Quaternion.LookRotation(new Vector3(0f, -0.87f, -0.5f));   // al piso, atrás
                var light = go.AddComponent<Light>();
                light.type = LightType.Spot;
                light.color = new Color(1f, 0.05f, 0.02f);
                light.spotAngle = 120f;
                light.range = 1.8f;
                light.enabled = false;
                tails.Add(light);
                AddStreak(at, false);
            }
        }

        private void AddStreak(Vector3 lamp, bool front)
        {
            var shader = Resources.Load<Shader>("Lights/LightStreak");
            if (shader == null) return;
            if (quad == null)
            {
                quad = new Mesh
                {
                    name = "Streak",
                    vertices = new[] { new Vector3(-0.5f, 0f, -0.5f), new Vector3(0.5f, 0f, -0.5f),
                        new Vector3(-0.5f, 0f, 0.5f), new Vector3(0.5f, 0f, 0.5f) },
                    uv = new[] { new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(0f, 1f), new Vector2(1f, 1f) },
                    triangles = new[] { 0, 2, 1, 1, 2, 3 }
                };
                frontStreak = new Material(shader);
                rearStreak = new Material(shader);
            }
            var go = new GameObject("Reflection");
            go.transform.SetParent(transform, false);
            go.AddComponent<MeshFilter>().sharedMesh = quad;
            var r = go.AddComponent<MeshRenderer>();
            r.sharedMaterial = front ? frontStreak : rearStreak;
            r.shadowCastingMode = ShadowCastingMode.Off;
            go.SetActive(false);
            streaks.Add((go.transform, lamp, front));
        }

        private void Update()
        {
            if (Car == null) return;
            // Al elegir la noche se prenden solas las bajas; de día se apagan
            if (GameSettings.Night != night)
            {
                night = GameSettings.Night;
                HeadlightsOn = night;
            }
            if (Car.Input != null && Car.Input.ConsumeHeadlightToggle()) Mode = (HeadlightMode)(((int)Mode + 1) % 3);
        }

        private void LateUpdate()
        {
            if (Car == null) return;
            bool braking = Car.BrakePedal > BrakeThreshold;
            bool reversing = Car.Powertrain != null && Car.Powertrain.Gear < 0;

            // Con faros rebatibles la luz sale cuando la tapa empezó a subir
            bool popUps = visual != null && visual.PopUpLeft != null;
            float up = popUps ? Mathf.InverseLerp(0.2f, 1f, visual.PopUpOpen) : 1f;
            bool on = HeadlightsOn && up > 0f;
            for (int i = 0; i < lows.Count; i++)
            {
                Set(lows[i], on, LowIntensity * up, LowRange, LightShadows.None);
                Set(highs[i], on && Mode == HeadlightMode.High, HighIntensity * up, HighRange,
                    GameSettings.Quality >= 2 ? LightShadows.Soft : LightShadows.None);
            }
            float headGlow = on ? (Mode == HeadlightMode.High ? 1.6f : 1f) * up : 0f;
            foreach (Material m in headLenses) m.SetFloat("_Glow", headGlow);

            float tailGlow = braking ? 5f : HeadlightsOn ? 1.1f : 0f;
            foreach (Material m in tailLenses)
            {
                m.SetFloat("_Glow", tailGlow);
                m.SetFloat("_Reverse", reversing ? 1f : 0f);
            }
            // En calidad Baja no hay luz en el piso: la emisión de la lente alcanza
            foreach (Light tail in tails)
                Set(tail, GameSettings.Quality > 0 && tailGlow > 0f, braking ? 2.5f : 0.5f, 1.8f, LightShadows.None);

            UpdateStreaks(headGlow, tailGlow);
        }

        private static void Set(Light light, bool on, float intensity, float range, LightShadows shadows)
        {
            light.enabled = on;
            if (!on) return;
            light.intensity = intensity;
            light.range = range;
            light.shadows = shadows;
        }

        /// <summary>Con la pista mojada cada luz se refleja donde la vería un espejo acostado en el piso.</summary>
        private void UpdateStreaks(float headGlow, float tailGlow)
        {
            if (streaks.Count == 0) return;
            Camera camera = Camera.main;
            bool wet = Car.Setup.WetTrack && camera != null;
            if (wet)
            {
                frontStreak.SetColor("_Color", Halogen * (1.6f * headGlow));
                rearStreak.SetColor("_Color", new Color(1f, 0.03f, 0.01f) * (0.3f * tailGlow));
            }
            Vector3 normal = transform.up;
            foreach ((Transform streak, Vector3 lamp, bool front) in streaks)
            {
                bool show = wet && (front ? headGlow : tailGlow) > 0f;
                if (show)
                {
                    // El origen del auto está al nivel del piso: alturas sobre ese plano (m)
                    Vector3 source = transform.TransformPoint(lamp);
                    Vector3 eye = camera.transform.position;
                    float h = Vector3.Dot(source - transform.position, normal);
                    float e = Vector3.Dot(eye - transform.position, normal);
                    Vector3 facing = front ? transform.forward : -transform.forward;
                    show = h > 0f && e > 0f && Vector3.Dot(eye - source, facing) > 0f;
                    if (show)
                    {
                        // Punto de reflexión: divide la distancia horizontal en proporción a las alturas
                        Vector3 flatSource = source - normal * h, flatEye = eye - normal * e;
                        Vector3 point = Vector3.Lerp(flatSource, flatEye, h / (h + e));
                        Vector3 along = flatEye - flatSource;
                        float length = Mathf.Clamp(along.magnitude * 0.22f, 0.4f, 6f);
                        streak.SetPositionAndRotation(point + normal * 0.012f, Quaternion.LookRotation(along.normalized, normal));
                        streak.localScale = new Vector3(0.22f, 1f, length);
                    }
                }
                if (streak.gameObject.activeSelf != show) streak.gameObject.SetActive(show);
            }
        }

        /// <summary>
        /// Forma del haz: ángulos h (a la derecha) y v (arriba) en grados desde el eje. La baja corta a −0,57°
        /// (1 %) y sube 15° hacia la derecha hasta +1,5°; la alta es una mancha concentrada y larga.
        /// </summary>
        private static Texture2D Cookie(bool high)
        {
            const int size = 256;
            float half = (high ? 75f : 110f) * 0.5f * Mathf.Deg2Rad;
            var texture = new Texture2D(size, size, TextureFormat.RGBA32, true)
                { name = high ? "HighBeam" : "LowBeam", wrapMode = TextureWrapMode.Clamp };
            var pixels = new Color32[size * size];
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    float tx = (x + 0.5f) / size * 2f - 1f, ty = (y + 0.5f) / size * 2f - 1f;
                    float h = Mathf.Atan(tx * Mathf.Tan(half)) * Mathf.Rad2Deg;
                    float v = Mathf.Atan(ty * Mathf.Tan(half)) * Mathf.Rad2Deg;
                    float value;
                    // Hacia abajo el rayo llega al piso mucho más cerca: se atenúa para que el asfalto cercano no se
                    // queme (la iluminancia cae con la distancia al cuadrado)
                    float near = Mathf.Min(1f, Mathf.Pow(2.2f / Mathf.Max(0.5f, -v), 1.7f));
                    if (high)
                        value = (0.85f * Gauss(h / 10f) * Gauss(v / 4.5f) + 0.15f * Gauss(h / 28f) * Gauss(v / 12f))
                            * (v < 0f ? near : 1f);
                    else
                    {
                        float cutoff = -0.57f + Mathf.Clamp(h, 0f, 8f) * Mathf.Tan(15f * Mathf.Deg2Rad);
                        float below = Gauss(h / (18f + 2.5f * Mathf.Max(0f, -v))) * near;
                        value = Mathf.Lerp(below, 0.008f, Mathf.SmoothStep(0f, 1f, v - cutoff + 0.5f));
                    }
                    byte b = (byte)Mathf.Round(Mathf.Clamp01(value) * 255f);
                    pixels[y * size + x] = new Color32(b, b, b, b);
                }
            texture.SetPixels32(pixels);
            texture.Apply(true, true);
            return texture;
        }

        private static float Gauss(float x) => Mathf.Exp(-x * x);

        private void OnDestroy()
        {
            foreach (Material m in headLenses) Destroy(m);
            foreach (Material m in tailLenses) Destroy(m);
            if (frontStreak != null) Destroy(frontStreak);
            if (rearStreak != null) Destroy(rearStreak);
            if (quad != null) Destroy(quad);
        }
    }
}
