using System.Collections.Generic;
using System.Globalization;
using HotLaps.Logging;
using HotLaps.Physics;
using HotLaps.Track;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UIElements;

namespace HotLaps.UI
{
    /// <summary>
    /// Resultados (R7). Aviso de vuelta: panel lateral chico que no pausa, se cierra con Enter o a los 8 s.
    /// Finalizar sesión: pantalla completa con todas las vueltas, todos los cambios y el comparador cada 100 m.
    /// </summary>
    [RequireComponent(typeof(UIDocument))]
    public sealed class ResultsScreen : MonoBehaviour
    {
        public SessionLogger Logger;
        public float AutoCloseSeconds = 8f;
        public int MaxChangeLines = 8;

        private static readonly Color Text = HudStyle.Text;
        private static readonly Color Dim = HudStyle.Dim;
        private static readonly Color Best = HudStyle.Purple;
        private static readonly Color Faster = HudStyle.Green;
        private static readonly Color Slower = HudStyle.Red;
        private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
        private static readonly int[] TableWidths = { 50, 120, 90, 90, 90, 110, 70, 70, 110 };

        /// <summary>El aviso de vuelta está abierto.</summary>
        public bool IsOpen { get; private set; }
        public bool IsSessionOpen { get; private set; }

        private VisualElement lapPanel, diffBox, changesBox;
        private Label titleLabel;
        private VisualElement sessionPanel, lapsTable, sessionChanges, compareBox;
        private Label sessionSummary;
        private DropdownField lapA, lapB;
        private VisualElement lapsView, telemetryView;
        private Button lapsTab, telemetryTab;
        private TelemetryChart speedChart, pedalChart, steerChart, gearChart, gLatChart, deltaChart;
        private TelemetryChart[] charts;
        private Label telemetryEmpty;
        private float closeAt = float.PositiveInfinity;

        private void OnEnable()
        {
            if (Logger == null) Logger = FindFirstObjectByType<SessionLogger>();
            VisualElement root = GetComponent<UIDocument>().rootVisualElement;
            root.Clear();
            HudStyle.ApplyFont(root);
            root.pickingMode = PickingMode.Ignore;
            root.style.position = Position.Absolute;
            root.style.left = root.style.right = root.style.top = root.style.bottom = 0;
            BuildLapPanel(root);
            BuildSessionPanel(root);
            navigator = new GamepadNavigator(root);
            if (Logger != null) Logger.LapRecorded += OnLapRecorded;
            Close();
            CloseSession();
        }

        private void OnDisable()
        {
            if (Logger != null) Logger.LapRecorded -= OnLapRecorded;
        }

        private void Update()
        {
            navigator?.Tick(IsSessionOpen && !PauseMenu.IsPaused
                ? new NavScreen
                {
                    Key = "session", Scope = sessionPanel, Back = CloseSession,
                    Tab = _ => ShowTab(lapsView.style.display == DisplayStyle.Flex),
                }
                : (NavScreen?)null);
            Keyboard kb = Keyboard.current;
            bool enter = kb != null && (kb.enterKey.wasPressedThisFrame || kb.numpadEnterKey.wasPressedThisFrame);
            if (IsOpen && (enter || Time.unscaledTime >= closeAt)) Close();
        }

        private void OnLapRecorded(LapRecord record) => Open();

        private GamepadNavigator navigator;

        public GamepadNavigator Navigator => navigator;

        private IReadOnlyList<LapRecord> Laps => Logger != null && Logger.Current != null ? Logger.Current.Laps : new List<LapRecord>();
        private IReadOnlyList<SetupChange> Changes => Logger != null && Logger.Current != null ? Logger.Current.Changes : new List<SetupChange>();

        // ---------- Aviso de vuelta ----------

        /// <summary>Abre el aviso con la última vuelta; se cierra solo a los AutoCloseSeconds.</summary>
        public void Open()
        {
            IsOpen = true;
            closeAt = Time.unscaledTime + AutoCloseSeconds;
            lapPanel.style.display = DisplayStyle.Flex;
            RefreshLap();
        }

        public void Close()
        {
            IsOpen = false;
            closeAt = float.PositiveInfinity;
            if (lapPanel != null) lapPanel.style.display = DisplayStyle.None;
        }

