using HotLaps.Track;
using HotLaps.Vehicle;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UIElements;

namespace HotLaps.UI
{
    /// <summary>
    /// Pausa (Fase 9c): Esc congela el juego (Time.timeScale = 0) y muestra Reanudar, Reiniciar vuelta, Boxes,
    /// Fantasma y Menú principal. Los botones que no aplican a la escena (sin boxes o sin fantasma) no aparecen.
    /// </summary>
    [RequireComponent(typeof(UIDocument))]
    public sealed class PauseMenu : MonoBehaviour
    {
        public CarController Car;

        public bool Paused { get; private set; }

        /// <summary>Hay una pausa abierta: las otras pantallas dejan de usar el mando.</summary>
        public static bool IsPaused { get; private set; }

        public GamepadNavigator Navigator => navigator;

        private VisualElement overlay;
        private Button ghostButton;
        private Pits pits;
        private GhostCar ghost;
        private LapReplay replay;
        private Button replayButton;
        private float previousTimeScale = 1f;

        private void OnEnable()
        {
            if (Car == null) Car = FindFirstObjectByType<CarController>();
            pits = FindFirstObjectByType<Pits>();
            ghost = FindFirstObjectByType<GhostCar>();
            replay = FindFirstObjectByType<LapReplay>();
            Build(GetComponent<UIDocument>().rootVisualElement);
            photo = GetComponent<PhotoMode>();
            if (photo == null) photo = gameObject.AddComponent<PhotoMode>();
            photo.Car = Car;
            navigator = new GamepadNavigator(GetComponent<UIDocument>().rootVisualElement);
        }

        private void OnDisable()
        {
            if (Paused) Resume();
        }

        private void Build(VisualElement root)
        {
            root.Clear();
            HudStyle.ApplyFont(root);
            root.style.position = Position.Absolute;
            root.style.left = root.style.right = root.style.top = root.style.bottom = 0;
            root.pickingMode = PickingMode.Ignore;

            overlay = new VisualElement { name = "pause-overlay" };
            overlay.style.position = Position.Absolute;
            overlay.style.left = overlay.style.right = overlay.style.top = overlay.style.bottom = 0;
            overlay.style.backgroundColor = new Color(0f, 0f, 0f, 0.85f);
            overlay.style.alignItems = Align.Center;
            overlay.style.justifyContent = Justify.Center;
            overlay.style.display = DisplayStyle.None;
            root.Add(overlay);

            var panel = new VisualElement();
            panel.style.width = 460;
            overlay.Add(panel);
            VisualElement header = HudStyle.Header("Pausa", out _);
            panel.Add(header);
            VisualElement body = HudStyle.Box(HudStyle.Panel, 18, 16);
            panel.Add(body);

            body.Add(Item("Reanudar", Resume, "pause-resume", true));
            if (pits != null)
            {
                body.Add(Item("Reiniciar vuelta", RestartLap, "pause-restart", false));
                body.Add(Item("Boxes", GoToPits, "pause-pits", false));
            }
            if (ghost != null)
            {
                ghostButton = Item("", ToggleGhost, "pause-ghost", false);
                body.Add(ghostButton);
            }
            if (replay != null)
            {
                replayButton = Item("Repetición última vuelta", PlayReplay, "pause-replay", false);
                body.Add(replayButton);
            }
            body.Add(Item("Modo foto (P)", EnterPhoto, "pause-photo", false));
            body.Add(Item("Menú principal", () => SceneSwitcher.Load(SceneSwitcher.MenuScene), "pause-menu", false));
            Label hint = HudStyle.Caption(replay != null ? "Esc reanuda · G fantasma · la repetición aparece al completar una vuelta"
                : "Esc reanuda", 16);
            hint.style.whiteSpace = WhiteSpace.Normal;
            hint.style.marginTop = 8;
            body.Add(hint);
        }

        private static Button Item(string text, System.Action onClick, string name, bool primary)
        {
            Button b = HudStyle.FlatButton(text, onClick, name);
            b.style.marginLeft = b.style.marginRight = 0;
            b.style.marginBottom = 8;
            b.style.height = 52;
            b.style.fontSize = 22;
            if (primary)
            {
                b.style.backgroundColor = HudStyle.Accent;
                b.style.borderBottomColor = HudStyle.Accent;
            }
            return b;
        }

        private void Update()
        {
            Keyboard kb = Keyboard.current;
            Gamepad pad = Gamepad.current;
            // Modo foto (D15): mientras está abierto maneja sus teclas y la pausa se esconde
            if (PhotoMode.Active || PhotoMode.ExitFrame == Time.frameCount)
            {
                if (!PhotoMode.Active && Paused) overlay.style.display = DisplayStyle.Flex;
                navigator?.Tick(null);
                return;
            }
            navigator?.Tick(Paused
                ? new NavScreen { Key = "pause", Scope = overlay, Back = Resume, BackHint = "Reanudar", StartHint = "Reanudar" }
                : (NavScreen?)null);
            if (Paused)
            {
                if (kb != null && kb.pKey.wasPressedThisFrame) { EnterPhoto(); return; }
            }
            bool key = kb != null && kb.escapeKey.wasPressedThisFrame || pad != null && pad.startButton.wasPressedThisFrame;
            if (!key || LapReplay.Active || LapReplay.StopFrame == Time.frameCount) return;
            if (Paused) Resume(); else Pause();
        }

        private GamepadNavigator navigator;
        private PhotoMode photo;

        public void EnterPhoto()
        {
            overlay.style.display = DisplayStyle.None;
            photo.Enter(GetComponent<UIDocument>().rootVisualElement);
            if (!PhotoMode.Active) overlay.style.display = DisplayStyle.Flex;
        }

        public void Pause()
        {
            if (Paused) return;
            Paused = IsPaused = true;
            previousTimeScale = Time.timeScale > 0f ? Time.timeScale : 1f;
            Time.timeScale = 0f;
            AudioListener.pause = true;
            RefreshGhostLabel();
            if (replayButton != null) replayButton.style.display = replay.CanPlay ? DisplayStyle.Flex : DisplayStyle.None;
            overlay.style.display = DisplayStyle.Flex;
        }

        public void Resume()
        {
            if (!Paused) return;
            Paused = IsPaused = false;
            Time.timeScale = previousTimeScale;
            AudioListener.pause = false;
            if (Car != null && Car.Input != null)
            {
                Car.Input.Consume();   // lo que se tocó en pausa no cuenta
                Car.Input.ConsumeOrbit();
            }
            overlay.style.display = DisplayStyle.None;
        }

        /// <summary>Igual que Retroceso: vuelta lanzada desde la recta previa a la meta.</summary>
        private void RestartLap()
        {
            Resume();
            if (pits.InPits) pits.Exit();
            var session = FindFirstObjectByType<TrackSession>();
            if (session != null) session.RestartFlyingLap();
        }

        private void PlayReplay()
        {
            Resume();
            replay.Play();
        }

        private void GoToPits()
        {
            Resume();
            pits.Enter();
        }

        private void ToggleGhost()
        {
            ghost.Visible = !ghost.Visible;
            RefreshGhostLabel();
        }

        private void RefreshGhostLabel()
        {
            if (ghostButton != null) ghostButton.text = ghost.Visible ? "FANTASMA: SÍ" : "FANTASMA: NO";
        }
    }
}
