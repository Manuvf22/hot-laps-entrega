using System.Collections.Generic;
using System.Globalization;
using System.IO;
using HotLaps.Logging;
using HotLaps.Physics;
using HotLaps.Track;
using HotLaps.Vehicle;
using UnityEngine;
using UnityEngine.UIElements;

namespace HotLaps.UI
{
    /// <summary>
    /// Panel de setup de R6. Se ve solo en boxes (Pits), centrado; en pista no está.
    /// Escribe sobre la misma instancia de CarSetup que lee el auto. Todas las filas salen de CarSetup.Definitions.
    /// </summary>
    [RequireComponent(typeof(UIDocument))]
    public sealed class SetupPanel : MonoBehaviour
    {
        public CarController Car;
        public Pits Pits;
        public SessionLogger Logger;
        public ResultsScreen Results;

        private static readonly Color Text = HudStyle.Text;
        private static readonly Color Dim = HudStyle.Dim;
        private static readonly Color Accent = HudStyle.Accent;
        private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

        private VisualElement panel, tabBar;
        private Label tabTitle;
        private ScrollView rows;
        private Label presetLabel, statusLabel;
        private TextField nameField;
        private DropdownField fileDropdown;
        private readonly List<string> tabs = new List<string>();
        private string currentTab;
        private string presetName = "Fábrica";
        private CarSetup baseline = new CarSetup();   // lo que restaura Reset: el último preset o archivo aplicado

        private CarSetup Setup => Car.Setup;

        private const string HelpTab = "Ayuda";

        private GamepadNavigator navigator;
        private Label trackInfo;
        private VisualElement right;
        private Button goButton;

        public GamepadNavigator Navigator => navigator;

        private void Update()
        {
            if (panel != null && panel.style.display == DisplayStyle.Flex) UpdateTrackInfo();
            bool visible = panel != null && panel.style.display == DisplayStyle.Flex && !PauseMenu.IsPaused
                && !(Results != null && Results.IsSessionOpen);
            navigator?.Tick(visible ? CurrentScreen() : (NavScreen?)null);
        }

        /// <summary>En los parámetros, B va a "Salir a pista"; desde la columna izquierda, sale.</summary>
        private NavScreen CurrentScreen()
        {
            bool onRows = navigator.Current != null && right.Contains(navigator.Current);
            return new NavScreen
            {
                Key = "setup:" + currentTab, Scope = panel,
                Back = () => { if (navigator.Current != null && right.Contains(navigator.Current)) navigator.FocusOn(goButton); else ExitToTrack(); },
                BackHint = onRows ? "Ir a salir" : "Salir a pista",
                Tab = dir => ShowTab(tabs[(tabs.IndexOf(currentTab) + dir + tabs.Count) % tabs.Count]),
                Alt = () =>
                {
                    bool factory = presetName == "Fábrica";
                    ApplyPreset(factory ? SetupPreset.Track : SetupPreset.Factory, factory ? "Pista" : "Fábrica");
                },
                AltHint = "Presets",
                StartHint = "Pausa",
            };
        }
        // Fase 9i: los setups del MX-5 siguen en Setups; los de otro auto, en Setups/<id>.
        private static string SetupFolder => Physics.CarSpecs.Current == Physics.CarData.Mx5
            ? Path.Combine(Vehicle.UserData.Root, "Setups")
            : Path.Combine(Vehicle.UserData.Root, "Setups", Physics.CarSpecs.Current.Id);

        private void OnEnable()
        {
            if (Car == null) Car = FindFirstObjectByType<CarController>();
            foreach (ParamDef d in CarSetup.Definitions)
                if (!tabs.Contains(d.Tab)) tabs.Add(d.Tab);
            if (!tabs.Contains(HelpTab)) tabs.Add(HelpTab);
            currentTab = tabs[0];
            if (Pits == null) Pits = FindFirstObjectByType<Pits>();
            if (Logger == null) Logger = FindFirstObjectByType<SessionLogger>();
            if (Results == null) Results = FindFirstObjectByType<ResultsScreen>();
            VisualElement root = GetComponent<UIDocument>().rootVisualElement;
            Build(root);
            navigator = new GamepadNavigator(root);
            if (Pits != null) Pits.Changed += OnPitsChanged;
            OnPitsChanged();
        }

        private void OnDisable()
        {
            if (Pits != null) Pits.Changed -= OnPitsChanged;
        }