        public const float CornerWindow = 50f;   // m

        /// <summary>
        /// Con las grabaciones del fantasma (Fase 9h): delta contra la mejor vuelta cada 50 m; el tramo donde más
        /// creció es donde más se perdió, y se nombra por la curva más cercana (los carteles T del circuito o, si no
        /// tiene, los vértices de la trazada numerados desde la largada).
        /// </summary>
        private string WorstCorner(out float loss)
        {
            loss = 0f;
            var ghost = FindFirstObjectByType<GhostCar>();
            var session = FindFirstObjectByType<TrackSession>();
            if (ghost == null || session == null || ghost.Last == null) return null;
            GhostLap reference = ghost.Best == ghost.Last ? ghost.PreviousBest : ghost.Best;
            if (reference == null || reference.Count < 2) return null;
            float[] delta = ghost.Last.DeltaTo(reference);
            float[] s = ghost.Last.Distances();
            float worstS = 0f;
            int j = 0;
            for (int i = 0; i < s.Length; i++)
            {
                while (j < i && s[i] - s[j] > CornerWindow) j++;
                float grow = delta[i] - delta[j];
                if (grow > loss) { loss = grow; worstS = 0.5f * (s[i] + s[j]); }
            }
            if (loss < 0.05f) return null;
            // La grabación arranca en la meta: distancia sobre la pista = meta + s
            float trackS = session.Path.WrapDistance(session.Definition.FinishDistance + worstS);
            return NearestCorner(session, trackS);
        }

        private static string NearestCorner(TrackSession session, float s)
        {
            string best = null;
            float bestGap = float.MaxValue;
            TrackPath path = session.Path;
            void Try(string name, float at)
            {
                float gap = Mathf.Abs(path.DeltaDistance(at, s));
                if (gap < bestGap) { bestGap = gap; best = name; }
            }
            foreach (var kv in session.Definition.Landmarks)
                if (System.Text.RegularExpressions.Regex.IsMatch(kv.Key, "^T[0-9]+A?$")) Try(kv.Key, kv.Value);
            if (best == null)
            {
                var k = new float[path.Count];
                for (int i = 0; i < k.Length; i++) k[i] = path.Curvature(i);
                var line = new RacingLine(k, path.Step);
                // Vértices en orden desde la meta: curva 1, 2, ...
                var apexes = new List<float>();
                for (int i = 0; i < line.Apexes.Count; i++)
                    if (line.BrakeDrops[i] > 12f / 3.6f) apexes.Add(path.WrapDistance(line.Apexes[i] * path.Step - session.Definition.FinishDistance));
                apexes.Sort();
                for (int i = 0; i < apexes.Count; i++) Try($"curva {i + 1}", path.WrapDistance(apexes[i] + session.Definition.FinishDistance));
            }
            return best ?? $"a los {s:0} m";
        }

