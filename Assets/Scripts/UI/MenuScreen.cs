using HotLaps.Logging;
using HotLaps.Vehicle;
using UnityEngine;
using UnityEngine.UIElements;

namespace HotLaps.UI
{
    /// <summary>Menú inicial (Fase 9b): el auto girando en una plataforma y los botones de las escenas.</summary>
    [RequireComponent(typeof(UIDocument))]
    public sealed class MenuScreen : MonoBehaviour
    {
        public Transform Showcase;
        public float TurnSpeed = 12f;   // grados por segundo de la plataforma

        private void OnEnable()
        {
            ShowcaseCar(GameSettings.CarId);
            VisualElement root = GetComponent<UIDocument>().rootVisualElement;
            root.Clear();
            HudStyle.ApplyFont(root);
            root.style.position = Position.Absolute;
            root.style.left = root.style.right = root.style.top = root.style.bottom = 0;
            root.pickingMode = PickingMode.Ignore;

            // Columna izquierda oscura, como la placa de presentación de una transmisión
            var column = new VisualElement();
            column.style.position = Position.Absolute;
            column.style.left = column.style.top = column.style.bottom = 0;
            column.style.width = 620;
            column.style.backgroundColor = new Color(0.03f, 0.03f, 0.04f, 0.92f);
            column.style.paddingLeft = 72;
            column.style.paddingRight = 48;
            column.style.justifyContent = Justify.Center;
            root.Add(column);

            VisualElement titleRow = HudStyle.Row(Justify.FlexStart, Align.Stretch);
            column.Add(titleRow);
            VisualElement mark = HudStyle.Box(HudStyle.Accent);
            mark.style.width = 12;
            mark.style.marginRight = 20;
            titleRow.Add(mark);
            var titles = new VisualElement();
            titleRow.Add(titles);
            Label hot = HudStyle.Label("HOT LAPS", 84, HudStyle.Text, true);
            hot.style.letterSpacing = 4f;
            titles.Add(hot);
            Label sub = HudStyle.Caption("Simulador de vueltas rápidas", 20, HudStyle.Dim);
            sub.style.marginTop = 6;
            titles.Add(sub);

            var buttons = new VisualElement { name = "menu-buttons" };
            buttons.style.marginTop = 56;
            column.Add(buttons);
            buttons.Add(MenuButton("Jugar", "Elegí el auto y el circuito", ShowCars, true));
            buttons.Add(MenuButton("Validación", "0–100 y velocidad máxima contra el auto real", () => SceneSwitcher.Load(SceneSwitcher.ValidationScene), false));
            buttons.Add(MenuButton("Controles", "Teclado y mando", ShowControls, false));
            buttons.Add(MenuButton("Tiempos", "Mejores vueltas guardadas con su setup", ShowTimes, false));
            buttons.Add(MenuButton("Opciones", "Sonido, dirección, unidades y gráficos", ShowOptions, false));
            buttons.Add(MenuButton("Piloto", "Casco, buzo y guantes", ShowPilot, false));
            buttons.Add(MenuButton("Salir", "Cerrar el simulador", Application.Quit, false));

            Label foot = HudStyle.Caption("En pista: Esc pausa · F1 circuito · F2 validación", 16);
            foot.style.position = Position.Absolute;
            foot.style.left = 72;
            foot.style.bottom = 36;
            column.Add(foot);
            Label credit = HudStyle.Caption($"Proyecto Final de Simuladores · UAI · v{Application.version}", 16);
            credit.name = "menu-version";
            credit.style.position = Position.Absolute;
            credit.style.right = 36;
            credit.style.bottom = 58;
            root.Add(credit);

            BuildControls(root);
            BuildOptions(root);
            BuildTimes(root);
            BuildCars(root);
            BuildTracks(root);
            pilotPanel = new PilotPanel(root, Showcase, HideAll);
            menuColumn = column;
            BuildWelcome(root);
            navigator = new GamepadNavigator(root);
            if (GameSettings.ShowWelcome) ShowWelcome();
        }

        private GamepadNavigator navigator;
        private PilotPanel pilotPanel;

        /// <summary>Abre una pantalla por nombre: cars, tracks, controls, options, times, pilot, welcome o home. La usa la prueba del build.</summary>
        public void Open(string screen)
        {
            switch (screen)
            {
                case "cars": ShowCars(); break;
                case "tracks": RefreshTracks(); ShowTracks(); break;
                case "controls": ShowControls(); break;
                case "options": ShowOptions(); break;
                case "times": ShowTimes(); break;
                case "pilot": ShowPilot(); break;
                case "welcome": ShowWelcome(); break;
                default: HideAll(); break;
            }
        }

        private VisualElement menuColumn;