        private void OnPitsChanged()
        {
            bool visible = Pits != null && Pits.InPits;
            panel.style.display = visible ? DisplayStyle.Flex : DisplayStyle.None;
            if (visible)
            {
                RefreshFiles();
                ShowTab(currentTab);
            }
        }

        // ---------- Acciones ----------

        private void ApplyPreset(SetupPreset preset, string label)
        {
            Setup.ApplyPreset(preset);
            baseline = Setup.Clone();
            presetName = label;
            RefreshAll($"Preset {label} aplicado");
        }

        private void MarkFree()
        {
            presetName = "Libre";
            presetLabel.text = presetName.ToUpperInvariant();
        }

        private void ResetToBaseline()
        {
            Setup.CopyFrom(baseline);
            RefreshAll("Volvió al último preset o archivo");
        }

        private void Save()
        {
            string name = SanitizeName(nameField.value);
            if (name.Length == 0) { statusLabel.text = "Poné un nombre"; return; }
            Directory.CreateDirectory(SetupFolder);
            string file = Path.Combine(SetupFolder, name + ".json");
            File.WriteAllText(file, Setup.ToJson());
            baseline = Setup.Clone();
            presetName = name;
            RefreshFiles();
            fileDropdown.SetValueWithoutNotify(name);
            RefreshAll("Guardado en " + file);
        }

        private void Load()
        {
            string name = fileDropdown.value;
            string file = Path.Combine(SetupFolder, name + ".json");
            if (string.IsNullOrEmpty(name) || !File.Exists(file)) { statusLabel.text = "No hay archivo para cargar"; return; }
            Setup.CopyFrom(CarSetup.FromJson(File.ReadAllText(file)));
            baseline = Setup.Clone();
            presetName = name;
            nameField.SetValueWithoutNotify(name);
            RefreshAll("Cargado " + name);
        }

        private static string SanitizeName(string name)
        {
            name = (name ?? "").Trim();
            foreach (char c in Path.GetInvalidFileNameChars()) name = name.Replace(c.ToString(), "");
            return name;
        }

        private void RefreshFiles()
        {
            var names = new List<string>();
            if (Directory.Exists(SetupFolder))
                foreach (string f in Directory.GetFiles(SetupFolder, "*.json")) names.Add(Path.GetFileNameWithoutExtension(f));
            names.Sort();
            fileDropdown.choices = names;
            if (!names.Contains(fileDropdown.value)) fileDropdown.SetValueWithoutNotify(names.Count > 0 ? names[0] : "");
        }

        /// <summary>Registra en cambios.csv lo que cambió desde la última confirmación (R7).</summary>
        private void Commit()
        {
            if (Logger != null) Logger.CommitSetupChanges();
        }

        private void ExitToTrack()
        {
            Commit();
            Pits?.Exit();
        }

        private void RefreshAll(string status)
        {
            Commit();
            presetLabel.text = presetName.ToUpperInvariant();
            statusLabel.text = status;
            ShowTab(currentTab);
        }

        // ---------- Armado ----------