        private void RefreshLap()
        {
            IReadOnlyList<LapRecord> laps = Laps;
            diffBox.Clear();
            changesBox.Clear();
            if (laps.Count == 0) { titleLabel.text = "Sin vueltas todavía"; return; }

            LapRecord last = laps[laps.Count - 1];
            titleLabel.text = $"VUELTA {last.Number}   {SessionLog.FormatTime(last.Time)}";
            if (!last.Valid) diffBox.Add(MakeLabel("Inválida: " + last.InvalidReason, 18, Slower, true));

            LapRecord previous = laps.Count > 1 ? laps[laps.Count - 2] : null;
            if (previous == null)
            {
                diffBox.Add(MakeLabel("Primera vuelta: no hay con qué comparar.", 18, Dim, false));
                return;
            }

            // Diferencia = esta − anterior: negativa es más rápida.
            diffBox.Add(DiffRow($"Total vs vuelta {previous.Number}", last.Time - previous.Time, 24, "diff-total"));
            for (int i = 0; i < 3; i++)
                diffBox.Add(DiffRow($"S{i + 1}", last.Sectors[i] - previous.Sectors[i], 20, $"diff-s{i + 1}"));

            // Contra la mejor vuelta válida anterior (Fase 9g): sector por sector y dónde se perdió más.
            LapRecord best = null;
            for (int i = 0; i < laps.Count - 1; i++)
                if (laps[i].Valid && (best == null || laps[i].Time < best.Time)) best = laps[i];
            if (best != null)
            {
                diffBox.Add(Section($"Contra la mejor (vuelta {best.Number})"));
                diffBox.Add(DiffRow("Total", last.Time - best.Time, 20, "best-total"));
                int worst = 0;
                for (int i = 0; i < 3; i++)
                {
                    float d = last.Sectors[i] - best.Sectors[i];
                    diffBox.Add(DiffRow($"S{i + 1}", d, 18, $"best-s{i + 1}"));
                    if (d > last.Sectors[worst] - best.Sectors[worst]) worst = i;
                }
                float lost = last.Sectors[worst] - best.Sectors[worst];
                diffBox.Add(MakeLabel(lost > 0f
                        ? $"Donde más perdiste: S{worst + 1} (+{lost.ToString("0.000", System.Globalization.CultureInfo.InvariantCulture)} s)"
                        : "Mejoraste en los tres sectores", 18, lost > 0f ? Slower : Text, true, "best-worst"));
                string corner = WorstCorner(out float cornerLoss);
                if (corner != null)
                    diffBox.Add(MakeLabel($"Curva que más te costó: {corner} (+{cornerLoss.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture)} s)",
                        18, Slower, true, "best-corner"));
            }

            var diff = SessionLog.Diff(previous.Setup, last.Setup);
            if (diff.Count == 0)
            {
                changesBox.Add(MakeLabel("Sin cambios de setup", 18, Dim, false, "change-none"));
                return;
            }
            changesBox.Add(Section("Cambios de setup"));
            for (int i = 0; i < diff.Count && i < MaxChangeLines; i++)
            {
                (ParamDef d, float a, float b) = diff[i];
                changesBox.Add(MakeLabel($"{d.Name}: {FormatValue(d, a)} → {FormatValue(d, b)}", 18, Text, false, "change-" + d.Key));
            }
            if (diff.Count > MaxChangeLines)
                changesBox.Add(MakeLabel($"y {diff.Count - MaxChangeLines} más (ver Finalizar sesión)", 16, Dim, false));
        }

        private void BuildLapPanel(VisualElement root)
        {
            lapPanel = new VisualElement { name = "results" };
            lapPanel.pickingMode = PickingMode.Ignore;
            lapPanel.style.position = Position.Absolute;
            lapPanel.style.right = 24;
            lapPanel.style.top = 24;
            lapPanel.style.width = 460;
            root.Add(lapPanel);

            VisualElement header = HudStyle.Row();
            header.style.backgroundColor = HudStyle.Strip;
            header.style.height = 48;
            lapPanel.Add(header);
            VisualElement mark = HudStyle.Box(HudStyle.Accent);
            mark.style.width = 8;
            mark.style.height = Length.Percent(100);
            mark.style.marginRight = 14;
            header.Add(mark);
            titleLabel = HudStyle.Label("", 28, Text, true, "results-title");
            header.Add(titleLabel);

            VisualElement body = HudStyle.Box(HudStyle.Panel, 18, 12);
            lapPanel.Add(body);
            diffBox = new VisualElement { name = "results-diff", pickingMode = PickingMode.Ignore };
            body.Add(diffBox);
            changesBox = new VisualElement { name = "results-changes", pickingMode = PickingMode.Ignore };
            body.Add(changesBox);
            Label hint = HudStyle.Caption("Enter cierra", 12);
            hint.style.marginTop = 10;
            body.Add(hint);
        }

        // ---------- Finalizar sesión ----------

        public void OpenSession()
        {
            Close();
            IsSessionOpen = true;
            sessionPanel.style.display = DisplayStyle.Flex;
            ShowTab(false);
            RefreshSession();
        }

        public void CloseSession()
        {
            IsSessionOpen = false;
            if (sessionPanel != null) sessionPanel.style.display = DisplayStyle.None;
        }