        /// <summary>La pantalla a la vista: de los circuitos B vuelve al auto; de cualquier otro panel, al menú.</summary>
        private NavScreen CurrentScreen()
        {
            if (Visible(welcomePanel)) return new NavScreen { Key = "menu-welcome", Scope = welcomePanel, Back = CloseWelcome };
            if (pilotPanel != null && pilotPanel.Visible)
                return new NavScreen { Key = "menu-pilot", Scope = pilotPanel.Root, Back = HideAll };
            if (Visible(tracksPanel)) return new NavScreen { Key = "menu-tracks", Scope = tracksPanel, Back = ShowCars };
            if (Visible(carsPanel)) return new NavScreen { Key = "menu-cars", Scope = carsPanel, Back = HideAll };
            if (Visible(controlsPanel))
                return new NavScreen { Key = "menu-controls", Scope = controlsPanel, Back = HideAll, Tab = _ => ShowList(!keyboardList) };
            if (Visible(optionsPanel)) return new NavScreen { Key = "menu-options", Scope = optionsPanel, Back = HideAll };
            if (Visible(timesPanel)) return new NavScreen { Key = "menu-times", Scope = timesPanel, Back = HideAll };
            return new NavScreen { Key = "menu-home", Scope = menuColumn };
        }

        private static bool Visible(VisualElement panel) => panel != null && panel.style.display == DisplayStyle.Flex;

        public GamepadNavigator Navigator => navigator;

        /// <summary>Cierra todos los paneles de la derecha.</summary>
        private void HideAll()
        {
            HideControls();
            HideOptions();
            HideTimes();
            if (welcomePanel != null) welcomePanel.style.display = DisplayStyle.None;
            pilotPanel?.Hide();
            if (carsPanel != null) carsPanel.style.display = DisplayStyle.None;
            if (tracksPanel != null) tracksPanel.style.display = DisplayStyle.None;
        }

        // ---------- Bienvenida (primer arranque) ----------

        private VisualElement welcomePanel, welcomeBody;

        private void BuildWelcome(VisualElement root)
        {
            welcomePanel = new VisualElement { name = "menu-welcome" };
            welcomePanel.style.position = Position.Absolute;
            welcomePanel.style.left = welcomePanel.style.right = welcomePanel.style.top = welcomePanel.style.bottom = 0;
            welcomePanel.style.backgroundColor = new Color(0f, 0f, 0f, 0.8f);
            welcomePanel.style.alignItems = Align.Center;
            welcomePanel.style.justifyContent = Justify.Center;
            welcomePanel.style.display = DisplayStyle.None;
            root.Add(welcomePanel);
            var card = new VisualElement();
            card.style.width = 860;
            welcomePanel.Add(card);
            card.Add(HudStyle.Header("Bienvenido a Hot Laps", out _));
            welcomeBody = HudStyle.Box(new Color(0.05f, 0.05f, 0.06f, 0.98f), 28, 20);
            card.Add(welcomeBody);
        }

        private void ShowWelcome()
        {
            HideAll();
            welcomeBody.Clear();
            bool pad = UnityEngine.InputSystem.Gamepad.current != null;
            void Text(string text, int size, Color color, float top = 0f)
            {
                Label label = HudStyle.Label(text, size, color);
                label.style.whiteSpace = WhiteSpace.Normal;
                label.style.marginTop = top;
                welcomeBody.Add(label);
            }
            Text(pad ? "Mando detectado: podés usarlo en todos los menús y para manejar."
                : "No hay mando conectado: se juega con el teclado (el mando se puede enchufar cuando quieras).", 20, HudStyle.Yellow);
            foreach ((string action, string keyboard, string gamepad) in new[]
                     {
                         ("Acelerar y frenar", "W / S", "gatillos derecho e izquierdo"),
                         ("Doblar", "A / D", "stick izquierdo"),
                         ("Cambiar de marcha", "E / Q (T: automática)", "B / X"),
                         ("Cambiar de cámara / mirar atrás", "C / B", "Y / LB"),
                         ("Pausa", "Esc", "Start"),
                     })
            {
                VisualElement row = HudStyle.Row(Justify.SpaceBetween);
                row.style.backgroundColor = HudStyle.Strip;
                row.style.paddingLeft = row.style.paddingRight = 10;
                row.style.height = 38;
                row.style.marginTop = 4;
                row.Add(HudStyle.Label(action, 19, HudStyle.Text));
                row.Add(HudStyle.Label(pad ? gamepad : keyboard, 19, HudStyle.Text, true));
                welcomeBody.Add(row);
            }
            Text("Para salir a pista: Jugar, elegí auto y circuito, ajustá el setup en boxes y tocá «Salir a pista».",
                20, HudStyle.Text, 16);
            Text("La calidad gráfica arranca en Media y se cambia en Opciones → Calidad gráfica.", 20, HudStyle.Text, 8);
            Button close = HudStyle.FlatButton("Entendido", CloseWelcome, "welcome-close");
            close.style.marginLeft = 0;
            close.style.marginTop = 18;
            welcomeBody.Add(close);
            welcomePanel.style.display = DisplayStyle.Flex;
        }

