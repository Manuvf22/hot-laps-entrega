using System;
using System.Collections.Generic;
using HotLaps.Vehicle;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UIElements;

namespace HotLaps.UI
{
    /// <summary>
    /// Pantalla "Piloto" del menú (bloque F): persona, casco, diseño, visera y colores, con el piloto girando al
    /// lado. Todo se guarda al tocarlo y vale para los dos autos.
    /// </summary>
    public sealed class PilotPanel
    {
        private const float TurnSpeed = 25f;                        // grados por segundo
        private const float ResumeAfter = 3f;                       // s sin tocarlo para volver a girar solo
        private const float DragDegrees = 0.45f, StickDegrees = 150f;   // grados por píxel y por segundo
        private const float PulseTime = 1.6f;                       // s que parpadea la pieza elegida
        private static readonly Vector2 ZoomViewport = new Vector2(0.86f, 0.55f);    // el torso, con el zoom puesto
        private static readonly Vector2 FeetViewport = new Vector2(0.86f, 0.12f);   // dónde se para, en la pantalla

        private sealed class ColorTarget
        {
            public string Name, Title;
            public Func<Color> Get;
            public Action<Color> Set;
            public bool Helmet;
            public VisualElement Row;
            public Label ColorName;
            public readonly List<(Color color, Button swatch, Label tick)> Swatches = new List<(Color, Button, Label)>();
        }

        private readonly ColorTarget[] targets =
        {
            new ColorTarget { Name = "pilot-helmet-0", Title = "Casco principal", Helmet = true,
                Get = () => PilotSettings.HelmetMain, Set = c => PilotSettings.HelmetMain = c },
            new ColorTarget { Name = "pilot-helmet-1", Title = "Casco secundario", Helmet = true,
                Get = () => PilotSettings.HelmetSecond, Set = c => PilotSettings.HelmetSecond = c },
            new ColorTarget { Name = "pilot-helmet-2", Title = "Casco detalle", Helmet = true,
                Get = () => PilotSettings.HelmetDetail, Set = c => PilotSettings.HelmetDetail = c },
            new ColorTarget { Name = "pilot-suit-0", Title = "Buzo principal",
                Get = () => PilotSettings.SuitMain, Set = c => PilotSettings.SuitMain = c },
            new ColorTarget { Name = "pilot-suit-1", Title = "Buzo secundario",
                Get = () => PilotSettings.SuitSecond, Set = c => PilotSettings.SuitSecond = c },
            new ColorTarget { Name = "pilot-suit-2", Title = "Buzo detalle",
                Get = () => PilotSettings.SuitDetail, Set = c => PilotSettings.SuitDetail = c },
            new ColorTarget { Name = "pilot-gloves", Title = "Guantes",
                Get = () => PilotSettings.Gloves, Set = c => PilotSettings.Gloves = c },
            new ColorTarget { Name = "pilot-boots", Title = "Botas",
                Get = () => PilotSettings.Boots, Set = c => PilotSettings.Boots = c },
        };

        public VisualElement Root { get; }
        private readonly Transform showcase;
        private VisualElement design;
        private Slider hue, saturation, brightness;
        private int picking;
        private GameObject stand;
        private PilotModel pilot;
        private bool dirty;
        private float angle = 180f;   // de frente a la cámara
        private float zoom, idle = ResumeAfter, pulse;
        private string highlighted;
        private Vector3 feet;
        private bool dragging;

        /// <summary>Giro de la vista previa (grados) y zoom 0–1.</summary>
        public float Angle => angle;
        public float Zoom => zoom;

        public bool Visible => Root.style.display == DisplayStyle.Flex;