        private void RefreshSession()
        {
            IReadOnlyList<LapRecord> laps = Laps;
            LapRecord best = null;
            foreach (LapRecord r in laps)
                if (r.Valid && (best == null || r.Time < best.Time)) best = r;
            sessionSummary.text = $"{laps.Count} vueltas" +
                (best != null ? $" · mejor: vuelta {best.Number} en {SessionLog.FormatTime(best.Time)} ({best.SetupId})" : " · ninguna válida") +
                (Logger != null && Logger.Current != null ? "\nArchivos en " + Logger.Current.Folder : "");

            lapsTable.Clear();
            lapsTable.Add(TableRow(true, null, "N", "Tiempo", "S1", "S2", "S3", "Δ anterior", "km/h", "Válida", "Setup"));
            for (int i = 0; i < laps.Count; i++)
            {
                LapRecord r = laps[i];
                float delta = i > 0 ? r.Time - laps[i - 1].Time : float.NaN;
                VisualElement row = TableRow(false, "session-lap-" + r.Number, r.Number.ToString(Inv), SessionLog.FormatTime(r.Time),
                    Short(r.Sectors[0]), Short(r.Sectors[1]), Short(r.Sectors[2]), i > 0 ? FormatDelta(delta) : "",
                    (r.MaxSpeed * 3.6f).ToString("0", Inv), r.Valid ? "Sí" : "No", r.SetupId);
                if (i % 2 == 1) row.style.backgroundColor = new Color(1f, 1f, 1f, 0.03f);
                if (r == best) foreach (VisualElement c in row.Children()) c.style.color = Best;
                else if (!r.Valid) foreach (VisualElement c in row.Children()) c.style.color = Dim;
                else if (i > 0) row.ElementAt(5).style.color = delta < 0f ? Faster : Slower;
                lapsTable.Add(row);
            }
            if (laps.Count == 0) lapsTable.Add(MakeLabel("Todavía no hay vueltas completas.", 18, Dim, false));

            sessionChanges.Clear();
            IReadOnlyList<SetupChange> changes = Changes;
            for (int i = 0; i < changes.Count; i++)
            {
                SetupChange c = changes[i];
                ParamDef d = CarSetup.Def(c.Param);
                sessionChanges.Add(MakeLabel($"{c.Time:HH:mm:ss}   antes de la vuelta {c.Lap}   {d.Name}: " +
                    $"{FormatValue(d, c.OldValue)} → {FormatValue(d, c.NewValue)}", 18, Text, false, "session-change-" + i));
            }
            if (changes.Count == 0) sessionChanges.Add(MakeLabel("No se tocó el setup.", 18, Dim, false));

            var names = new List<string>();
            foreach (LapRecord r in laps) names.Add(LapName(r));
            lapA.choices = names;
            lapB.choices = names;
            // B = la última; A = la mejor, o la anterior si la mejor es justo la última.
            string b = names.Count > 0 ? names[names.Count - 1] : "";
            string a = best != null ? LapName(best) : "";
            if (a == "" || a == b) a = names.Count > 1 ? names[names.Count - 2] : b;
            lapA.SetValueWithoutNotify(a);
            lapB.SetValueWithoutNotify(b);
            RefreshCompare();
        }

        private static string LapName(LapRecord r) => $"Vuelta {r.Number} ({SessionLog.FormatTime(r.Time)})";

        /// <summary>Diferencia acumulada B − A cada 100 m: positiva = B va perdiendo tiempo hasta ese punto.</summary>
        private void RefreshCompare()
        {
            compareBox.Clear();
            LapRecord a = null, b = null;
            foreach (LapRecord r in Laps)
            {
                if (LapName(r) == lapA.value) a = r;
                if (LapName(r) == lapB.value) b = r;
            }
            RefreshTelemetry(a, b);
            if (a == null || b == null || a == b)
            {
                compareBox.Add(MakeLabel("Elegí dos vueltas distintas.", 18, Dim, false));
                return;
            }
            int n = Mathf.Min(a.Checkpoints.Length, b.Checkpoints.Length);
            for (int i = 0; i < n; i++)
            {
                string where = i == n - 1 ? "Meta" : $"{(i + 1) * SessionLog.CheckpointStep:0} m";
                compareBox.Add(DiffRow(where, b.Checkpoints[i] - a.Checkpoints[i], 18, "compare-" + i));
            }
        }