        private void CloseWelcome()
        {
            GameSettings.ShowWelcome = false;
            welcomePanel.style.display = DisplayStyle.None;
        }

        private void ShowPilot()
        {
            HideAll();
            pilotPanel.Show();
        }

        // ---------- Elegir auto y circuito (Fase 9f) ----------

        private VisualElement carsPanel, tracksPanel;

        private VisualElement SelectPanel(VisualElement root, string name, string title, out VisualElement cards)
        {
            var panel = new VisualElement { name = name };
            panel.style.position = Position.Absolute;
            panel.style.left = 680;
            panel.style.right = 60;
            panel.style.top = 90;
            panel.style.display = DisplayStyle.None;
            root.Add(panel);
            Label head = HudStyle.Label(title, 40, HudStyle.Text, true);
            head.style.marginBottom = 18;
            panel.Add(head);
            cards = HudStyle.Row(Justify.FlexStart, Align.FlexStart);
            cards.style.flexWrap = Wrap.Wrap;
            panel.Add(cards);
            return panel;
        }

        /// <summary>Tarjeta con foto arriba (o el dibujo que se pase) y renglones de datos abajo; toda la tarjeta es el botón.</summary>
        private static Button SelectCard(string name, string title, Texture2D photo, VisualElement drawing,
            string[] lines, System.Action onClick)
        {
            var card = new Button(onClick) { name = name };
            card.style.width = 470;
            card.style.marginLeft = 0;
            card.style.marginRight = 24;
            card.style.marginBottom = 24;
            card.style.paddingLeft = card.style.paddingRight = card.style.paddingTop = card.style.paddingBottom = 0;
            card.style.flexDirection = FlexDirection.Column;
            card.style.alignItems = Align.Stretch;
            card.style.backgroundColor = new Color(0.05f, 0.05f, 0.06f, 0.95f);
            HudStyle.Radius(card, 6);
            HudStyle.Border(card, 2, new Color(1f, 1f, 1f, 0.08f));
            card.style.overflow = Overflow.Hidden;
            card.style.unityTextAlign = TextAnchor.MiddleLeft;

            var picture = new VisualElement { pickingMode = PickingMode.Ignore };
            picture.style.height = 250;
            picture.style.backgroundColor = new Color(0.12f, 0.13f, 0.15f);
            if (photo != null)
            {
                picture.style.backgroundImage = new StyleBackground(photo);
                picture.style.backgroundSize = BackgroundPropertyHelper.ConvertScaleModeToBackgroundSize(ScaleMode.ScaleAndCrop);
                picture.style.backgroundPositionX = BackgroundPropertyHelper.ConvertScaleModeToBackgroundPosition(ScaleMode.ScaleAndCrop);
                picture.style.backgroundPositionY = BackgroundPropertyHelper.ConvertScaleModeToBackgroundPosition(ScaleMode.ScaleAndCrop);
            }
            card.Add(picture);
            if (drawing != null)
            {
                // El trazado sobre la foto, abajo a la derecha, con un velo oscuro para que se lea.
                var veil = new VisualElement { pickingMode = PickingMode.Ignore };
                veil.style.position = Position.Absolute;
                veil.style.right = 10;
                veil.style.bottom = 10;
                veil.style.width = 190;
                veil.style.height = 150;
                veil.style.backgroundColor = new Color(0f, 0f, 0f, 0.55f);
                HudStyle.Radius(veil, 6);
                picture.Add(veil);
                drawing.style.position = Position.Absolute;
                drawing.style.left = drawing.style.right = drawing.style.top = drawing.style.bottom = 0;
                veil.Add(drawing);
            }

            var info = new VisualElement { pickingMode = PickingMode.Ignore };
            info.style.paddingLeft = info.style.paddingRight = 20;
            info.style.paddingTop = 14;
            info.style.paddingBottom = 16;
            card.Add(info);
            info.Add(HudStyle.Label(title, 28, HudStyle.Text, true));
            foreach (string line in lines)
            {
                Label l = HudStyle.Label(line, 18, HudStyle.Dim);
                l.style.marginTop = 4;
                info.Add(l);
            }
            return card;
        }

