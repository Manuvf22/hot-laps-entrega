using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using HotLaps.Vehicle;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.UIElements;

namespace HotLaps.UI
{
    /// <summary>
    /// Modo foto (D15): con el juego en pausa, P suelta la cámara alrededor del auto, con distancia focal y
    /// profundidad de campo. Enter guarda la imagen en Capturas/fotos/.
    /// </summary>
    public sealed class PhotoMode : MonoBehaviour
    {
        public const float SensorHeight = 24f;   // mm, cuadro de 35 mm
        private const float MinDistance = 2.2f, MaxDistance = 15f;

        public static bool Active { get; private set; }
        /// <summary>Cuadro en el que se salió (para que el mismo Esc no reanude el juego).</summary>
        public static int ExitFrame { get; private set; } = -1;

        public CarController Car;

        // En macOS "al lado del juego" es el interior de la .app (puede ser de solo lectura): ahí van a los datos de usuario.
        public static string Folder => Path.GetFullPath(Application.platform == RuntimePlatform.OSXPlayer
            ? Path.Combine(Application.persistentDataPath, "Capturas", "fotos")
            : Path.Combine(Application.dataPath, "..", "Capturas", "fotos"));

        private readonly List<UIDocument> hiddenUi = new List<UIDocument>();
        private VisualElement overlay;
        private Label help, saved;
        private Camera cam;
        private CameraRig rig;
        private Volume volume;
        private DepthOfField depth;
        private Vector3 previousPosition;
        private Quaternion previousRotation;
        private float previousFov;
        private bool previousPost, capturing;
        private float yaw, pitch, distance, focal, aperture;
        private int enteredFrame;

        /// <summary>Campo de visión vertical (grados) de una distancia focal en mm: 2·atan(alto del cuadro / 2f).</summary>
        public static float VerticalFov(float focalLength) => 2f * Mathf.Atan(SensorHeight * 0.5f / focalLength) * Mathf.Rad2Deg;

        public void Enter(VisualElement root)
        {
            if (Active || Car == null || Camera.main == null) return;
            Active = true;
            enteredFrame = Time.frameCount;
            cam = Camera.main;
            rig = cam.GetComponent<CameraRig>();
            if (rig != null) rig.enabled = false;
            previousPosition = cam.transform.position;
            previousRotation = cam.transform.rotation;
            previousFov = cam.fieldOfView;
            UniversalAdditionalCameraData data = cam.GetUniversalAdditionalCameraData();
            previousPost = data.renderPostProcessing;
            data.renderPostProcessing = true;

            hiddenUi.Clear();
            foreach (UIDocument doc in FindObjectsByType<UIDocument>(FindObjectsSortMode.None))
            {
                if (doc.rootVisualElement == null || doc.rootVisualElement == root) continue;
                if (doc.rootVisualElement.style.display == DisplayStyle.None) continue;
                doc.rootVisualElement.style.display = DisplayStyle.None;
                hiddenUi.Add(doc);
            }
            BuildOverlay(root);
            CreateVolume();

            yaw = Car.transform.eulerAngles.y + 145f;   // arranca de tres cuartos de frente
            pitch = 10f;
            distance = 5.5f;
            focal = 50f;
            aperture = 2.8f;
            Place();
        }

        /// <summary>Última foto guardada (ruta completa).</summary>
        public string LastFile { get; private set; }

        /// <summary>Encuadra sin mouse (lo usa la prueba del build para las fotos de itch.io). yaw: respecto del auto.</summary>
        public void Frame(float relativeYaw, float newPitch, float newDistance, float newFocal, float newAperture)
        {
            yaw = Car.transform.eulerAngles.y + relativeYaw;
            pitch = newPitch;
            distance = newDistance;
            focal = newFocal;
            aperture = newAperture;
            Place();
        }

        public void Shoot()
        {
            if (Active && !capturing) StartCoroutine(Capture());
        }

        public void Exit()
        {
            if (!Active) return;
            Active = false;
            ExitFrame = Time.frameCount;
            StopAllCoroutines();
            capturing = false;
            foreach (UIDocument doc in hiddenUi) if (doc != null) doc.rootVisualElement.style.display = DisplayStyle.Flex;
            hiddenUi.Clear();
            overlay?.RemoveFromHierarchy();
            if (volume != null)
            {
                Destroy(volume.profile);
                Destroy(volume.gameObject);
            }
            if (cam != null)
            {
                cam.transform.SetPositionAndRotation(previousPosition, previousRotation);
                cam.fieldOfView = previousFov;
                cam.GetUniversalAdditionalCameraData().renderPostProcessing = previousPost;
            }
            if (rig != null) rig.enabled = true;
        }

        private void OnDisable() => Exit();

        private void BuildOverlay(VisualElement root)
        {
            overlay = new VisualElement { name = "photo-mode", pickingMode = PickingMode.Ignore };
            overlay.style.position = Position.Absolute;
            overlay.style.left = overlay.style.right = overlay.style.top = overlay.style.bottom = 0;
            help = HudStyle.Shadow(HudStyle.Label("", 18, HudStyle.Text));
            help.style.position = Position.Absolute;
            help.style.left = 36;
            help.style.bottom = 28;
            overlay.Add(help);
            saved = HudStyle.Shadow(HudStyle.Label("", 18, HudStyle.Green, true));
            saved.style.position = Position.Absolute;
            saved.style.left = 36;
            saved.style.top = 28;
            overlay.Add(saved);
            hints = new HintBar(overlay);
            root.Add(overlay);
        }

        private HintBar hints;