        private void ShowTab(bool telemetry)
        {
            lapsView.style.display = telemetry ? DisplayStyle.None : DisplayStyle.Flex;
            telemetryView.style.display = telemetry ? DisplayStyle.Flex : DisplayStyle.None;
            HudStyle.SetActive(lapsTab, !telemetry);
            HudStyle.SetActive(telemetryTab, telemetry);
        }

        private void BuildSessionPanel(VisualElement root)
        {
            sessionPanel = new VisualElement { name = "session" };
            sessionPanel.style.position = Position.Absolute;
            sessionPanel.style.left = sessionPanel.style.right = 0;
            sessionPanel.style.top = sessionPanel.style.bottom = 0;
            sessionPanel.style.backgroundColor = new Color(0.03f, 0.03f, 0.04f, 1f);
            sessionPanel.style.paddingLeft = sessionPanel.style.paddingRight = 36;
            sessionPanel.style.paddingTop = sessionPanel.style.paddingBottom = 24;
            root.Add(sessionPanel);

            // Encabezado: título con bloque de acento, resumen, pestañas y volver
            var header = new VisualElement();
            header.style.flexDirection = FlexDirection.Row;
            header.style.justifyContent = Justify.SpaceBetween;
            header.style.alignItems = Align.FlexStart;
            sessionPanel.Add(header);
            VisualElement titleRow = HudStyle.Row(Justify.FlexStart, Align.Stretch);
            header.Add(titleRow);
            VisualElement mark = HudStyle.Box(HudStyle.Accent);
            mark.style.width = 10;
            mark.style.marginRight = 16;
            titleRow.Add(mark);
            var titles = new VisualElement();
            titleRow.Add(titles);
            Label title = HudStyle.Label("RESULTADOS DE LA SESIÓN", 38, Text, true);
            title.style.letterSpacing = 2f;
            titles.Add(title);
            sessionSummary = MakeLabel("", 18, Dim, false, "session-summary");
            sessionSummary.style.whiteSpace = WhiteSpace.Normal;
            titles.Add(sessionSummary);

            VisualElement actions = HudStyle.Row();
            header.Add(actions);
            lapsTab = HudStyle.FlatButton("Vueltas", () => ShowTab(false), "session-tab-laps");
            telemetryTab = HudStyle.FlatButton("Telemetría", () => ShowTab(true), "session-tab-telemetry");
            actions.Add(lapsTab);
            actions.Add(telemetryTab);
            Button back = HudStyle.FlatButton("Volver a boxes", CloseSession, "session-back");
            back.style.backgroundColor = HudStyle.Accent;
            back.style.borderBottomColor = HudStyle.Accent;
            back.style.marginLeft = 24;
            actions.Add(back);

            // Selector de vueltas, compartido por las dos pestañas
            VisualElement selector = HudStyle.Row();
            selector.style.backgroundColor = HudStyle.Strip;
            selector.style.marginTop = 16;
            selector.style.paddingLeft = selector.style.paddingRight = 14;
            selector.style.height = 46;
            sessionPanel.Add(selector);
            selector.Add(HudStyle.Caption("Comparar", 14, Text));
            lapA = new DropdownField("A", new List<string>(), 0);
            lapB = new DropdownField("B", new List<string>(), 0);
            lapA.name = "session-a";
            lapB.name = "session-b";
            StyleDropdown(lapA, HudStyle.LapA);
            StyleDropdown(lapB, HudStyle.LapB);
            selector.Add(lapA);
            selector.Add(lapB);
            foreach (DropdownField f in new[] { lapA, lapB }) f.RegisterValueChangedCallback(_ => RefreshCompare());

            // Pestaña Vueltas
            lapsView = new VisualElement();
            lapsView.style.flexDirection = FlexDirection.Row;
            lapsView.style.flexGrow = 1;
            lapsView.style.marginTop = 12;
            sessionPanel.Add(lapsView);

            var left = new ScrollView(ScrollViewMode.Vertical);
            left.style.flexGrow = 1;
            left.style.marginRight = 24;
            StyleScroller(left);
            lapsView.Add(left);
            left.Add(Section("Vueltas"));
            lapsTable = new VisualElement { name = "session-laps" };
            left.Add(lapsTable);
            left.Add(Section("Cambios de setup"));
            sessionChanges = new VisualElement { name = "session-changes" };
            left.Add(sessionChanges);

            var right = new VisualElement();
            right.style.width = 420;
            right.style.backgroundColor = HudStyle.Panel;
            right.style.paddingLeft = right.style.paddingRight = 14;
            right.style.paddingBottom = 10;
            lapsView.Add(right);
            right.Add(Section("B − A cada 100 m"));
            var compareScroll = new ScrollView(ScrollViewMode.Vertical);
            compareScroll.style.flexGrow = 1;
            StyleScroller(compareScroll);
            right.Add(compareScroll);
            compareBox = new VisualElement { name = "session-compare" };
            compareScroll.Add(compareBox);

            // Pestaña Telemetría: canales apilados contra la distancia
            telemetryView = new VisualElement { name = "session-telemetry" };
            telemetryView.style.flexGrow = 1;
            telemetryView.style.marginTop = 12;
            sessionPanel.Add(telemetryView);
            speedChart = new TelemetryChart("Velocidad", "chart-speed") { Unit = "km/h" };
            pedalChart = new TelemetryChart("Pedales", "chart-pedals") { Unit = "%", YMin = -100, YMax = 100, GridLines = new[] { 0f } };
            steerChart = new TelemetryChart("Volante (+ der.)", "chart-steer") { Unit = "%", YMin = -100, YMax = 100, GridLines = new[] { 0f } };
            gearChart = new TelemetryChart("Marcha", "chart-gear") { Steps = true, YMin = 0, YMax = 5, GridLines = new[] { 1f, 2f, 3f, 4f } };
            gLatChart = new TelemetryChart("G lateral", "chart-glat") { Unit = "g", Format = "0.00", YMin = -1.5f, YMax = 1.5f, GridLines = new[] { -1f, 0f, 1f } };
            deltaChart = new TelemetryChart("Diferencia B − A", "chart-delta") { Unit = "s", Format = "+0.00;-0.00;0.00", GridLines = new[] { 0f } };
            charts = new[] { speedChart, pedalChart, steerChart, gearChart, gLatChart, deltaChart };
            speedChart.style.flexGrow = 1.6f;
            foreach (TelemetryChart c in charts) telemetryView.Add(c);
            telemetryEmpty = MakeLabel("Elegí dos vueltas con telemetría.", 20, Dim, false, "telemetry-empty");
            telemetryView.Add(telemetryEmpty);
            Label axis = HudStyle.Caption("Distancia desde la meta (m) · líneas verticales cada 500 m · mové el mouse para leer valores", 12);
            axis.style.marginLeft = 150;
            telemetryView.Add(axis);
            telemetryView.RegisterCallback<PointerMoveEvent>(e =>
            {
                float d = speedChart.DistanceAt(speedChart.WorldToLocal(e.position).x);
                foreach (TelemetryChart c in charts) c.SetCursor(d);
            });
            telemetryView.RegisterCallback<PointerLeaveEvent>(_ =>
            {
                foreach (TelemetryChart c in charts) c.SetCursor(float.NaN);
            });
        }