        private void Build(VisualElement root)
        {
            root.Clear();
            HudStyle.ApplyFont(root);
            root.pickingMode = PickingMode.Ignore;
            root.style.position = Position.Absolute;
            root.style.left = root.style.right = root.style.top = root.style.bottom = 0;
            root.style.alignItems = Align.Center;
            root.style.justifyContent = Justify.Center;

            // Panel centrado en dos columnas: a la izquierda presets, pestañas, archivos y salida; a la derecha los valores.
            panel = new VisualElement();
            panel.style.flexDirection = FlexDirection.Row;
            panel.style.width = Length.Percent(80);
            panel.style.maxWidth = 1300;
            panel.style.height = Length.Percent(86);
            panel.style.backgroundColor = new Color(0.03f, 0.03f, 0.04f, 0.94f);
            root.Add(panel);
            // Al soltar un slider: el valor se registra recién ahí, no mientras se arrastra.
            panel.RegisterCallback<PointerCaptureOutEvent>(_ => Commit(), TrickleDown.TrickleDown);
            panel.RegisterCallback<PointerUpEvent>(_ => Commit(), TrickleDown.TrickleDown);

            var left = new VisualElement();
            left.style.width = 340;
            left.style.backgroundColor = HudStyle.Panel;
            left.style.paddingLeft = left.style.paddingRight = 18;
            left.style.paddingTop = left.style.paddingBottom = 16;
            panel.Add(left);

            // Encabezado: bloque de acento, BOXES y el setup vigente
            VisualElement header = HudStyle.Row(Justify.FlexStart, Align.Stretch);
            left.Add(header);
            VisualElement mark = HudStyle.Box(Accent);
            mark.style.width = 8;
            mark.style.marginRight = 12;
            header.Add(mark);
            var titles = new VisualElement();
            header.Add(titles);
            Label boxes = HudStyle.Label("BOXES", 42, Text, true);
            boxes.style.letterSpacing = 3f;
            titles.Add(boxes);
            VisualElement setupRow = HudStyle.Row();
            titles.Add(setupRow);
            setupRow.Add(HudStyle.Caption("Setup", 16));
            presetLabel = HudStyle.Label(presetName.ToUpperInvariant(), 18, HudStyle.Yellow, true);
            presetLabel.style.marginLeft = 8;
            setupRow.Add(presetLabel);

            left.Add(Section("Presets"));
            var presets = Row();
            presets.style.flexWrap = Wrap.Wrap;
            presets.Add(MakeButton("Fábrica", () => ApplyPreset(SetupPreset.Factory, "Fábrica")));
            presets.Add(MakeButton("Pista", () => ApplyPreset(SetupPreset.Track, "Pista")));
            presets.Add(MakeButton("Libre", () => { MarkFree(); statusLabel.text = "Libre: se mueve cualquier valor"; }));
            presets.Add(MakeButton("Reset", ResetToBaseline));
            presets.style.flexWrap = Wrap.NoWrap;
            foreach (VisualElement b in presets.Children()) { b.style.flexGrow = 1; b.style.paddingLeft = b.style.paddingRight = 4; }
            presets[presets.childCount - 1].style.marginRight = 0;
            left.Add(presets);

            left.Add(Section("Pestañas"));
            tabBar = new VisualElement();
            left.Add(tabBar);
            foreach (string tab in tabs)
            {
                string t = tab;
                Button b = MakeButton(t, () => ShowTab(t));
                b.style.marginRight = 0;
                b.style.marginBottom = 2;
                b.style.height = 36;
                b.style.unityTextAlign = TextAnchor.MiddleLeft;
                b.style.borderLeftWidth = 5;
                tabBar.Add(b);
            }

            left.Add(Section("Archivo"));
            var fileRow = Row();
            nameField = new TextField { value = "mi_setup" };
            nameField.style.flexGrow = 1;
            nameField.style.fontSize = 18;
            nameField.style.marginLeft = 0;
            HudStyle.StyleField(nameField, Dim);
            fileRow.Add(nameField);
            fileRow.Add(MakeButton("Guardar", Save));
            left.Add(fileRow);
            var loadRow = Row();
            fileDropdown = new DropdownField(new List<string>(), 0);
            fileDropdown.style.flexGrow = 1;
            fileDropdown.style.fontSize = 18;
            fileDropdown.style.marginLeft = 0;
            HudStyle.StyleField(fileDropdown, Dim);
            loadRow.Add(fileDropdown);
            loadRow.Add(MakeButton("Cargar", Load));
            left.Add(loadRow);
            statusLabel = MakeLabel("", 16, Dim, false);
            statusLabel.style.whiteSpace = WhiteSpace.Normal;
            left.Add(statusLabel);

            left.Add(new VisualElement { style = { flexGrow = 1 } });
            Label hint = MakeLabel("En pista, Tab (o cruz abajo) vuelve a boxes y descarta la vuelta.", 16, Dim, false);
            hint.style.whiteSpace = WhiteSpace.Normal;
            left.Add(hint);
            Button finish = MakeButton("FINALIZAR SESIÓN", () => { Commit(); Results?.OpenSession(); });
            finish.name = "setup-finish";
            finish.style.fontSize = 20;
            finish.style.height = 44;
            finish.style.marginRight = 0;
            finish.style.marginTop = 8;
            left.Add(finish);
            Button go = MakeButton("SALIR A PISTA", ExitToTrack);
            goButton = go;
            go.name = "setup-exit";
            go.style.fontSize = 28;
            go.style.height = 64;
            go.style.marginRight = 0;
            go.style.marginTop = 8;
            go.style.backgroundColor = HudStyle.Green;
            go.style.color = Color.black;
            go.style.letterSpacing = 3f;
            left.Add(go);

            left.AddToClassList(GamepadNavigator.ZoneClass);
            right = new VisualElement();
            right.AddToClassList(GamepadNavigator.ZoneClass);
            right.style.flexGrow = 1;
            right.style.paddingLeft = right.style.paddingRight = 20;
            right.style.paddingTop = right.style.paddingBottom = 16;
            panel.Add(right);
            VisualElement tabHeader = HudStyle.Row();
            tabHeader.style.backgroundColor = HudStyle.Strip;
            tabHeader.style.height = 50;
            right.Add(tabHeader);
            VisualElement tabMark = HudStyle.Box(Accent);
            tabMark.style.width = 8;
            tabMark.style.height = Length.Percent(100);
            tabMark.style.marginRight = 14;
            tabHeader.Add(tabMark);
            tabTitle = HudStyle.Label("", 28, Text, true);
            tabTitle.style.letterSpacing = 2f;
            tabHeader.Add(tabTitle);
            rows = new ScrollView(ScrollViewMode.Vertical);
            rows.style.flexGrow = 1;
            rows.style.marginTop = 10;
            StyleScroller(rows);
            right.Add(rows);

            ShowTab(currentTab);
        }

