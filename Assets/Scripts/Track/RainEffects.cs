using HotLaps.Physics;
using HotLaps.Track;
using HotLaps.Vehicle;
using UnityEngine;
using UnityEngine.Rendering;

namespace HotLaps.Track
{
    /// <summary>
    /// Lluvia y pista mojada, solo visual (Fase de pulido, punto 16): gotas finas, salpicaduras en el piso, spray
    /// detrás de las ruedas, gotas en el parabrisas y el mapa de agua que lee el shader del asfalto (el mismo de la
    /// física: huella seca y charcos).
    /// </summary>
    public sealed class RainEffects : MonoBehaviour
    {
        public CarController Car;

        private static readonly int WetOn = Shader.PropertyToID("_HLWet");
        private static readonly int RainAmount = Shader.PropertyToID("_HLRain");
        private static readonly int WaterMap = Shader.PropertyToID("_HLWaterMap");
        private static readonly int TrackLength = Shader.PropertyToID("_HLTrackLength");
        private const float MapPeriod = 0.25f;       // s entre actualizaciones del mapa de agua
        private const float SpraySpeed = 6f;         // m/s: desde acá las ruedas levantan agua
        private const int SplashesPerFrame = 8;

        private TrackSession session;
        private CameraRig rig;
        private Texture2D map;
        private byte[] pixels;
        private float mapTimer, sprayDebt;
        private ParticleSystem drops, splashes, spray;
        private Material dropMaterial, splashMaterial, sprayMaterial, glassMaterial;
        private Texture2D dot, ring;
        private GameObject glass;

        private void Start()
        {
            if (Car == null) Car = FindFirstObjectByType<CarController>();
            session = FindFirstObjectByType<TrackSession>();
            rig = FindFirstObjectByType<CameraRig>();
            dot = Disc(false);
            ring = Disc(true);
            BuildDrops();
            BuildSplashes();
            BuildSpray();
            BuildGlass();
        }

        private void OnDestroy()
        {
            Shader.SetGlobalFloat(WetOn, 0f);
            Shader.SetGlobalFloat(RainAmount, 0f);
            foreach (Object o in new Object[] { map, dot, ring, dropMaterial, splashMaterial, sprayMaterial, glassMaterial })
                if (o != null) Destroy(o);
            if (glass != null) Destroy(glass);
        }

        /// <summary>0 sin lluvia, 0,5 lluvia, 1 lluvia fuerte.</summary>
        private float Intensity => Car.Setup.Weather == Weather.HeavyRain ? 1f : Car.Setup.Weather == Weather.Rain ? 0.5f : 0f;

        private void LateUpdate()
        {
            if (Car == null) return;
            float rain = Intensity;
            UpdateMap();
            Shader.SetGlobalFloat(RainAmount, rain);

            Camera cam = Camera.main;
            var emission = drops.emission;
            emission.rateOverTime = 3200f * rain;
            if (cam != null)
            {
                Vector3 forward = cam.transform.forward;
                forward.y = 0f;
                drops.transform.position = cam.transform.position + forward.normalized * 8f + Vector3.up * 9f;
                Splash(cam, rain);
            }
            Spray();
            bool inside = rig != null && rig.IsInside && rain > 0f;
            if (glass.activeSelf != inside) glass.SetActive(inside);
            if (inside && cam != null) PlaceGlass(cam, rain);
        }

        // ---------- Mapa de agua ----------

        private void UpdateMap()
        {
            TrackWater water = session != null ? session.Water : null;
            float uniform = Car.Setup.Water;
            bool wet = water != null ? water.Level > 0.001f : uniform > 0f;
            Shader.SetGlobalFloat(WetOn, wet ? 1f : 0f);
            if (!wet || water == null) return;
            mapTimer -= Time.deltaTime;
            if (mapTimer > 0f && map != null) return;
            mapTimer = MapPeriod;
            if (map == null)
            {
                map = new Texture2D(water.Segments, water.Lanes, TextureFormat.R8, false, true)
                    { wrapMode = TextureWrapMode.Repeat, filterMode = FilterMode.Bilinear, name = "WaterMap" };
                map.wrapModeV = TextureWrapMode.Clamp;
                pixels = new byte[water.Segments * water.Lanes];
            }
            for (int lane = 0; lane < water.Lanes; lane++)
                for (int i = 0; i < water.Segments; i++)
                    pixels[lane * water.Segments + i] = (byte)(255f * water.CellWater(i, lane));
            map.SetPixelData(pixels, 0);
            map.Apply(false);
            Shader.SetGlobalTexture(WaterMap, map);
            Shader.SetGlobalFloat(TrackLength, water.Segments * TrackWater.SegmentLength);
        }