        private void BuildCars(VisualElement root)
        {
            carsPanel = SelectPanel(root, "menu-cars", "Elegí el auto", out VisualElement cards);
            foreach (Physics.CarData car in Physics.CarData.All)
            {
                // Potencia máxima P = T(rpm)·ω, con ω = rpm·2π/60, recorriendo la curva de par del auto cada 50 rpm.
                float peakW = 0f, peakRpm = 0f;
                for (float rpm = 1000f; rpm <= car.RedlineRpm; rpm += 50f)
                {
                    float w = car.FullLoadTorque(rpm) * rpm * 2f * Mathf.PI / 60f;
                    if (w > peakW) { peakW = w; peakRpm = rpm; }
                }
                float hp = peakW / 745.7f;
                Physics.CarData chosen = car;
                cards.Add(SelectCard("car-" + car.Id, car.DisplayName, Resources.Load<Texture2D>("Covers/" + car.Id), null, new[]
                {
                    $"{hp:0} hp a {peakRpm:0} rpm  ·  {car.Mass:0} kg",
                    $"{car.Mass / hp:0.0} kg/hp  ·  {car.Drivetrain}",
                }, () => { GameSettings.CarId = chosen.Id; ShowcaseCar(chosen.Id); RefreshTracks(); ShowTracks(); }));
            }
            Button back = HudStyle.FlatButton("Volver", HideAll, "cars-back");
            back.style.marginLeft = 0;
            back.style.alignSelf = Align.FlexStart;
            carsPanel.Add(back);
        }

        private VisualElement tracksRoot;

        /// <summary>Rehace las tarjetas de circuito: la mejor vuelta es la del auto elegido (Fase 9i).</summary>
        private void RefreshTracks()
        {
            tracksPanel?.RemoveFromHierarchy();
            BuildTracks(tracksRoot);
        }

        private void BuildTracks(VisualElement root)
        {
            tracksRoot = root;
            tracksPanel = SelectPanel(root, "menu-tracks", "Elegí el circuito · " + Physics.CarSpecs.Current.DisplayName, out VisualElement cards);
            foreach (string id in Track.TrackCatalog.Ids)
            {
                if (!Track.TrackCatalog.Exists(id)) continue;
                Track.TrackDefinition def = Track.TrackCatalog.Get(id);
                var map = new TrackMap();
                map.SetPath(def.Path, def.FinishDistance);
                LapHistory history = LapHistory.Load(LapHistory.PathFor(id));
                float best = float.PositiveInfinity;
                foreach (LapHistoryEntry e in history.Laps) best = Mathf.Min(best, e.Time);
                string target = id;
                cards.Add(SelectCard("track-" + id, def.Name, Resources.Load<Texture2D>("Covers/" + id), map, new[]
                {
                    $"{def.Path.Length / 1000f:0.00} km  ·  {CornerCount(def)} curvas".Replace(',', '.'),
                    float.IsInfinity(best) ? "Mejor vuelta: todavía no hay" : "Mejor vuelta: " + FormatLap(best),
                }, () => SceneSwitcher.Load(Track.TrackCatalog.SceneName(target))));
            }
            VisualElement buttons = HudStyle.Row();
            tracksPanel.Add(buttons);
            Button back = HudStyle.FlatButton("Volver", ShowCars, "tracks-back");
            back.style.marginLeft = 0;
            buttons.Add(back);
        }

        /// <summary>
        /// Curvas del circuito: si tiene las curvas numeradas del real (T2, T3…; la T1 es la curva rápida de la
        /// recta), se cuentan esas; si no, las que obligan a frenar más de 12 km/h según la trazada recomendada.
        /// </summary>
        private static int CornerCount(Track.TrackDefinition def)
        {
            int numbered = 0;
            foreach (string name in def.Landmarks.Keys)
                if (System.Text.RegularExpressions.Regex.IsMatch(name, "^T[0-9]+$")) numbered++;
            if (numbered > 0) return numbered + (def.Landmarks.ContainsKey("T1") ? 0 : 1);
            var k = new float[def.Path.Count];
            for (int i = 0; i < k.Length; i++) k[i] = def.Path.Curvature(i);
            return new Physics.RacingLine(k, def.Path.Step).CountCorners(12f / 3.6f);
        }

        private void ShowCars()
        {
            HideAll();
            carsPanel.style.display = DisplayStyle.Flex;
        }

        private void ShowTracks()
        {
            HideAll();
            tracksPanel.style.display = DisplayStyle.Flex;
        }

        // Acción → tecla. Tienen que coincidir con CarInput, Pits, CameraRig, CarHud, GhostCar, PauseMenu y PhotoMode.
        private static readonly (string group, string action, string key)[] KeyboardControls =
        {
            ("Manejo", "Acelerar", "W"),
            ("Manejo", "Frenar", "S"),
            ("Manejo", "Doblar", "A / D"),
            ("Manejo", "Freno de mano", "Espacio"),
            ("Manejo", "Subir / bajar marcha", "E / Q"),
            ("Manejo", "Caja automática / manual", "T"),
            ("Manejo", "Volver a la pista", "R"),
            ("Manejo", "Faros", "L"),
            ("Cámara", "Cambiar cámara", "C"),
            ("Cámara", "Mirar atrás (mantener)", "B"),
            ("Cámara", "Espejo virtual", "V"),
            ("Cámara", "Cámara libre: girar / acercar", "Mouse / Rueda"),
            ("Sesión", "Ir a boxes", "Tab"),
            ("Sesión", "Reiniciar la vuelta (lanzada)", "Retroceso"),
            ("Sesión", "Modo foto (en pausa)", "P"),
            ("Sesión", "Pausa", "Esc"),
            ("Sesión", "Fantasma", "G"),
            ("Sesión", "Ocultar HUD", "H"),
            ("Sesión", "Datos de física", "F3"),
            ("Sesión", "Cerrar aviso de vuelta", "Enter"),
            ("Sesión", "Circuito propio / Validación", "F1 / F2"),
        };