        private static Label Section(string text)
        {
            Label l = HudStyle.Caption(text, 16);
            l.style.marginTop = 16;
            l.style.marginBottom = 6;
            l.style.paddingBottom = 4;
            l.style.borderBottomWidth = 1;
            l.style.borderBottomColor = HudStyle.Track;
            return l;
        }

        private void ShowTab(string tab)
        {
            currentTab = tab;
            tabTitle.text = tab.ToUpperInvariant();
            // Pestaña activa: fondo más claro y franja de acento a la izquierda
            foreach (VisualElement b in tabBar.Children())
            {
                bool active = ((Button)b).text == tab;
                b.style.backgroundColor = active ? new Color(1f, 1f, 1f, 0.14f) : HudStyle.Strip;
                b.style.borderLeftColor = active ? Accent : HudStyle.Strip;
                b.style.color = active ? Text : Dim;
            }

            rows.Clear();
            foreach (ParamDef d in CarSetup.Definitions)
                if (d.Tab == tab) rows.Add(MakeRow(d));
            if (tab == "Pista") rows.Add(MakeNightRow());
            if (tab == HelpTab) AddAdvice();
            trackInfo = null;
            if (tab == "Pista" || tab == "Neumáticos")
            {
                trackInfo = MakeLabel("", 18, Text, true);
                trackInfo.name = "track-info";
                trackInfo.style.whiteSpace = WhiteSpace.Normal;
                trackInfo.style.marginRight = 12;
                trackInfo.style.marginBottom = 8;
                rows.Insert(0, trackInfo);
                UpdateTrackInfo();
            }
            rows.Q(className: GamepadNavigator.ItemClass)?.AddToClassList(GamepadNavigator.DefaultClass);
            UpdateEnabled();
        }

        /// <summary>Qué agua va a haber, qué compuesto conviene y aviso si el puesto no sirve.</summary>
        private void UpdateTrackInfo()
        {
            if (trackInfo == null) return;
            float water = Setup.Water;
            Compound best = TireCompound.Best(water), mounted = Setup.Compound;
            string rain = Setup.Weather == Weather.HeavyRain ? "lluvia fuerte" : Setup.Weather == Weather.Rain ? "lluvia" : "sin lluvia";
            string text = $"Pista: {rain}, agua {Mathf.RoundToInt(water * 100f)}%. Compuesto recomendado: {TireCompound.Names[(int)best]}.";
            bool warn = TireCompound.GripAt(best, water) - TireCompound.GripAt(mounted, water) > 0.05f;
            if (warn)
                text += mounted == Compound.Slick ? "\nAVISO: con slicks y la pista mojada casi no hay agarre."
                    : $"\nAVISO: {TireCompound.Names[(int)mounted]} no es la goma para esta pista.";
            trackInfo.text = text;
            trackInfo.style.color = warn ? HudStyle.Yellow : Text;
        }

        /// <summary>El bloqueo solo tiene sentido con autoblocante.</summary>
        private void UpdateEnabled()
        {
            VisualElement lockRow = rows.Q(name: CarSetup.Def(ParamId.DifferentialLock).Key);
            lockRow?.SetEnabled(Setup.Get(ParamId.DifferentialType) > 0.5f);
        }