        public PilotPanel(VisualElement parent, Transform showcase, Action onClose)
        {
            this.showcase = showcase;
            Root = new VisualElement { name = "menu-pilot" };
            Root.style.position = Position.Absolute;
            Root.style.left = 660;
            Root.style.top = 40;
            Root.style.width = 800;
            Root.style.display = DisplayStyle.None;
            parent.Add(Root);
            Root.Add(HudStyle.Header("Piloto", out _));
            VisualElement body = HudStyle.Box(new Color(0.05f, 0.05f, 0.06f, 0.95f), 20, 12);
            Root.Add(body);

            body.Add(Cycle("Piloto", "pilot-person", new[] { "Hombre", "Mujer" },
                () => PilotSettings.Female ? 1 : 0, i => PilotSettings.Female = i == 1));
            body.Add(Cycle("Casco", "pilot-helmet", PilotSettings.HelmetNames,
                () => PilotSettings.Helmet, i => { PilotSettings.Helmet = i; Refresh(); }));
            design = Cycle("Diseño del casco", "pilot-design", PilotSettings.DesignNames,
                () => PilotSettings.Design, i => PilotSettings.Design = i);
            body.Add(design);
            body.Add(Cycle("Visera", "pilot-visor", new[] { "Clara", "Oscura espejada" },
                () => PilotSettings.DarkVisor ? 1 : 0, i => PilotSettings.DarkVisor = i == 1));

            foreach (ColorTarget target in targets) body.Add(ColorRow(target));

            var titles = new string[targets.Length];
            for (int i = 0; i < titles.Length; i++) titles[i] = targets[i].Title;
            VisualElement picker = Cycle("Selector libre para", "pilot-picking", titles, () => picking,
                i => { picking = i; LoadSliders(); Pick(targets[i]); }, false);
            picker.style.marginTop = 10;
            body.Add(picker);
            body.Add(PickerSlider("Tono", "pilot-hue", out hue));
            body.Add(PickerSlider("Saturación", "pilot-saturation", out saturation));
            body.Add(PickerSlider("Brillo", "pilot-brightness", out brightness));

            Label hint = HudStyle.Caption("Girar: arrastrar o palanca derecha · Zoom: rueda o gatillos", 14, HudStyle.Dim);
            hint.style.marginTop = 4;
            body.Add(hint);

            Button close = HudStyle.FlatButton("Cerrar", onClose, "pilot-close");
            close.style.marginLeft = 0;
            close.style.marginTop = 10;
            body.Add(close);
        }

        public void Show()
        {
            Root.style.display = DisplayStyle.Flex;
            if (showcase != null) showcase.gameObject.SetActive(false);
            Refresh();
            dirty = true;
        }

        public void Hide()
        {
            if (!Visible) return;
            Root.style.display = DisplayStyle.None;
            if (showcase != null) showcase.gameObject.SetActive(true);
            Release();
        }

        /// <summary>Gira la vista previa; el modelo se rehace como mucho una vez por cuadro.</summary>
        public void Update(float deltaTime)
        {
            if (!Visible) return;
            if (dirty) Rebuild();
            ReadInput(deltaTime);
            idle += deltaTime;
            if (idle >= ResumeAfter) angle += TurnSpeed * deltaTime;
            pulse = Mathf.Max(0f, pulse - deltaTime);
            if (stand == null) return;
            stand.transform.rotation = Quaternion.Euler(0f, angle, 0f);
            Place();
            // Parpadeo amarillo: sin² da dos pulsos por segundo, y al terminar queda el color real
            float wave = pulse > 0f ? Mathf.Sin((PulseTime - pulse) * 2f * Mathf.PI) : 0f;
            pilot?.Highlight(highlighted, HudStyle.Yellow, 0.85f * wave * wave);
        }

        public void Rotate(float degrees)
        {
            angle += degrees;
            idle = 0f;
        }

        public void ZoomBy(float amount)
        {
            zoom = Mathf.Clamp01(zoom + amount);
            idle = 0f;
        }

        private void ReadInput(float deltaTime)
        {
            Gamepad pad = Gamepad.current;
            if (pad != null)
            {
                float turn = pad.rightStick.ReadValue().x;
                if (Mathf.Abs(turn) > 0.2f) Rotate(-turn * StickDegrees * deltaTime);
                float push = pad.rightTrigger.ReadValue() - pad.leftTrigger.ReadValue();
                if (Mathf.Abs(push) > 0.1f) ZoomBy(push * deltaTime);
            }
            Mouse mouse = Mouse.current;
            if (mouse == null || Root.panel == null) return;
            // Solo del lado del piloto: a la derecha del panel
            Vector2 screen = mouse.position.ReadValue();
            bool outside = RuntimePanelUtils.ScreenToPanel(Root.panel, new Vector2(screen.x, Screen.height - screen.y)).x
                > Root.worldBound.xMax;
            if (mouse.leftButton.wasPressedThisFrame) dragging = outside;
            if (!mouse.leftButton.isPressed) dragging = false;
            if (dragging) Rotate(-mouse.delta.ReadValue().x * DragDegrees);
            float wheel = mouse.scroll.ReadValue().y;
            if (outside && Mathf.Abs(wheel) > 0.01f) ZoomBy(Mathf.Sign(wheel) * 0.15f);
        }