        private static readonly (string group, string action, string key)[] GamepadControls =
        {
            ("Manejo", "Acelerar", "RT"),
            ("Manejo", "Frenar", "LT"),
            ("Manejo", "Doblar", "Stick izq."),
            ("Manejo", "Freno de mano", "A"),
            ("Manejo", "Subir / bajar marcha", "B / X"),
            ("Manejo", "Volver a la pista", "View"),
            ("Cámara", "Cambiar cámara", "Y"),
            ("Cámara", "Mirar atrás (mantener)", "LB"),
            ("Cámara", "Cámara libre: girar", "Stick der."),
            ("Sesión", "Ir a boxes", "Cruz abajo"),
            ("Sesión", "Reiniciar la vuelta (lanzada)", "Cruz arriba"),
            ("Sesión", "Pausa", "Menu"),
        };

        private VisualElement controlsPanel, controlsList;
        private Button keyboardTab, gamepadTab;

        /// <summary>Panel de controles a la derecha de la columna del menú, con pestañas Teclado y Mando.</summary>
        private void BuildControls(VisualElement root)
        {
            controlsPanel = new VisualElement { name = "menu-controls" };
            controlsPanel.style.position = Position.Absolute;
            controlsPanel.style.left = 660;
            controlsPanel.style.top = 90;
            controlsPanel.style.bottom = 90;
            controlsPanel.style.width = 700;
            controlsPanel.style.display = DisplayStyle.None;
            root.Add(controlsPanel);

            VisualElement header = HudStyle.Header("Controles", out _);
            controlsPanel.Add(header);
            VisualElement body = HudStyle.Box(new Color(0.05f, 0.05f, 0.06f, 0.95f), 20, 16);
            body.style.flexGrow = 1;
            controlsPanel.Add(body);

            VisualElement tabs = HudStyle.Row();
            tabs.style.marginBottom = 12;
            body.Add(tabs);
            keyboardTab = HudStyle.FlatButton("Teclado", () => ShowList(true), "controls-keyboard");
            gamepadTab = HudStyle.FlatButton("Mando", () => ShowList(false), "controls-gamepad");
            foreach (Button b in new[] { keyboardTab, gamepadTab })
            {
                b.style.flexGrow = 1;
                b.style.marginLeft = 0;
                b.style.marginRight = 6;
                tabs.Add(b);
            }

            var scroll = new ScrollView(ScrollViewMode.Vertical);
            scroll.style.flexGrow = 1;
            body.Add(scroll);
            controlsList = scroll.contentContainer;

            Label later = HudStyle.Caption("Volante y teclas personalizables: próximamente", 16);
            later.style.marginTop = 10;
            body.Add(later);

            Button close = HudStyle.FlatButton("Cerrar", HideControls, "controls-close");
            close.style.marginLeft = 0;
            close.style.marginTop = 10;
            body.Add(close);
        }

        private bool keyboardList = true;

        private void ShowList(bool keyboard)
        {
            keyboardList = keyboard;
            controlsList.Clear();
            string group = null;
            foreach ((string g, string action, string key) in keyboard ? KeyboardControls : GamepadControls)
            {
                if (g != group)
                {
                    group = g;
                    Label caption = HudStyle.Caption(g, 16, HudStyle.Accent);
                    caption.style.marginTop = controlsList.childCount == 0 ? 0 : 12;
                    caption.style.marginBottom = 4;
                    controlsList.Add(caption);
                }
                VisualElement row = HudStyle.Row(Justify.SpaceBetween);
                row.style.height = 38;
                row.style.paddingLeft = 10;
                row.style.paddingRight = 6;
                row.style.marginBottom = 2;
                row.style.backgroundColor = HudStyle.Strip;
                row.Add(HudStyle.Label(action, 19, HudStyle.Text));
                Label cap = HudStyle.Label(key, 17, Color.black, true);
                cap.style.backgroundColor = new Color(0.9f, 0.9f, 0.92f);
                cap.style.paddingLeft = cap.style.paddingRight = 10;
                cap.style.paddingTop = cap.style.paddingBottom = 2;
                cap.style.minWidth = 44;
                cap.style.unityTextAlign = TextAnchor.MiddleCenter;
                row.Add(cap);
                controlsList.Add(row);
            }
            keyboardTab.style.backgroundColor = keyboard ? HudStyle.Accent : HudStyle.Strip;
            gamepadTab.style.backgroundColor = keyboard ? HudStyle.Strip : HudStyle.Accent;
        }