        private VisualElement MakeRow(ParamDef d)
        {
            var row = new VisualElement { name = d.Key };
            row.style.marginBottom = 8;
            row.style.marginRight = 12;
            row.style.backgroundColor = HudStyle.Panel;
            row.style.paddingLeft = row.style.paddingRight = 14;
            row.style.paddingTop = 8;
            row.style.paddingBottom = 10;
            row.style.borderLeftWidth = 3;
            row.style.borderLeftColor = HudStyle.Strip;

            var title = Row();
            title.style.justifyContent = Justify.SpaceBetween;
            title.style.marginBottom = 4;
            title.Add(MakeLabel(d.Name, 21, Text, true));
            Label valueLabel = HudStyle.Label(FormatValue(d, Setup.Get(d.Id)), 21, Text, true);
            valueLabel.style.backgroundColor = HudStyle.PanelDark;
            valueLabel.style.paddingLeft = valueLabel.style.paddingRight = 10;
            valueLabel.style.paddingTop = valueLabel.style.paddingBottom = 2;
            valueLabel.style.borderBottomWidth = 2;
            valueLabel.style.borderBottomColor = Accent;
            valueLabel.style.minWidth = 110;
            valueLabel.style.unityTextAlign = TextAnchor.MiddleRight;
            title.Add(valueLabel);
            row.Add(title);

            switch (d.Kind)
            {
                case ParamKind.Number:
                    var slider = new Slider(d.Min, d.Max) { value = Setup.Get(d.Id) };
                    slider.style.height = 30;
                    HudStyle.StyleSlider(slider);
                    slider.RegisterValueChangedCallback(e =>
                    {
                        Setup.Set(d.Id, e.newValue);
                        valueLabel.text = FormatValue(d, Setup.Get(d.Id));
                        MarkFree();
                    });
                    slider.name = "param-" + d.Key;
                    GamepadNavigator.SetValue(slider, new NavValue
                    {
                        // Un toque = 1/100 del rango; mantenido se acelera
                        Step = (dir, speed) => slider.value = Mathf.Clamp(slider.value + dir * speed * (d.Max - d.Min) / 100f, d.Min, d.Max),
                        Reset = () => slider.value = CarSetup.FactoryValue(d),
                        Done = Commit,
                    });
                    row.Add(slider);
                    var range = Row();
                    range.style.justifyContent = Justify.SpaceBetween;
                    range.Add(MakeLabel(FormatValue(d, d.Min), 16, Dim, false));
                    range.Add(HudStyle.Caption("fábrica " + FormatValue(d, CarSetup.FactoryValue(d)), 16));
                    range.Add(MakeLabel(FormatValue(d, d.Max), 16, Dim, false));
                    row.Add(range);
                    break;

                case ParamKind.Toggle:
                    // Interruptor plano de dos posiciones: NO / SÍ
                    VisualElement sw = Row();
                    sw.name = d.Key + "-switch";
                    sw.style.alignSelf = Align.FlexStart;
                    Button off = MakeButton("NO", null), on = MakeButton("SÍ", null);
                    foreach (Button b in new[] { off, on })
                    {
                        b.style.width = 90;
                        b.style.marginRight = 0;
                        b.style.marginBottom = 0;
                        sw.Add(b);
                    }
                    void Paint()
                    {
                        bool value = Setup.Get(d.Id) > 0.5f;
                        on.style.backgroundColor = value ? HudStyle.Green : HudStyle.Strip;
                        on.style.color = value ? Color.black : Dim;
                        off.style.backgroundColor = value ? HudStyle.Strip : new Color(1f, 1f, 1f, 0.14f);
                        off.style.color = value ? Dim : Text;
                    }
                    void SetSwitch(bool value)
                    {
                        Setup.Set(d.Id, value ? 1f : 0f);
                        valueLabel.text = FormatValue(d, Setup.Get(d.Id));
                        MarkFree();
                        Commit();
                        Paint();
                    }
                    off.clicked += () => SetSwitch(false);
                    on.clicked += () => SetSwitch(true);
                    Paint();
                    GamepadNavigator.SetValue(sw, new NavValue
                    {
                        Step = (dir, _) => SetSwitch(dir == 0 ? Setup.Get(d.Id) < 0.5f : dir > 0),
                        Reset = () => SetSwitch(CarSetup.FactoryValue(d) > 0.5f),
                    });
                    row.Add(sw);
                    break;

                case ParamKind.Choice:
                    var dropdown = new DropdownField(new List<string>(d.Options), (int)Setup.Get(d.Id));
                    dropdown.style.fontSize = 18;
                    dropdown.style.marginLeft = 0;
                    HudStyle.StyleField(dropdown, Accent);
                    dropdown.RegisterValueChangedCallback(e =>
                    {
                        Setup.Set(d.Id, dropdown.index);
                        valueLabel.text = FormatValue(d, Setup.Get(d.Id));
                        MarkFree();
                        Commit();
                        UpdateEnabled();
                    });
                    dropdown.name = "param-" + d.Key;
                    int count = d.Options.Length;
                    GamepadNavigator.SetValue(dropdown, new NavValue
                    {
                        Step = (dir, _) => dropdown.index = dir == 0 ? (dropdown.index + 1) % count : Mathf.Clamp(dropdown.index + dir, 0, count - 1),
                        Reset = () => dropdown.index = (int)CarSetup.FactoryValue(d),
                    });
                    row.Add(dropdown);
                    break;
            }

            Label impact = MakeLabel(d.Impact, 16, Dim, false);
            impact.style.whiteSpace = WhiteSpace.Normal;
            impact.style.marginTop = 4;
            row.Add(impact);
            return row;
        }