        /// <summary>Carga las vueltas A y B en los gráficos. Diferencia: t_B(d) − t_A(d) en cada muestra de B.</summary>
        private void RefreshTelemetry(LapRecord a, LapRecord b)
        {
            bool ok = a != null && b != null && a.Telemetry != null && b.Telemetry != null
                && a.Telemetry.Length > 1 && b.Telemetry.Length > 1;
            foreach (TelemetryChart c in charts) c.style.display = ok ? DisplayStyle.Flex : DisplayStyle.None;
            telemetryEmpty.style.display = ok ? DisplayStyle.None : DisplayStyle.Flex;
            if (!ok) return;

            float length = Mathf.Max(a.LapLength, b.LapLength);
            float maxSpeed = 0f;
            foreach (LapRecord r in new[] { a, b })
                foreach (TelemetrySample s in r.Telemetry) maxSpeed = Mathf.Max(maxSpeed, s.Speed * 3.6f);
            speedChart.YMax = Mathf.Max(40f, Mathf.Ceil(maxSpeed / 20f) * 20f);
            speedChart.GridLines = new[] { 50f, 100f, 150f };

            var lapsAB = new[] { (a, "A", HudStyle.LapA), (b, "B", HudStyle.LapB) };
            var speed = new List<TelemetryChart.Series>();
            var pedals = new List<TelemetryChart.Series>();
            var steer = new List<TelemetryChart.Series>();
            var gear = new List<TelemetryChart.Series>();
            var gLat = new List<TelemetryChart.Series>();
            foreach ((LapRecord r, string n, Color color) in lapsAB)
            {
                TelemetrySample[] t = r.Telemetry;
                speed.Add(Make(t, n, color, s => s.Speed * 3.6f));
                pedals.Add(Make(t, n + " acel.", color, s => s.Throttle * 100f));
                pedals.Add(Make(t, n + " freno", color, s => -s.Brake * 100f));
                steer.Add(Make(t, n, color, s => s.Steer * 100f));
                gear.Add(Make(t, n, color, s => s.Gear));
                gLat.Add(Make(t, n, color, s => s.GLat));
            }

            var dx = new float[b.Telemetry.Length];
            var dy = new float[b.Telemetry.Length];
            float maxDelta = 0.5f;
            for (int i = 0; i < dx.Length; i++)
            {
                TelemetrySample s = b.Telemetry[i];
                dx[i] = s.Distance;
                dy[i] = s.Time - TelemetryRecorder.TimeAtDistance(a.Telemetry, s.Distance, a.LapLength, a.Time);
                maxDelta = Mathf.Max(maxDelta, Mathf.Abs(dy[i]));
            }
            deltaChart.YMax = Mathf.Ceil(maxDelta * 2f) / 2f;
            deltaChart.YMin = -deltaChart.YMax;
            var delta = new[] { new TelemetryChart.Series { X = dx, Y = dy, Color = HudStyle.LapB, Name = "B − A" } };

            foreach (TelemetryChart c in charts) c.XMax = length;
            speedChart.SetSeries(speed);
            pedalChart.SetSeries(pedals);
            steerChart.SetSeries(steer);
            gearChart.SetSeries(gear);
            gLatChart.SetSeries(gLat);
            deltaChart.SetSeries(delta);
        }