        private void ShowControls()
        {
            HideAll();
            ShowList(true);
            controlsPanel.style.display = DisplayStyle.Flex;
        }

        private void HideControls() => controlsPanel.style.display = DisplayStyle.None;

        // ---------- Opciones (Fase 9d) ----------

        private VisualElement optionsPanel;

        private void BuildOptions(VisualElement root)
        {
            optionsPanel = new VisualElement { name = "menu-options" };
            optionsPanel.style.position = Position.Absolute;
            optionsPanel.style.left = 660;
            optionsPanel.style.top = 12;
            optionsPanel.style.width = 700;
            optionsPanel.style.display = DisplayStyle.None;
            root.Add(optionsPanel);

            optionsPanel.Add(HudStyle.Header("Opciones", out _));
            VisualElement body = HudStyle.Box(new Color(0.05f, 0.05f, 0.06f, 0.95f), 20, 16);
            optionsPanel.Add(body);

            body.Add(SliderOption("Volumen del motor", "options-volume", 0f, 100f, GameSettings.EngineVolume * 100f,
                v => GameSettings.EngineVolume = v / 100f, v => $"{v:0} %", 50f));
            body.Add(ChoiceOption("Sonido del motor", "options-engine", GameSettings.EngineSoundNames, GameSettings.EngineSound,
                i => GameSettings.EngineSound = i, GameSettings.DefaultEngineSound));
            body.Add(SliderOption("Sensibilidad de la dirección (teclado)", "options-steer", 50f, 150f,
                GameSettings.SteerSensitivity * 100f, v => GameSettings.SteerSensitivity = v / 100f, v => $"{v:0} %", 100f));
            body.Add(ChoiceOption("Velocidad", "options-units", new[] { "km/h", "mph" }, GameSettings.UseMph ? 1 : 0,
                i => GameSettings.UseMph = i == 1, 0));
            body.Add(ChoiceOption("Calidad gráfica", "options-quality", GameSettings.QualityNames, GameSettings.Quality,
                i => GameSettings.Quality = i, 1));
            body.Add(SliderOption("Movimiento de cabeza (cabina)", "options-head", 0f, 100f, GameSettings.HeadMotion * 100f,
                v => GameSettings.HeadMotion = v / 100f, v => v < 0.5f ? "apagado" : $"{v:0} %", 100f));
            body.Add(SliderOption("Campo de visión en cabina (por auto)", "options-fov", GameSettings.MinFov, GameSettings.MaxFov,
                GameSettings.CockpitFov, v => GameSettings.CockpitFov = v, v => $"{v:0}°", GameSettings.DefaultCockpitFov));
            body.Add(SliderOption("Asiento: atrás / adelante (por auto)", "options-seat", -100f * GameSettings.SeatRange,
                100f * GameSettings.SeatRange, 100f * GameSettings.SeatForward, v => GameSettings.SeatForward = v / 100f,
                v => $"{v:+0;-0;0} cm", 0f));
            body.Add(SliderOption("Asiento: altura (por auto)", "options-seat-height", -100f * GameSettings.SeatHeightRange,
                100f * GameSettings.SeatHeightRange, 100f * GameSettings.SeatHeight, v => GameSettings.SeatHeight = v / 100f,
                v => $"{v:+0;-0;0} cm", 0f));
            body.Add(ChoiceOption("Trazada recomendada", "options-line", GameSettings.RacingLineNames, GameSettings.RacingLineMode,
                i => GameSettings.RacingLineMode = i, 3));
            body.Add(ChoiceOption("Aviso de sub / sobreviraje", "options-balance", new[] { "No", "Sí" },
                GameSettings.BalanceIcon ? 1 : 0, i => GameSettings.BalanceIcon = i == 1, 1));
            body.Add(ChoiceOption("Vibración del mando", "options-rumble", new[] { "No", "Sí" },
                GameSettings.PadRumble ? 1 : 0, i => GameSettings.PadRumble = i == 1, 1));
            body.Add(ChoiceOption("Pantalla", "options-screen", new[] { "Completa", "Ventana" },
                Screen.fullScreenMode == FullScreenMode.Windowed ? 1 : 0, i => SetWindowed(i == 1), 0));

            Button close = HudStyle.FlatButton("Cerrar", HideOptions, "options-close");
            close.style.marginLeft = 0;
            close.style.marginTop = 14;
            body.Add(close);
        }

        private static VisualElement OptionCard(string title, out VisualElement content)
        {
            var card = HudStyle.Box(HudStyle.Strip, 14, 6);
            card.style.marginBottom = 4;
            VisualElement head = HudStyle.Row(Justify.SpaceBetween);
            card.Add(head);
            head.Add(HudStyle.Label(title, 20, HudStyle.Text));
            content = head;
            return card;
        }