        /// <summary>Un renglón por síntoma, con el porqué y un botón que da un paso en esa dirección.</summary>
        private void AddAdvice()
        {
            for (int i = 0; i < SetupAdvisor.All.Length; i++)
            {
                SetupAdvice advice = SetupAdvisor.All[i];
                var row = new VisualElement();
                row.style.marginBottom = 8;
                row.style.marginRight = 12;
                row.style.backgroundColor = HudStyle.Panel;
                row.style.paddingLeft = row.style.paddingRight = 14;
                row.style.paddingTop = 8;
                row.style.paddingBottom = 10;
                row.style.borderLeftWidth = 3;
                row.style.borderLeftColor = HudStyle.Strip;
                row.Add(MakeLabel(advice.Symptom, 21, Text, true));
                Label why = MakeLabel(advice.Why, 16, Dim, false);
                why.style.whiteSpace = WhiteSpace.Normal;
                why.style.marginBottom = 6;
                row.Add(why);
                Button apply = MakeButton("Probar", () => ApplyAdvice(advice));
                apply.name = "advice-" + i;
                apply.style.alignSelf = Align.FlexStart;
                if (i == 0) apply.AddToClassList(GamepadNavigator.DefaultClass);
                row.Add(apply);
                var changes = MakeLabel(Describe(advice), 16, HudStyle.Yellow, false);
                changes.style.whiteSpace = WhiteSpace.Normal;
                row.Add(changes);
                rows.Add(row);
            }
        }

        /// <summary>"Parámetro: valor actual → valor propuesto" de cada cambio.</summary>
        private string Describe(SetupAdvice advice)
        {
            CarSetup after = Setup.Clone();
            advice.Apply(after);
            var parts = new List<string>();
            foreach (SetupStep c in advice.Changes)
            {
                ParamDef d = CarSetup.Def(c.Id);
                if (after.Get(c.Id) == Setup.Get(c.Id)) continue;
                parts.Add($"{d.Name}: {FormatValue(d, Setup.Get(c.Id))} → {FormatValue(d, after.Get(c.Id))}");
            }
            return parts.Count > 0 ? string.Join("   ", parts) : "Ya está en el límite.";
        }

        private void ApplyAdvice(SetupAdvice advice)
        {
            string change = Describe(advice);
            advice.Apply(Setup);
            MarkFree();
            Commit();
            statusLabel.text = change;
            // Se actualizan solo los textos de los cambios, así el foco del mando queda en el botón
            int i = 0;
            foreach (VisualElement row in rows.Children())
                ((Label)row[row.childCount - 1]).text = Describe(SetupAdvisor.All[i++]);
        }