        private static TelemetryChart.Series Make(TelemetrySample[] t, string name, Color color, System.Func<TelemetrySample, float> value)
        {
            var x = new float[t.Length];
            var y = new float[t.Length];
            for (int i = 0; i < t.Length; i++) { x[i] = t[i].Distance; y[i] = value(t[i]); }
            return new TelemetryChart.Series { X = x, Y = y, Color = color, Name = name };
        }

        private static void StyleDropdown(DropdownField f, Color lapColor)
        {
            f.style.fontSize = 18;
            f.style.marginLeft = 24;
            f.style.minWidth = 340;
            Label label = f.labelElement;
            label.style.color = lapColor;
            label.style.unityFontStyleAndWeight = FontStyle.Bold;
            label.style.minWidth = 24;
            label.style.width = 24;
            VisualElement input = f.Q(className: "unity-base-popup-field__input");
            if (input != null)
            {
                input.style.backgroundColor = HudStyle.PanelDark;
                input.style.color = Text;
                HudStyle.Border(input, 0, Color.clear);
                input.style.borderBottomWidth = 3;
                input.style.borderBottomColor = lapColor;
                HudStyle.Radius(input, 0);
                input.style.height = 36;
                input.style.paddingTop = input.style.paddingBottom = 0;
                input.style.paddingLeft = 10;
            }
            VisualElement text = f.Q(className: "unity-base-popup-field__text");
            if (text != null)
            {
                text.style.fontSize = 18;
                text.style.unityTextAlign = TextAnchor.MiddleLeft;
                text.style.paddingTop = text.style.paddingBottom = 0;
                text.style.marginTop = text.style.marginBottom = 0;
                text.style.color = Text;
            }
        }

        // ---------- Utilidades ----------