        /// <summary>Con zoom el piloto se acerca a la cámara y el torso queda al centro de su lugar.</summary>
        private void Place()
        {
            Camera camera = Camera.main;
            if (camera == null) return;
            float height = Mathf.Lerp(0.9f, 1.45f, zoom);
            Vector3 focus = feet + Vector3.up * height;
            Vector3 at = camera.WorldToViewportPoint(focus);
            Vector2 where = Vector2.Lerp(at, ZoomViewport, zoom);
            float distance = Vector3.Distance(camera.transform.position, focus) * Mathf.Lerp(1f, 0.45f, zoom);
            stand.transform.position = camera.ViewportPointToRay(where).GetPoint(distance) - Vector3.up * height;
        }

        private void Pick(ColorTarget target)
        {
            highlighted = target.Name;
            pulse = PulseTime;
        }

        private void Release()
        {
            pilot?.Destroy();
            pilot = null;
            if (stand != null) UnityEngine.Object.Destroy(stand);
            stand = null;
        }

        private void Rebuild()
        {
            dirty = false;
            Release();
            Camera camera = Camera.main;
            if (camera == null) return;
            // Los pies en el piso, donde el rayo de la cámara por ese punto de la pantalla lo corta
            Ray ray = camera.ViewportPointToRay(new Vector3(FeetViewport.x, FeetViewport.y, 0f));
            if (!new Plane(Vector3.up, Vector3.zero).Raycast(ray, out float distance)) return;
            stand = new GameObject("PilotPreview");
            feet = ray.GetPoint(distance);
            stand.transform.position = feet;
            pilot = PilotModel.Create(stand.transform);
            stand.transform.rotation = Quaternion.Euler(0f, angle, 0f);
        }

        /// <summary>Marca el color elegido de cada fila y apaga lo que no vale con un casco réplica.</summary>
        private void Refresh()
        {
            bool replica = PilotSettings.IsReplica(PilotSettings.Helmet);
            design.SetEnabled(!replica);
            design.style.opacity = replica ? 0.35f : 1f;
            foreach (ColorTarget target in targets)
            {
                bool off = replica && target.Helmet;
                target.Row.SetEnabled(!off);
                target.Row.style.opacity = off ? 0.35f : 1f;
                Mark(target);
            }
            LoadSliders();
        }

        private void Apply(ColorTarget target, Color color)
        {
            target.Set(color);
            Mark(target);
            Pick(target);
            dirty = true;
        }

        /// <summary>La muestra elegida lleva borde grueso y tilde; al lado de la fila, el nombre del color.</summary>
        private static void Mark(ColorTarget target)
        {
            Color32 current = target.Get();
            target.ColorName.text = PilotSettings.ColorName(current);
            foreach ((Color color, Button swatch, Label tick) in target.Swatches)
            {
                Color32 c = color;
                bool chosen = c.r == current.r && c.g == current.g && c.b == current.b;
                HudStyle.Border(swatch, chosen ? 4 : 1, chosen ? Color.white : new Color(1f, 1f, 1f, 0.25f));
                tick.style.display = chosen ? DisplayStyle.Flex : DisplayStyle.None;
            }
        }

        private void LoadSliders()
        {
            if (hue == null) return;
            Color.RGBToHSV(targets[picking].Get(), out float h, out float s, out float v);
            hue.SetValueWithoutNotify(h * 100f);
            saturation.SetValueWithoutNotify(s * 100f);
            brightness.SetValueWithoutNotify(v * 100f);
        }

        private static VisualElement Line(string title)
        {
            VisualElement line = HudStyle.Row(Justify.SpaceBetween);
            line.style.marginBottom = 4;
            line.style.height = 34;
            Label label = HudStyle.Label(title, 18, HudStyle.Text);
            label.style.width = 180;
            line.Add(label);
            return line;
        }