        private static VisualElement SliderOption(string title, string name, float min, float max, float value,
            System.Action<float> onChange, System.Func<float, string> format, float factory)
        {
            VisualElement card = OptionCard(title, out VisualElement head);
            Label valueLabel = HudStyle.Label(format(value), 20, HudStyle.Yellow, true);
            head.Add(valueLabel);
            var slider = new Slider(min, max) { name = name, value = value };
            slider.style.marginTop = 8;
            slider.RegisterValueChangedCallback(e =>
            {
                valueLabel.text = format(e.newValue);
                onChange(e.newValue);
            });
            card.Add(slider);
            // Con el mando: de a 1 unidad (más rápido si se mantiene); X vuelve a fábrica
            GamepadNavigator.SetValue(slider, new NavValue
            {
                Step = (dir, speed) => slider.value = Mathf.Clamp(Mathf.Round(slider.value + dir * Mathf.Max(1f, Mathf.Round(speed))), min, max),
                Reset = () => slider.value = factory,
            });
            slider.RegisterCallback<GeometryChangedEvent>(_ => HudStyle.StyleSlider(slider));
            return card;
        }

        private static VisualElement ChoiceOption(string title, string name, string[] choices, int selected,
            System.Action<int> onChange, int factory)
        {
            VisualElement card = OptionCard(title, out VisualElement head);
            VisualElement row = HudStyle.Row();
            row.name = name;
            head.Add(row);
            var buttons = new Button[choices.Length];
            void Paint(int active)
            {
                for (int i = 0; i < buttons.Length; i++)
                {
                    buttons[i].style.backgroundColor = i == active ? HudStyle.Accent : HudStyle.PanelDark;
                    buttons[i].style.color = i == active ? Color.white : HudStyle.Dim;
                }
            }
            for (int i = 0; i < choices.Length; i++)
            {
                int index = i;
                buttons[i] = HudStyle.FlatButton(choices[i], () => { onChange(index); Paint(index); }, $"{name}-{i}");
                buttons[i].style.width = choices.Length > 3 ? 108 : 124;
                buttons[i].style.marginLeft = 0;
                buttons[i].style.marginRight = 0;
                buttons[i].style.marginBottom = 0;
                row.Add(buttons[i]);
            }
            Paint(selected);
            int active = selected;
            void Set(int index)
            {
                active = index;
                onChange(index);
                Paint(index);
            }
            for (int i = 0; i < buttons.Length; i++)
            {
                int index = i;
                buttons[i].clicked += () => active = index;
            }
            GamepadNavigator.SetValue(row, new NavValue
            {
                Step = (dir, _) => Set(dir == 0 ? (active + 1) % choices.Length : Mathf.Clamp(active + dir, 0, choices.Length - 1)),
                Reset = () => Set(factory),
            });
            return card;
        }

        private void ShowOptions()
        {
            HideAll();
            optionsPanel.style.display = DisplayStyle.Flex;
        }

        private void HideOptions() => optionsPanel.style.display = DisplayStyle.None;

        /// <summary>En ventana se puede arrastrar a cualquier monitor y cambiar de tamaño; Unity recuerda ambos.</summary>
        private static void SetWindowed(bool windowed)
        {
            if (windowed == (Screen.fullScreenMode == FullScreenMode.Windowed)) return;
            DisplayInfo display = Screen.mainWindowDisplayInfo;
            if (windowed)
            {
                // Ventana 16:9 a tres cuartos del monitor donde está
                int width = display.width * 3 / 4;
                Screen.SetResolution(width, width * 9 / 16, FullScreenMode.Windowed);
            }
            else Screen.SetResolution(display.width, display.height, FullScreenMode.FullScreenWindow);
        }

        // ---------- Tiempos (Fase 9e) ----------

        private VisualElement timesPanel;
        private VisualElement timesList;

        private void BuildTimes(VisualElement root)
        {
            timesPanel = new VisualElement { name = "menu-times" };
            timesPanel.style.position = Position.Absolute;
            timesPanel.style.left = 660;
            timesPanel.style.top = 90;
            timesPanel.style.width = 1000;
            timesPanel.style.display = DisplayStyle.None;
            root.Add(timesPanel);
            timesPanel.Add(HudStyle.Header("Mejores vueltas", out _));
            VisualElement body = HudStyle.Box(new Color(0.05f, 0.05f, 0.06f, 0.95f), 20, 16);
            timesPanel.Add(body);
            timesList = new VisualElement();
            body.Add(timesList);
            Button close = HudStyle.FlatButton("Cerrar", HideTimes, "times-close");
            close.style.marginLeft = 0;
            close.style.marginTop = 14;
            body.Add(close);
        }