        /// <summary>Día o noche: es cómo se ve la pista, no cambia la física ni queda en los setups.</summary>
        private VisualElement MakeNightRow()
        {
            var row = new VisualElement { name = "night" };
            row.style.marginBottom = 8;
            row.style.marginRight = 12;
            row.style.backgroundColor = HudStyle.Panel;
            row.style.paddingLeft = row.style.paddingRight = 14;
            row.style.paddingTop = 8;
            row.style.paddingBottom = 10;
            row.style.borderLeftWidth = 3;
            row.style.borderLeftColor = HudStyle.Strip;
            Label title = MakeLabel("Hora", 21, Text, true);
            title.style.marginBottom = 4;
            row.Add(title);
            var options = new List<string> { "Día", "Noche" };
            var dropdown = new DropdownField(options, Vehicle.GameSettings.Night ? 1 : 0) { name = "param-night" };
            dropdown.style.fontSize = 18;
            dropdown.style.marginLeft = 0;
            HudStyle.StyleField(dropdown, Accent);
            dropdown.RegisterValueChangedCallback(_ => Vehicle.GameSettings.Night = dropdown.index == 1);
            GamepadNavigator.SetValue(dropdown, new NavValue
            {
                Step = (dir, _) => dropdown.index = dir == 0 ? 1 - dropdown.index : Mathf.Clamp(dropdown.index + dir, 0, 1),
                Reset = () => dropdown.index = 0,
            });
            row.Add(dropdown);
            Label impact = MakeLabel("De noche se ve lo que alumbran los faros (L: bajas, altas, apagadas). No cambia la física.", 16, Dim, false);
            impact.style.whiteSpace = WhiteSpace.Normal;
            impact.style.marginTop = 4;
            row.Add(impact);
            return row;
        }

        /// <summary>Valor + unidad con los decimales que pide el rango.</summary>
        private static string FormatValue(ParamDef d, float v)
        {
            if (d.Kind != ParamKind.Number) return d.Options[Mathf.Clamp((int)v, 0, d.Options.Length - 1)];
            float span = d.Max - d.Min;
            string format = span <= 2.5f ? "0.00" : span <= 20f ? "0.0" : "0";
            string text = v.ToString(format, Inv);
            return d.Unit.Length > 0 ? text + " " + d.Unit : text;
        }

        // ---------- Utilidades ----------

        private static VisualElement Row() => new VisualElement { style = { flexDirection = FlexDirection.Row, alignItems = Align.Center } };

        private static Button MakeButton(string text, System.Action onClick)
        {
            var b = new Button(onClick) { text = text };
            b.style.fontSize = 18;
            b.style.unityFontStyleAndWeight = FontStyle.Bold;
            b.style.color = Text;
            b.style.backgroundColor = HudStyle.Strip;
            b.style.paddingLeft = b.style.paddingRight = 12;
            b.style.paddingTop = b.style.paddingBottom = 4;
            b.style.marginLeft = 0;
            b.style.marginRight = 6;
            b.style.marginBottom = 6;
            b.style.height = 34;
            HudStyle.Radius(b, 0);
            HudStyle.Border(b, 0, Color.clear);
            return b;
        }

        private static Label MakeLabel(string text, int size, Color color, bool bold)
        {
            var l = new Label(text);
            l.pickingMode = PickingMode.Ignore;
            l.style.fontSize = size;
            l.style.color = color;
            l.style.unityFontStyleAndWeight = bold ? FontStyle.Bold : FontStyle.Normal;
            return l;
        }

        /// <summary>Barra de scroll fina y oscura, sin flechas.</summary>
        private static void StyleScroller(ScrollView scroll)
        {
            scroll.horizontalScrollerVisibility = ScrollerVisibility.Hidden;
            Scroller bar = scroll.verticalScroller;
            bar.style.width = 10;
            bar.style.borderLeftWidth = 0;
            bar.style.backgroundColor = Color.clear;
            bar.lowButton.style.display = DisplayStyle.None;
            bar.highButton.style.display = DisplayStyle.None;
            VisualElement tracker = bar.slider.Q("unity-tracker");
            if (tracker != null) { tracker.style.backgroundColor = HudStyle.Track; HudStyle.Border(tracker, 0, Color.clear); }
            VisualElement dragger = bar.slider.Q("unity-dragger");
            if (dragger != null)
            {
                dragger.style.backgroundColor = HudStyle.Dim;
                HudStyle.Border(dragger, 0, Color.clear);
                dragger.style.width = 10;
                dragger.style.left = 0;
            }
        }
    }
}