        // ---------- Partículas ----------

        private ParticleSystem System(string name, Material material, int max)
        {
            var go = new GameObject(name);
            go.transform.SetParent(transform, false);
            var system = go.AddComponent<ParticleSystem>();
            system.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = system.main;
            main.loop = true;
            main.startSpeed = 0f;
            main.maxParticles = max;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            var renderer = go.GetComponent<ParticleSystemRenderer>();
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            renderer.sharedMaterial = material;
            var shape = system.shape;
            shape.enabled = false;
            var emission = system.emission;
            emission.rateOverTime = 0f;
            return system;
        }

        private Material Soft(Texture2D texture)
        {
            var material = new Material(Resources.Load<Material>("Decal"));
            if (texture != null) material.SetTexture("_BaseMap", texture);
            return material;
        }

        /// <summary>Gotas en una caja de 30 × 30 m que sigue a la cámara; estiradas según su velocidad relativa.</summary>
        private void BuildDrops()
        {
            dropMaterial = Soft(dot);
            drops = System("Rain", dropMaterial, 4000);
            var main = drops.main;
            main.startLifetime = 0.9f;
            main.startSize = 0.014f;
            main.startColor = new Color(0.8f, 0.84f, 0.92f, 0.55f);
            var shape = drops.shape;
            shape.enabled = true;
            shape.shapeType = ParticleSystemShapeType.Box;
            shape.scale = new Vector3(30f, 1f, 30f);
            var velocity = drops.velocityOverLifetime;
            velocity.enabled = true;
            velocity.space = ParticleSystemSimulationSpace.World;
            velocity.x = new ParticleSystem.MinMaxCurve(-1f);
            velocity.y = new ParticleSystem.MinMaxCurve(-12f);   // m/s
            velocity.z = new ParticleSystem.MinMaxCurve(0f);
            var renderer = drops.GetComponent<ParticleSystemRenderer>();
            renderer.renderMode = ParticleSystemRenderMode.Stretch;
            renderer.velocityScale = 0.035f;
            renderer.cameraVelocityScale = 0.02f;   // con el auto andando las líneas se inclinan y alargan
            renderer.lengthScale = 1f;
            renderer.maxParticleSize = 0.0025f;     // ninguna gota pegada a la cámara se ve como una barra
            drops.Play();
        }