        private void ShowTimes()
        {
            HideAll();
            timesList.Clear();
            // Récords del auto elegido, un bloque por circuito (Fase C9).
            foreach (string id in Track.TrackCatalog.Ids)
            {
                if (!Track.TrackCatalog.Exists(id)) continue;
                LapHistory history = LapHistory.Load(LapHistory.PathFor(id));
                float ideal = LapHistory.IdealLap(history.BestSectorTimes());
                string title = $"{Track.TrackCatalog.Get(id).Name} · {Physics.CarSpecs.Current.DisplayName}";
                Label header = HudStyle.Label(title, 20, HudStyle.Accent, true);
                header.style.marginTop = 10;
                timesList.Add(header);
                if (history.Laps.Count == 0)
                {
                    timesList.Add(HudStyle.Label("Todavía no hay vueltas válidas guardadas.", 18, HudStyle.Dim));
                    continue;
                }
                timesList.Add(HudStyle.Label($"Récord {FormatLap(history.Laps[0].Time)}"
                    + (float.IsNaN(ideal) ? "" : $"   ·   Vuelta ideal {FormatLap(ideal)}"), 16, HudStyle.Text));
                for (int i = 0; i < Mathf.Min(4, history.Laps.Count); i++) timesList.Add(TimesRow(i, history.Laps[i]));
            }
            timesPanel.style.display = DisplayStyle.Flex;
        }

        private static VisualElement TimesRow(int i, LapHistoryEntry e)
        {
            var row = new VisualElement();
            row.style.paddingTop = row.style.paddingBottom = 3;
            row.style.borderBottomWidth = 1;
            row.style.borderBottomColor = new Color(1f, 1f, 1f, 0.08f);
            VisualElement top = HudStyle.Row(Justify.FlexStart);
            row.Add(top);
            top.Add(Cell($"{i + 1}", 40, 18, i == 0 ? HudStyle.Accent : HudStyle.Text, true));
            top.Add(Cell(FormatLap(e.Time), 130, 18, HudStyle.Text, true));
            top.Add(Cell($"{e.S1:0.000}  {e.S2:0.000}  {e.S3:0.000}".Replace(',', '.'), 260, 16, HudStyle.Dim, false));
            top.Add(Cell(e.Weather, 110, 16, HudStyle.Text, false));
            top.Add(Cell(e.Date, 170, 16, HudStyle.Dim, false));
            Label setup = HudStyle.Label("Setup: " + e.Setup, 16, HudStyle.Dim);
            setup.style.whiteSpace = WhiteSpace.Normal;
            setup.style.marginLeft = 40;
            row.Add(setup);
            return row;
        }

        private void HideTimes()
        {
            if (timesPanel != null) timesPanel.style.display = DisplayStyle.None;
        }

        private static Label Cell(string text, float width, int size, Color color, bool bold)
        {
            Label l = HudStyle.Label(text, size, color, bold);
            l.style.width = width;
            l.style.unityTextAlign = TextAnchor.MiddleLeft;
            return l;
        }

        private static string FormatLap(float t)
        {
            int m = (int)(t / 60f);
            float sec = t - m * 60f;
            return $"{m}:{sec:00.000}".Replace(',', '.');
        }

        private static Button MenuButton(string title, string detail, System.Action onClick, bool primary)
        {
            var b = new Button(onClick) { name = "menu-" + title.ToLowerInvariant() };
            b.style.flexDirection = FlexDirection.Column;
            b.style.alignItems = Align.FlexStart;
            b.style.justifyContent = Justify.Center;
            b.style.height = 74;
            b.style.marginLeft = b.style.marginRight = 0;
            b.style.marginBottom = 8;
            b.style.paddingLeft = 24;
            b.style.backgroundColor = primary ? HudStyle.Accent : HudStyle.Strip;
            HudStyle.Radius(b, 0);
            HudStyle.Border(b, 0, Color.clear);
            b.style.borderLeftWidth = 6;
            b.style.borderLeftColor = primary ? Color.white : HudStyle.Strip;
            Label t = HudStyle.Label(title.ToUpperInvariant(), 32, HudStyle.Text, true);
            t.style.letterSpacing = 3f;
            b.Add(t);
            b.Add(HudStyle.Label(detail, 16, primary ? new Color(1f, 1f, 1f, 0.8f) : HudStyle.Dim));
            return b;
        }

        /// <summary>Deja visible en la vitrina solo el modelo del auto dado ("Model_&lt;id&gt;"), si existe.</summary>
        public void ShowcaseCar(string id)
        {
            if (Showcase == null || Showcase.Find("Model_" + id) == null) return;
            foreach (Transform child in Showcase)
                if (child.name.StartsWith("Model_")) child.gameObject.SetActive(child.name == "Model_" + id);
        }

        private void Update()
        {
            var kb = UnityEngine.InputSystem.Keyboard.current;
            if (kb != null && kb.escapeKey.wasPressedThisFrame && controlsPanel != null) HideAll();
            navigator?.Tick(CurrentScreen());
            pilotPanel?.Update(Time.unscaledDeltaTime);
            if (Showcase != null) Showcase.Rotate(0f, TurnSpeed * Time.deltaTime, 0f, Space.World);
        }
    }
}