        private void CreateVolume()
        {
            var go = new GameObject("PhotoVolume");
            volume = go.AddComponent<Volume>();
            volume.isGlobal = true;
            volume.priority = 20f;
            // El perfil está en Resources para que el efecto quede incluido en el build
            var asset = Resources.Load<VolumeProfile>("PhotoDof");
            volume.profile = asset != null ? Instantiate(asset) : ScriptableObject.CreateInstance<VolumeProfile>();
            if (!volume.profile.TryGet(out depth)) depth = volume.profile.Add<DepthOfField>();
            depth.active = true;
            depth.mode.Override(DepthOfFieldMode.Bokeh);
        }

        private void Update()
        {
            if (!Active) return;
            CarInput.PadBlockedFrame = Time.frameCount;
            Keyboard kb = Keyboard.current;
            Mouse mouse = Mouse.current;
            Gamepad pad = Gamepad.current;
            bool exit = kb != null && (kb.pKey.wasPressedThisFrame || kb.escapeKey.wasPressedThisFrame)
                || pad != null && pad.startButton.wasPressedThisFrame;
            if (exit && Time.frameCount != enteredFrame) { Exit(); return; }   // la P que entró no cuenta

            float dt = Time.unscaledDeltaTime;
            if (mouse != null)
            {
                if (mouse.leftButton.isPressed)
                {
                    Vector2 d = mouse.delta.ReadValue();
                    yaw += d.x * 0.25f;
                    pitch -= d.y * 0.2f;
                }
                distance -= mouse.scroll.ReadValue().y / 120f * 0.4f;
            }
            hints?.Show(new List<(PadButton, string)>
            {
                (PadButton.South, "Guardar foto"), (PadButton.East, "Salir"), (PadButton.Shoulders, "Focal"),
                (PadButton.Vertical, "Diafragma"), (PadButton.West, "Ayuda"),
            });
            if (pad != null)
            {
                if (pad.buttonEast.wasPressedThisFrame) { Exit(); return; }
                if (pad.buttonWest.wasPressedThisFrame) help.visible = !help.visible;
                if (pad.buttonSouth.wasPressedThisFrame && !capturing && Time.frameCount != enteredFrame) StartCoroutine(Capture());
                focal *= Mathf.Pow(2f, ((pad.rightShoulder.isPressed ? 1f : 0f) - (pad.leftShoulder.isPressed ? 1f : 0f)) * dt);
                aperture *= Mathf.Pow(2f, ((pad.dpad.up.isPressed ? 1f : 0f) - (pad.dpad.down.isPressed ? 1f : 0f)) * dt * 1.5f);
                Vector2 stick = pad.rightStick.ReadValue();
                yaw += stick.x * 90f * dt;
                pitch -= stick.y * 60f * dt;
                distance -= pad.leftStick.ReadValue().y * 4f * dt;
            }
            if (kb != null)
            {
                // Focal: Q/E. Diafragma: Z/X. Se multiplican para que el cambio se sienta parejo en todo el rango.
                focal *= Mathf.Pow(2f, ((kb.eKey.isPressed ? 1f : 0f) - (kb.qKey.isPressed ? 1f : 0f)) * dt);
                aperture *= Mathf.Pow(2f, ((kb.xKey.isPressed ? 1f : 0f) - (kb.zKey.isPressed ? 1f : 0f)) * dt * 1.5f);
                if (kb.hKey.wasPressedThisFrame) help.visible = !help.visible;
                if ((kb.enterKey.wasPressedThisFrame || kb.spaceKey.wasPressedThisFrame) && !capturing)
                    StartCoroutine(Capture());
            }
            Place();
        }

        private void Place()
        {
            focal = Mathf.Clamp(focal, 18f, 135f);
            aperture = Mathf.Clamp(aperture, 1.4f, 16f);
            distance = Mathf.Clamp(distance, MinDistance, MaxDistance);
            pitch = Mathf.Clamp(pitch, -3f, 75f);

            Vector3 pivot = Car.transform.position + Vector3.up * 0.6f;
            Quaternion look = Quaternion.Euler(pitch, yaw, 0f);
            Vector3 position = pivot - look * Vector3.forward * distance;
            position.y = Mathf.Max(position.y, Car.transform.position.y + 0.2f);   // no se mete bajo el piso
            cam.transform.SetPositionAndRotation(position, Quaternion.LookRotation(pivot - position));
            cam.fieldOfView = VerticalFov(focal);
            depth.focusDistance.Override(Vector3.Distance(position, pivot) - 0.5f);   // foco en el costado del auto que se ve
            depth.focalLength.Override(focal);
            depth.aperture.Override(aperture);

            help.text = string.Format(CultureInfo.InvariantCulture,
                "MODO FOTO   ·   {0:0} mm   ·   f/{1:0.0}\n"
                + "Arrastrar: orbitar   ·   Rueda: distancia   ·   Q/E: focal   ·   Z/X: diafragma\n"
                + "Enter: guardar foto   ·   H: ocultar ayuda   ·   P o Esc: salir", focal, aperture);
        }

        private IEnumerator Capture()
        {
            capturing = true;
            overlay.style.display = DisplayStyle.None;
            yield return null;   // un cuadro para que la ayuda desaparezca de la pantalla
            yield return new WaitForEndOfFrame();
            string message;
            try
            {
                Texture2D image = ScreenCapture.CaptureScreenshotAsTexture();
                Directory.CreateDirectory(Folder);
                string file = Path.Combine(Folder, $"foto_{System.DateTime.Now.ToString("yyyyMMdd_HHmmss_fff", CultureInfo.InvariantCulture)}.png");
                File.WriteAllBytes(file, image.EncodeToPNG());
                Destroy(image);
                LastFile = file;
                message = "Guardada en " + file;
            }
            catch (System.Exception e)
            {
                message = "No se pudo guardar: " + e.Message;
            }
            overlay.style.display = DisplayStyle.Flex;
            saved.text = message;
            capturing = false;
        }
    }
}