        private void BuildSplashes()
        {
            splashMaterial = Soft(ring);
            splashes = System("Splashes", splashMaterial, 600);
            var renderer = splashes.GetComponent<ParticleSystemRenderer>();
            renderer.renderMode = ParticleSystemRenderMode.HorizontalBillboard;
            var size = splashes.sizeOverLifetime;
            size.enabled = true;
            size.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 0.3f, 1f, 1f));
            splashes.Play();
        }

        private void Splash(Camera cam, float rain)
        {
            if (rain <= 0f) return;
            Vector3 forward = cam.transform.forward;
            forward.y = 0f;
            Vector3 center = cam.transform.position + forward.normalized * 9f;
            int count = Mathf.RoundToInt(SplashesPerFrame * rain);
            for (int i = 0; i < count; i++)
            {
                Vector3 origin = center + new Vector3(Random.Range(-10f, 10f), 4f, Random.Range(-10f, 10f));
                if (!UnityEngine.Physics.Raycast(origin, Vector3.down, out RaycastHit hit, 12f,
                        UnityEngine.Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)) continue;
                if (hit.rigidbody != null) continue;   // no sobre el auto
                splashes.Emit(new ParticleSystem.EmitParams
                {
                    position = hit.point + Vector3.up * 0.02f, startLifetime = 0.22f,
                    startSize = Random.Range(0.07f, 0.16f), startColor = new Color(0.85f, 0.88f, 0.95f, 0.35f),
                }, 1);
            }
        }

        private void BuildSpray()
        {
            sprayMaterial = Soft(dot);
            spray = System("Spray", sprayMaterial, 1500);
            var main = spray.main;
            main.gravityModifier = 0.25f;
            var size = spray.sizeOverLifetime;
            size.enabled = true;
            size.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 0.3f, 1f, 1f));
            var color = spray.colorOverLifetime;
            color.enabled = true;
            var fade = new Gradient();
            fade.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(0f, 1f) });
            color.color = fade;
            spray.Play();
        }

        /// <summary>Cada rueda apoyada con agua debajo levanta una nube que crece con el agua y la velocidad.</summary>
        private void Spray()
        {
            float speed = Car.Speed;
            if (speed < SpraySpeed) return;
            Vector3 velocity = Car.Body.linearVelocity;
            foreach (WheelData w in Car.Wheels)
            {
                if (!w.Grounded || w.Water < 0.05f) continue;
                sprayDebt += w.Water * Mathf.Min(speed - SpraySpeed, 40f) * 4f * Time.deltaTime;
                while (sprayDebt >= 1f)
                {
                    sprayDebt -= 1f;
                    spray.Emit(new ParticleSystem.EmitParams
                    {
                        position = w.ContactPoint + Vector3.up * 0.15f - velocity * Random.Range(0f, 0.02f),
                        velocity = velocity * Random.Range(0.25f, 0.45f) + Vector3.up * Random.Range(0.8f, 2.2f)
                            + Random.insideUnitSphere,
                        startLifetime = Random.Range(0.4f, 0.8f),
                        startSize = Random.Range(0.6f, 1.5f),
                        startColor = new Color(0.75f, 0.78f, 0.82f, 0.10f + 0.12f * w.Water),
                    }, 1);
                }
            }
        }

        // ---------- Parabrisas ----------

        private void BuildGlass()
        {
            glass = GameObject.CreatePrimitive(PrimitiveType.Quad);
            glass.name = "RainOnGlass";
            Destroy(glass.GetComponent<Collider>());
            glassMaterial = new Material(Resources.Load<Shader>("Weather/Windshield"));
            var renderer = glass.GetComponent<MeshRenderer>();
            renderer.sharedMaterial = glassMaterial;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            glass.SetActive(false);
        }

        /// <summary>Un cuadro justo delante del plano cercano que tapa la vista; las gotas solo arriba del tablero.</summary>
        private void PlaceGlass(Camera cam, float rain)
        {
            float distance = cam.nearClipPlane + 0.02f;
            float height = 2f * distance * Mathf.Tan(cam.fieldOfView * 0.5f * Mathf.Deg2Rad);
            glass.transform.SetPositionAndRotation(cam.transform.position + cam.transform.forward * distance, cam.transform.rotation);
            glass.transform.localScale = new Vector3(height * cam.aspect * 1.02f, height * 1.02f, 1f);
            glassMaterial.SetFloat("_Amount", rain);
            glassMaterial.SetFloat("_Aspect", cam.aspect);
            glassMaterial.SetFloat("_Speed", Car.Speed);
        }

        /// <summary>Punto difuso o anillo, para gotas, salpicaduras y spray.</summary>
        private static Texture2D Disc(bool hollow)
        {
            const int n = 32;
            var texture = new Texture2D(n, n, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
            var colors = new Color32[n * n];
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    float r = new Vector2(x - 15.5f, y - 15.5f).magnitude / 15.5f;
                    float a = hollow ? Mathf.Clamp01(1f - Mathf.Abs(r - 0.75f) / 0.2f) : Mathf.Clamp01(1f - r * r);
                    colors[y * n + x] = new Color32(255, 255, 255, (byte)(255f * a));
                }
            texture.SetPixels32(colors);
            texture.Apply();
            return texture;
        }
    }
}