        /// <summary>Fila "‹ valor ›": con el mouse por las flechas, con el mando izquierda y derecha.</summary>
        private VisualElement Cycle(string title, string name, string[] choices, Func<int> get, Action<int> set,
            bool rebuild = true)
        {
            VisualElement line = Line(title);
            VisualElement row = HudStyle.Row();
            row.name = name;
            line.Add(row);
            Label value = HudStyle.Label(choices[get()], 18, HudStyle.Yellow, true);
            value.style.width = 320;
            value.style.unityTextAlign = TextAnchor.MiddleCenter;
            void Step(int direction)
            {
                int next = (get() + direction + choices.Length) % choices.Length;
                set(next);
                value.text = choices[next];
                if (rebuild) dirty = true;
            }
            Button Arrow(string text, int direction, string suffix)
            {
                Button b = HudStyle.FlatButton(text, () => Step(direction), name + suffix);
                b.style.width = 48;
                b.style.height = 30;
                b.style.marginBottom = 0;
                return b;
            }
            row.Add(Arrow("‹", -1, "-prev"));
            row.Add(value);
            row.Add(Arrow("›", 1, "-next"));
            GamepadNavigator.SetValue(row, new NavValue { Step = (dir, _) => Step(dir == 0 ? 1 : dir) });
            return line;
        }

        private VisualElement ColorRow(ColorTarget target)
        {
            VisualElement line = Line(target.Title);
            target.Row = line;
            target.ColorName = HudStyle.Label("", 15, HudStyle.Yellow, true);
            target.ColorName.name = target.Name + "-name";
            target.ColorName.style.width = 110;
            line.Add(target.ColorName);
            line.RegisterCallback<PointerEnterEvent>(_ => Pick(target));
            VisualElement swatches = HudStyle.Row();
            swatches.name = target.Name;
            line.Add(swatches);
            var colors = new List<Color>();
            foreach (string html in PilotSettings.Palette)
            {
                ColorUtility.TryParseHtmlString(html, out Color color);
                int index = colors.Count;
                colors.Add(color);
                var swatch = new Button(() => { Apply(target, color); LoadSliders(); }) { name = $"{target.Name}-{index}" };
                swatch.style.width = swatch.style.height = 24;
                swatch.style.marginLeft = swatch.style.marginRight = 2;
                swatch.style.marginTop = swatch.style.marginBottom = 0;
                swatch.style.backgroundColor = color;
                HudStyle.Radius(swatch, 4);
                HudStyle.Border(swatch, 1, new Color(1f, 1f, 1f, 0.25f));
                // Tilde oscura sobre colores claros y blanca sobre oscuros
                Label tick = HudStyle.Label("✓", 16, color.grayscale > 0.55f ? Color.black : Color.white, true);
                tick.style.unityTextAlign = TextAnchor.MiddleCenter;
                tick.pickingMode = PickingMode.Ignore;
                swatch.Add(tick);
                swatch.style.justifyContent = Justify.Center;
                swatches.Add(swatch);
                target.Swatches.Add((color, swatch, tick));
            }
            swatches.RegisterCallback<FocusInEvent>(_ => Pick(target));
            GamepadNavigator.SetValue(swatches, new NavValue
            {
                Step = (dir, _) =>
                {
                    // Desde un color libre, el primer toque entra a la paleta
                    int at = colors.FindIndex(c => (Color32)c is Color32 a && (Color32)target.Get() is Color32 b
                        && a.r == b.r && a.g == b.g && a.b == b.b);
                    int step = dir == 0 ? 1 : dir;
                    Apply(target, colors[at < 0 ? 0 : (at + step + colors.Count) % colors.Count]);
                    LoadSliders();
                }
            });
            return line;
        }

        private VisualElement PickerSlider(string title, string name, out Slider slider)
        {
            VisualElement line = Line(title);
            var s = new Slider(0f, 100f) { name = name };
            s.style.width = 470;
            s.style.marginTop = 10;
            line.Add(s);
            s.RegisterValueChangedCallback(_ =>
            {
                Apply(targets[picking], Color.HSVToRGB(hue.value / 100f, saturation.value / 100f, brightness.value / 100f));
            });
            GamepadNavigator.SetValue(s, new NavValue
            {
                Step = (dir, speed) => s.value = Mathf.Clamp(s.value + dir * Mathf.Max(2f, Mathf.Round(speed)), 0f, 100f)
            });
            s.RegisterCallback<GeometryChangedEvent>(_ => HudStyle.StyleSlider(s));
            slider = s;
            return line;
        }
    }
}