        private static Label Section(string text)
        {
            Label l = HudStyle.Caption(text, 14);
            l.style.marginTop = 14;
            l.style.marginBottom = 6;
            l.style.paddingBottom = 4;
            l.style.borderBottomWidth = 1;
            l.style.borderBottomColor = HudStyle.Track;
            return l;
        }

        private static VisualElement DiffRow(string label, float delta, int size, string name)
        {
            var row = new VisualElement { name = name, pickingMode = PickingMode.Ignore };
            row.style.flexDirection = FlexDirection.Row;
            row.style.justifyContent = Justify.SpaceBetween;
            row.Add(MakeLabel(label, size, Text, false));
            Color color = delta < 0f ? Faster : delta > 0f ? Slower : Text;
            row.Add(MakeLabel(FormatDelta(delta), size, color, true));
            return row;
        }

        private static VisualElement TableRow(bool header, string name, params string[] cells)
        {
            var row = new VisualElement { name = name };
            row.style.flexDirection = FlexDirection.Row;
            row.style.paddingTop = row.style.paddingBottom = 3;
            row.style.paddingLeft = 6;
            if (header) row.style.backgroundColor = HudStyle.Strip;
            for (int i = 0; i < cells.Length; i++)
            {
                Label l = header ? HudStyle.Caption(cells[i], 14) : MakeLabel(cells[i], 20, Text, i == 1);
                l.style.width = TableWidths[i];
                row.Add(l);
            }
            return row;
        }

        /// <summary>Barra de scroll acorde al panel: pista oscura, barrita gris clara, sin flechas ni barra horizontal.</summary>
        private static void StyleScroller(ScrollView scroll)
        {
            scroll.horizontalScrollerVisibility = ScrollerVisibility.Hidden;
            Scroller bar = scroll.verticalScroller;
            bar.style.width = 10;
            bar.style.marginLeft = 6;
            bar.style.borderLeftWidth = 0;
            bar.style.backgroundColor = Color.clear;
            bar.lowButton.style.display = DisplayStyle.None;
            bar.highButton.style.display = DisplayStyle.None;

            VisualElement tracker = bar.slider.Q("unity-tracker");
            if (tracker != null)
            {
                tracker.style.backgroundColor = new Color(1f, 1f, 1f, 0.08f);
                tracker.style.borderLeftWidth = tracker.style.borderRightWidth = 0;
                tracker.style.borderTopWidth = tracker.style.borderBottomWidth = 0;
                SetRadius(tracker, 5);
            }
            VisualElement dragger = bar.slider.Q("unity-dragger");
            if (dragger != null)
            {
                dragger.style.backgroundColor = new Color(0.7f, 0.7f, 0.7f);
                dragger.style.borderLeftWidth = dragger.style.borderRightWidth = 0;
                dragger.style.borderTopWidth = dragger.style.borderBottomWidth = 0;
                dragger.style.width = 10;
                dragger.style.left = 0;
                SetRadius(dragger, 5);
            }
        }

        public static string FormatDelta(float seconds) =>
            float.IsNaN(seconds) ? "—" : (seconds >= 0f ? "+" : "−") + Mathf.Abs(seconds).ToString("0.000", Inv) + " s";

        private static string Short(float seconds) => float.IsNaN(seconds) ? "" : seconds.ToString("0.000", Inv);

        private static string FormatValue(ParamDef d, float v)
        {
            if (d.Kind != ParamKind.Number) return d.Options[Mathf.Clamp((int)v, 0, d.Options.Length - 1)];
            string text = v.ToString("0.##", Inv);
            return d.Unit.Length > 0 ? text + " " + d.Unit : text;
        }

        private static Label MakeLabel(string text, int size, Color color, bool bold, string name = null)
        {
            var l = new Label(text) { name = name };
            l.pickingMode = PickingMode.Ignore;
            l.style.fontSize = size;
            l.style.color = color;
            l.style.unityFontStyleAndWeight = bold ? FontStyle.Bold : FontStyle.Normal;
            return l;
        }

        private static void SetRadius(VisualElement e, float r)
        {
            e.style.borderTopLeftRadius = e.style.borderTopRightRadius = r;
            e.style.borderBottomLeftRadius = e.style.borderBottomRightRadius = r;
        }
    }
}
