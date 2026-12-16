using HotLaps.Physics;
using HotLaps.Track;
using HotLaps.Vehicle;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UIElements;

namespace HotLaps.UI
{
    /// <summary>
    /// HUD con UI Toolkit, sin paneles: números con sombra directo sobre la imagen. Abajo al centro marcha, velocidad,
    /// rpm y luces de cambio; arriba a la izquierda los tiempos y el mapa; abajo a la derecha las cubiertas (temperatura)
    /// y el medidor de G. Con F3 (modo debug del auto) las cubiertas muestran además la carga Fz y el deslizamiento ρ.
    /// Los tiempos aparecen solo si hay un TrackSession. Solo lee la física; H lo oculta; en boxes no se ve.
    /// </summary>
    [RequireComponent(typeof(UIDocument))]
    public sealed class CarHud : MonoBehaviour
    {
        public CarController Car;
        /// <summary>Filtro de la aceleración para el medidor de G (s).</summary>
        public float GFilterTime = 0.12f;
        /// <summary>Escala del medidor de G: el borde del círculo es este valor.</summary>
        public float GMeterRange = 1.2f;
        /// <summary>Desde acá la barra de rpm se pone amarilla; en el corte, roja y titila.</summary>
        public float ShiftLightRpm = 6500f;

        private static readonly Color Text = HudStyle.Text;
        private static readonly Color Dim = new Color(0.88f, 0.89f, 0.92f, 0.8f);   // texto secundario, se lee sobre el cielo
        private static readonly Color Green = HudStyle.Green;
        private static readonly Color Yellow = HudStyle.Yellow;
        private static readonly Color Red = HudStyle.Red;
        private static readonly Color LedOff = new Color(1f, 1f, 1f, 0.14f);
        private static readonly Color Cold = new Color(0.25f, 0.55f, 1f);
        private const int LedCount = 10;
        private const float LedSpanRpm = 2000f;   // las luces se encienden en los 2000 rpm antes del cambio
        private const int TrailLength = 20;

        private VisualElement root;
        private Label speedLabel, speedUnit, gearLabel, rpmLabel, modeLabel, gLabel;
        private BalanceGlyph balanceIcon;
        private float frontVy, rearVy;   // m/s, velocidad lateral media de cada eje (+ derecha)
        private VisualElement gDot, deltaFill, edgeFlash;
        private SlantBox rpmBar, throttleBar, brakeBar, gearPlate;
        private Label absLabel, tcLabel;
        private readonly SlantBox[] leds = new SlantBox[LedCount];
        private int lastGear = int.MinValue;
        private float gearPunch;   // 1 al cambiar de marcha, baja a 0 en ~0,25 s
        private readonly VisualElement[] trail = new VisualElement[TrailLength];
        private readonly Vector2[] trailPoints = new Vector2[TrailLength];
        private int trailHead;
        private float nextTrailTime;
        private readonly TyreGlyph[] tires = new TyreGlyph[4];
        private readonly DiscGlyph[] discs = new DiscGlyph[4];
        private readonly Label[] discTemp = new Label[4];
        private readonly Label[] tireTemp = new Label[4];
        private readonly Label[] tireInfo = new Label[4];
        private readonly Label[] brakeInfo = new Label[4];

        // Vuelta (solo si hay un TrackSession en la escena)
        private TrackSession session;
        private Pits pits;
        private VisualElement lapPanel;
        private Label lapNumberLabel, lapTimeLabel, deltaLabel, bestLabel, lastLabel, invalidLabel, idealLabel;
        private float[] storedSectors;   // mejores sectores guardados de este auto y circuito
        private VisualElement virtualMirror;
        private CarMirrors mirrors;
        private readonly Label[] sectorLabels = new Label[3];
        private readonly VisualElement[] sectorBars = new VisualElement[3];
        private TrackMap trackMap;
        private bool mapReady;   // el trazado se carga recién cuando TrackSession ya corrió su Awake

        // Cartel arriba al centro al cerrar o invalidar una vuelta
        public float BannerSeconds = 3f;
        private VisualElement banner, bannerMark;
        private Label bannerTitle, bannerDetail;
        private float bannerUntil = float.NegativeInfinity;
        private int lastBannerLap;
        private bool wasInvalid;

        private readonly BalanceDetector balance = new BalanceDetector();
        private Vector3 lastVelocity;
        private bool hasLastVelocity;
        private float gLateral, gLongitudinal;   // en g, filtrados
        // Valores mostrados, suavizados para que las barras se muevan sin saltos.
        private float shownRpm, shownThrottle, shownBrake, shownGx, shownGy;
        private const float BarTau = 0.05f;      // s
        private const float DotTau = 0.08f;      // s
        private bool visible = true;

        private void OnEnable()
        {
            if (Car == null) Car = FindFirstObjectByType<CarController>();
            session = FindFirstObjectByType<TrackSession>();
            pits = FindFirstObjectByType<Pits>();
            root = GetComponent<UIDocument>().rootVisualElement;
            HudStyle.ApplyFont(root);
            Build(root);
        }

        // ---------- Datos: solo lectura de la física ----------

        private void FixedUpdate()
        {
            if (Car == null || Car.Body == null) return;
            float dt = Time.fixedDeltaTime;
            Vector3 v = Car.Body.linearVelocity;
            if (hasLastVelocity)
            {
                // a = Δv/Δt en el marco del auto, en g; filtro de primer orden con constante GFilterTime
                Vector3 a = (v - lastVelocity) / dt;
                float lat = Vector3.Dot(a, Car.transform.right) / CarSpecs.Gravity;
                float lon = Vector3.Dot(a, Car.transform.forward) / CarSpecs.Gravity;
                float k = dt / (GFilterTime + dt);
                gLateral += (lat - gLateral) * k;
                gLongitudinal += (lon - gLongitudinal) * k;
            }
            lastVelocity = v;
            hasLastVelocity = true;

            WheelData[] w = Car.Wheels;
            if (w[0] == null) return;
            float front = 0.5f * (SlipDegrees(w[0]) + SlipDegrees(w[1]));
            float rear = 0.5f * (SlipDegrees(w[2]) + SlipDegrees(w[3]));
            balance.Update(front, rear, Car.Speed, dt);
            frontVy = 0.5f * (w[0].Vy + w[1].Vy);
            rearVy = 0.5f * (w[2].Vy + w[3].Vy);
        }

        private static float SlipDegrees(WheelData w) => Mathf.Atan(w.Tire.TanSlipAngle) * Mathf.Rad2Deg;

        private Label compoundLabel;

        private void Update()
        {
            if (!PhotoMode.Active && Keyboard.current != null && Keyboard.current.hKey.wasPressedThisFrame) visible = !visible;
            bool show = visible && !(pits != null && pits.InPits) && !LapReplay.Active && !PhotoMode.Active;
            root.style.display = show ? DisplayStyle.Flex : DisplayStyle.None;
            if (!show || Car == null || Car.Wheels[0] == null) return;

            // Velocidad, marcha, caja y rpm
            speedLabel.text = Mathf.RoundToInt(GameSettings.DisplaySpeed(Car.Speed)).ToString();
            speedUnit.text = GameSettings.SpeedUnit;
            int gear = Car.Powertrain.Gear;
            gearLabel.text = gear == -1 ? "R" : gear == 0 ? "N" : gear.ToString();
            // Golpe al cambiar: escala 1 + 0,3·p, con p que decae exponencialmente (τ = 0,08 s)
            if (gear != lastGear) { if (lastGear != int.MinValue) gearPunch = 1f; lastGear = gear; }
            gearPunch *= Mathf.Exp(-Time.unscaledDeltaTime / 0.08f);
            gearLabel.style.scale = new Scale(Vector2.one * (1f + 0.3f * gearPunch));
            modeLabel.text = Car.Powertrain.Automatic ? "rpm · auto" : "rpm · manual";
            float rpm = Car.Powertrain.EngineRpm;
            rpmLabel.text = (Mathf.RoundToInt(rpm / 10f) * 10).ToString();
            float dt = Time.unscaledDeltaTime;
            shownRpm = HudStyle.Smooth(shownRpm, rpm, BarTau, dt);
            rpmBar.Fill = shownRpm / CarSpecs.RedlineRpm;
            bool atLimiter = rpm >= CarSpecs.RedlineRpm - 50f;
            bool blink = Mathf.Repeat(Time.unscaledTime, 0.2f) < 0.1f;
            Color rpmColor = atLimiter ? Red : rpm >= ShiftLightRpm ? Yellow : Text;
            rpmBar.Color = rpmColor;
            rpmLabel.style.color = rpmColor;
            // En el corte los bordes de la pantalla destellan en rojo al ritmo de las luces
            edgeFlash.style.opacity = atLimiter && blink ? 1f : 0f;

            // Luces de cambio: la luz i se prende en ShiftLightRpm − LedSpanRpm + (i + 1)·LedSpanRpm/LedCount
            // (la última justo en el cambio); en el corte titilan todas en azul.
            for (int i = 0; i < LedCount; i++)
            {
                float on = ShiftLightRpm - LedSpanRpm + (i + 1) * LedSpanRpm / LedCount;
                Color lit = atLimiter ? HudStyle.Blue : LedColor(i);
                leds[i].Color = atLimiter ? (blink ? lit : LedOff) : rpm >= on ? lit : LedOff;
            }

            // Pedales que recibe el auto
            CarControls c = Car.LastControls;
            shownThrottle = HudStyle.Smooth(shownThrottle, Mathf.Clamp01(c.Throttle), BarTau, dt);
            shownBrake = HudStyle.Smooth(shownBrake, Mathf.Clamp01(c.Brake), BarTau, dt);
            throttleBar.Fill = shownThrottle;
            brakeBar.Fill = shownBrake;

            // Ayudas: se ven solo si están activadas en el setup y se encienden mientras intervienen, con los mismos
            // umbrales de BrakeModel (ABS: alguna rueda con κ < −0,15 frenando; TC: trasera con κ > 0,15 acelerando).
            CarSetup setup = Car.Setup;
            bool absActing = false;
            for (int i = 0; i < 4; i++) absActing |= Car.Wheels[i].Tire.SlipRatio < BrakeModel.AbsSlipThreshold;
            absActing &= c.Brake > 0.05f;
            bool tcActing = c.Throttle > 0.05f && Mathf.Max(Car.Wheels[2].Tire.SlipRatio, Car.Wheels[3].Tire.SlipRatio) > BrakeModel.TcSlipThreshold;
            Assist(absLabel, setup.Abs, absActing);
            Assist(tcLabel, setup.TractionControl, tcActing);

            // Medidor de G: punto dentro del círculo (derecha = G lateral positiva, arriba = aceleración),
            // con un rastro de los últimos segundos (una marca cada 50 ms).
            float gx = Mathf.Clamp(gLateral / GMeterRange, -1f, 1f);
            float gy = Mathf.Clamp(gLongitudinal / GMeterRange, -1f, 1f);
            shownGx = HudStyle.Smooth(shownGx, gx, DotTau, dt);
            shownGy = HudStyle.Smooth(shownGy, gy, DotTau, dt);
            gDot.style.left = Length.Percent(50f + shownGx * 50f);
            gDot.style.top = Length.Percent(50f - shownGy * 50f);
            if (Time.unscaledTime >= nextTrailTime)
            {
                nextTrailTime = Time.unscaledTime + 0.05f;
                trailHead = (trailHead + 1) % TrailLength;
                trailPoints[trailHead] = new Vector2(gx, gy);
                for (int i = 0; i < TrailLength; i++)
                {
                    Vector2 p = trailPoints[(trailHead - i + TrailLength) % TrailLength];
                    trail[i].style.left = Length.Percent(50f + p.x * 50f);
                    trail[i].style.top = Length.Percent(50f - p.y * 50f);
                    trail[i].style.opacity = 0.5f * (1f - (float)i / TrailLength);
                }
            }
            // |a| = √(lat² + lon²), en g
            gLabel.text = new Vector2(gLateral, gLongitudinal).magnitude.ToString("0.00", Inv) + " g";

            // Cubiertas: color y número = temperatura de la banda; abajo, lo que está haciendo la rueda.
            TireModel tire = TireModel.Default;
            bool debug = Car.ShowDebug;
            for (int i = 0; i < 4; i++)
            {
                WheelData w = Car.Wheels[i];
                bool hasTemp = !float.IsNaN(w.Temperature);
                tires[i].Color = hasTemp ? TempColor(w.Temperature) : new Color(0.55f, 0.56f, 0.6f);
                tireTemp[i].text = hasTemp ? $"{Mathf.RoundToInt(w.Temperature)}°" : "--";
                WheelCondition condition = DrivingIndicators.Classify(w.Grounded, w.Tire.AngularVelocity, w.Vx,
                    w.Tire.SlipRatio, tire.PeakSlipRatio);
                string state = !w.Grounded ? "aire" : condition == WheelCondition.Locked ? "bloqueada"
                    : condition == WheelCondition.Spinning ? "patina" : "";
                tires[i].Dirt = w.Dirt;
                if (w.Dirt > 0.02f) state = $"tierra {Mathf.RoundToInt(w.Dirt * 100f)}%" + (state.Length > 0 ? " · " + state : "");
                if (debug)
                {
                    float rho = tire.CombinedSlip(w.Tire.SlipRatio, w.Tire.TanSlipAngle);
                    state = $"{Mathf.RoundToInt(w.Fz)} N  ρ {rho * 100f:0}%" + (state.Length > 0 ? "\n" + state : "");
                }
                tireInfo[i].text = state;
                // Disco y pastilla (Fase 9h): el disco se pinta por banda de temperatura y lleva el número al lado
                bool hasBrake = !float.IsNaN(w.BrakeTemperature);
                discs[i].style.display = discTemp[i].style.display = brakeInfo[i].style.display =
                    hasBrake ? DisplayStyle.Flex : DisplayStyle.None;
                if (hasBrake)
                {
                    Color color = BrakeColor(w.BrakeTemperature);
                    discs[i].Color = color;
                    discTemp[i].text = $"{Mathf.RoundToInt(w.BrakeTemperature)}°";
                    discTemp[i].style.color = color;
                    brakeInfo[i].text = $"pastilla {Mathf.RoundToInt(100f * w.PadLeft / BrakeThermal.PadThickness)}%";
                }
                tireInfo[i].style.color = debug ? Text : Yellow;
            }

            UpdateLap();
            UpdateVirtualMirror();
            UpdateCompound();

            balanceIcon.style.display = GameSettings.BalanceIcon ? DisplayStyle.Flex : DisplayStyle.None;
            float slide = balance.Current == Balance.Oversteer ? rearVy : frontVy;
            balanceIcon.Show(balance.Current, Mathf.Sign(slide), dt);
        }

        /// <summary>Espejo virtual (V): la imagen de CarMirrors arriba al centro, dada vuelta como en un espejo.</summary>
        private void UpdateVirtualMirror()
        {
            if (mirrors == null) mirrors = Car.GetComponent<CarMirrors>();
            RenderTexture texture = mirrors != null ? mirrors.VirtualTexture : null;
            virtualMirror.style.display = texture != null ? DisplayStyle.Flex : DisplayStyle.None;
            if (texture != null) virtualMirror.style.backgroundImage = Background.FromRenderTexture(texture);
        }

        private void UpdateLap()
        {
            if (session == null || session.Timer == null)
            {
                lapPanel.style.display = DisplayStyle.None;
                return;
            }
            lapPanel.style.display = DisplayStyle.Flex;
            LapTimer timer = session.Timer;
            float now = session.Time;
            if (!mapReady && session.Path != null) { trackMap.SetPath(session.Path, session.Definition.FinishDistance); mapReady = true; }
            trackMap.SetCar(Car.transform.position);
            UpdateBanner(timer);

            if (!timer.Running)
            {
                lapNumberLabel.text = "Vuelta de salida";
                lapTimeLabel.text = "-:--.---";
            }
            else
            {
                lapNumberLabel.text = $"Vuelta {timer.LapNumber}";
                lapTimeLabel.text = FormatTime(timer.CurrentLapTime(now));
            }

            // Delta contra la mejor vuelta: verde si se va ganando, rojo si se pierde.
            float delta = timer.Delta(now);
            deltaLabel.text = float.IsNaN(delta) ? "" : delta.ToString("+0.000;-0.000", Inv);
            deltaLabel.style.color = delta <= 0f ? Green : Red;
            // Crece cuando se gana tiempo: escala 1 + 0,35·min(1, −Δ / 1 s)
            deltaLabel.style.scale = new Scale(Vector2.one * (1f + 0.35f * Mathf.Clamp01(float.IsNaN(delta) ? 0f : -delta)));
            // Barra de delta: desde el centro, a la izquierda (verde) si se gana, a la derecha (roja) si se pierde;
            // llena a ±1 s.
            float fraction = float.IsNaN(delta) ? 0f : Mathf.Clamp(delta, -1f, 1f) * 0.5f;
            deltaFill.style.left = Length.Percent(50f + Mathf.Min(0f, fraction) * 100f);
            deltaFill.style.width = Length.Percent(Mathf.Abs(fraction) * 100f);
            deltaFill.style.backgroundColor = delta <= 0f ? Green : Red;

            bestLabel.text = timer.BestLap.HasValue ? "Mejor  " + FormatTime(timer.BestLap.Value.Time) : "";
            if (timer.LastLap.HasValue)
            {
                LapResult last = timer.LastLap.Value;
                lastLabel.text = "Última  " + FormatTime(last.Time) + (last.Valid ? "" : " ✕");
            }
            else lastLabel.text = "";

            if (storedSectors == null)
                storedSectors = Logging.LapHistory.Load(Logging.LapHistory.PathFor(session.TrackId)).BestSectorTimes();
            float ideal = Logging.LapHistory.IdealLap(storedSectors, timer.BestSectors);
            idealLabel.text = float.IsNaN(ideal) ? "" : "Ideal  " + FormatTime(ideal);

            for (int i = 0; i < 3; i++)
            {
                float current = timer.CurrentSectors[i];
                // Sector en curso vacío: se muestra el de la última vuelta en gris.
                bool fromLast = float.IsNaN(current) && timer.LastLap.HasValue;
                float value = fromLast ? timer.LastLap.Value.Sectors[i] : current;
                float best = timer.BestSectors[i];
                sectorLabels[i].text = $"S{i + 1}  " + (float.IsNaN(value) ? "--.---" : value.ToString("0.000", Inv));
                // Colores de transmisión: violeta = mejor de la sesión, verde = mejor que la vuelta anterior,
                // amarillo = más lento. Línea apagada si es el de la vuelta anterior o todavía no se cerró.
                Color color = HudStyle.Track;
                if (!fromLast && !float.IsNaN(value))
                {
                    float previous = timer.LastLap.HasValue ? timer.LastLap.Value.Sectors[i] : float.NaN;
                    color = float.IsNaN(best) || value <= best ? HudStyle.Purple
                        : !float.IsNaN(previous) && value < previous ? Green : Yellow;
                }
                sectorBars[i].style.backgroundColor = color;
                sectorLabels[i].style.color = fromLast || float.IsNaN(value) ? Dim : Text;
            }

            bool invalid = timer.Running && timer.CurrentInvalid;
            invalidLabel.style.display = invalid || session.OffTrack ? DisplayStyle.Flex : DisplayStyle.None;
            invalidLabel.text = invalid ? $"Vuelta inválida: {timer.InvalidReason}" : "Fuera de pista";
        }

        /// <summary>
        /// Cartel de transmisión: violeta con la nueva mejor vuelta, gris con una vuelta normal (y su diferencia con
        /// la mejor), rojo al invalidar la vuelta en curso. Se mira la última vuelta del cronómetro en cada cuadro.
        /// </summary>
        private void UpdateBanner(LapTimer timer)
        {
            if (timer.LastLap.HasValue && timer.LastLap.Value.Number != lastBannerLap)
            {
                LapResult lap = timer.LastLap.Value;
                lastBannerLap = lap.Number;
                bool best = lap.Valid && timer.BestLap.HasValue && timer.BestLap.Value.Number == lap.Number;
                if (!lap.Valid) ShowBanner(HudStyle.Red, $"Vuelta {lap.Number} inválida", FormatTime(lap.Time));
                else if (best) ShowBanner(HudStyle.Purple, "Nueva mejor vuelta", $"Vuelta {lap.Number}   {FormatTime(lap.Time)}");
                else
                {
                    float gap = timer.BestLap.HasValue ? lap.Time - timer.BestLap.Value.Time : float.NaN;
                    ShowBanner(HudStyle.Strip, $"Vuelta {lap.Number}   {FormatTime(lap.Time)}",
                        float.IsNaN(gap) ? "" : "vs mejor " + gap.ToString("+0.000;-0.000", Inv));
                }
            }
            bool invalid = timer.Running && timer.CurrentInvalid;
            if (invalid && !wasInvalid) ShowBanner(HudStyle.Red, "Vuelta inválida", timer.InvalidReason);
            wasInvalid = invalid;

            // Visible BannerSeconds y se desvanece en 0,3 s
            float left = bannerUntil - Time.unscaledTime;
            float shown = BannerSeconds - left;   // s desde que apareció
            float slideIn = 1f - Mathf.Clamp01(shown / 0.25f);
            slideIn *= slideIn;                   // entra rápido y frena al llegar (curva cuadrática)
            banner.style.opacity = Mathf.Clamp01(left / 0.3f) * (1f - slideIn);
            banner.style.translate = new Translate(Length.Percent(-50), -24f * slideIn);
            banner.style.display = left > 0f ? DisplayStyle.Flex : DisplayStyle.None;
        }

        /// <summary>Cartel gris arriba al centro con un aviso de otro componente (por ejemplo, la trazada).</summary>
        public void Announce(string title, string detail) => ShowBanner(HudStyle.Strip, title, detail);

        private void ShowBanner(Color color, string title, string detail)
        {
            bannerMark.style.backgroundColor = color == HudStyle.Strip ? HudStyle.Accent : color;
            banner.style.backgroundColor = color == HudStyle.Strip ? HudStyle.PanelDark : color;
            bannerTitle.text = title;
            bannerDetail.text = detail;
            bannerDetail.style.display = string.IsNullOrEmpty(detail) ? DisplayStyle.None : DisplayStyle.Flex;
            bannerUntil = Time.unscaledTime + BannerSeconds;
        }

        /// <summary>Tiempos con punto decimal (m:ss.fff) aunque Windows esté en español.</summary>
        private static readonly System.Globalization.CultureInfo Inv = System.Globalization.CultureInfo.InvariantCulture;

        /// <summary>m:ss.fff</summary>
        private static string FormatTime(float seconds)
        {
            if (float.IsNaN(seconds) || seconds < 0f) return "-:--.---";
            int minutes = (int)(seconds / 60f);
            return minutes + ":" + (seconds - minutes * 60f).ToString("00.000", Inv);
        }

        /// <summary>
        /// Color de la banda: azul hasta 45 °C, verde en la ventana óptima (60 a 80 °C, alrededor de los 70 °C de
        /// TireThermal), amarillo a 90 °C y rojo desde 100 °C. Entre esos puntos se interpola.
        /// </summary>
        private static Color TempColor(float t)
        {
            if (t < 60f) return Color.Lerp(Cold, Green, Mathf.InverseLerp(45f, 60f, t));
            if (t <= 80f) return Green;
            if (t < 90f) return Color.Lerp(Green, Yellow, Mathf.InverseLerp(80f, 90f, t));
            return Color.Lerp(Yellow, Red, Mathf.InverseLerp(90f, 100f, t));
        }

        /// <summary>Color del disco por banda (BrakeThermal.BandOf): azul, gris, naranja y rojo brillante.</summary>
        private static Color BrakeColor(float t)
        {
            switch (BrakeThermal.BandOf(t))
            {
                case BrakeThermal.Band.Cold: return Cold;
                case BrakeThermal.Band.Normal: return new Color(0.66f, 0.68f, 0.72f);
                case BrakeThermal.Band.Hot: return new Color(1f, 0.55f, 0.05f);
                default: return new Color(1f, 0.12f, 0.06f);
            }
        }

        /// <summary>Como en un tablero real: cuatro verdes, tres amarillas y tres rojas.</summary>
        private static Color LedColor(int i) => i < 4 ? Green : i < 7 ? Yellow : Red;

        // ---------- Armado de la interfaz ----------

        private void Build(VisualElement r)
        {
            r.Clear();
            r.pickingMode = PickingMode.Ignore;
            r.style.position = Position.Absolute;
            r.style.left = r.style.right = r.style.top = r.style.bottom = 0;

            // Espejo virtual: 480 × 120, dado vuelta en x (es un espejo)
            virtualMirror = new VisualElement { name = "virtual-mirror", pickingMode = PickingMode.Ignore };
            virtualMirror.style.position = Position.Absolute;
            virtualMirror.style.top = 14;
            virtualMirror.style.left = Length.Percent(50);
            virtualMirror.style.width = 480;
            virtualMirror.style.height = 120;
            virtualMirror.style.translate = new Translate(Length.Percent(-50), 0);
            virtualMirror.style.scale = new Scale(new Vector2(-1f, 1f));
            virtualMirror.style.borderTopWidth = virtualMirror.style.borderBottomWidth =
                virtualMirror.style.borderLeftWidth = virtualMirror.style.borderRightWidth = 3;
            virtualMirror.style.borderTopColor = virtualMirror.style.borderBottomColor =
                virtualMirror.style.borderLeftColor = virtualMirror.style.borderRightColor = new Color(0.05f, 0.05f, 0.06f, 1f);
            HudStyle.Radius(virtualMirror, 14f);
            virtualMirror.style.display = DisplayStyle.None;
            r.Add(virtualMirror);

            BuildBanner(r);
            BuildTiming(r);
            BuildDash(r);
            BuildRightCluster(r);
        }

        /// <summary>Arriba a la izquierda: vuelta, tiempo grande con el delta al lado, sectores, referencias y mapa.</summary>
        private void BuildTiming(VisualElement r)
        {
            lapPanel = new VisualElement { pickingMode = PickingMode.Ignore };
            lapPanel.style.position = Position.Absolute;
            lapPanel.style.top = 28;
            lapPanel.style.left = 36;
            lapPanel.style.width = 340;
            r.Add(lapPanel);

            lapNumberLabel = HudStyle.Shadow(HudStyle.Label("", 18, Dim));
            lapPanel.Add(lapNumberLabel);

            VisualElement timeRow = HudStyle.Row(Justify.FlexStart, Align.FlexEnd);
            lapPanel.Add(timeRow);
            lapTimeLabel = Italic(HudStyle.Shadow(HudStyle.Label("", 52, Text, true)));
            timeRow.Add(lapTimeLabel);
            deltaLabel = Italic(HudStyle.Shadow(HudStyle.Label("", 28, Green, true)));
            deltaLabel.style.transformOrigin = new TransformOrigin(Length.Percent(0), Length.Percent(100));
            deltaLabel.style.marginLeft = 16;
            deltaLabel.style.marginBottom = 7;
            timeRow.Add(deltaLabel);

            var deltaBar = HudStyle.Box(new Color(1f, 1f, 1f, 0.16f));
            deltaBar.style.width = 320;
            deltaBar.style.height = 4;
            deltaBar.style.marginTop = 2;
            HudStyle.Radius(deltaBar, 2);
            lapPanel.Add(deltaBar);
            deltaFill = HudStyle.Fill(Green);
            deltaFill.style.top = deltaFill.style.bottom = 0;
            HudStyle.Radius(deltaFill, 2);
            deltaBar.Add(deltaFill);
            VisualElement zero = HudStyle.Fill(Text);
            zero.style.left = Length.Percent(50);
            zero.style.top = -3;
            zero.style.bottom = -3;
            zero.style.width = 2;
            deltaBar.Add(zero);

            VisualElement sectors = HudStyle.Row(Justify.FlexStart, Align.FlexStart);
            sectors.style.marginTop = 6;
            lapPanel.Add(sectors);
            for (int i = 0; i < 3; i++)
            {
                var cell = new VisualElement { pickingMode = PickingMode.Ignore };
                cell.style.width = 104;
                cell.style.marginRight = 8;
                sectors.Add(cell);
                sectorLabels[i] = HudStyle.Shadow(HudStyle.Label("", 18, Dim));
                cell.Add(sectorLabels[i]);
                sectorBars[i] = HudStyle.Box(HudStyle.Track);
                sectorBars[i].style.height = 3;
                sectorBars[i].style.marginTop = 3;
                HudStyle.Radius(sectorBars[i], 1.5f);
                cell.Add(sectorBars[i]);
            }

            VisualElement refs = HudStyle.Row();
            refs.style.marginTop = 8;
            lapPanel.Add(refs);
            bestLabel = HudStyle.Shadow(HudStyle.Label("", 17, HudStyle.Purple, true));
            bestLabel.style.marginRight = 18;
            refs.Add(bestLabel);
            lastLabel = HudStyle.Shadow(HudStyle.Label("", 17, Dim));
            refs.Add(lastLabel);

            idealLabel = HudStyle.Shadow(HudStyle.Label("", 17, Text));
            lapPanel.Add(idealLabel);
            invalidLabel = HudStyle.Shadow(HudStyle.Label("", 18, Red, true));
            invalidLabel.style.marginTop = 8;
            invalidLabel.style.whiteSpace = WhiteSpace.Normal;
            lapPanel.Add(invalidLabel);

            // Mapa sin caja: el trazado ya tiene su borde negro.
            trackMap = new TrackMap();
            trackMap.style.width = 250;
            trackMap.style.height = 190;
            trackMap.style.marginTop = 10;
            trackMap.style.marginLeft = -12;   // el mapa deja 12 px de margen propio
            lapPanel.Add(trackMap);
        }

        private void BuildBanner(VisualElement r)
        {
            banner = HudStyle.Row(Justify.FlexStart, Align.Stretch);
            banner.style.position = Position.Absolute;
            banner.style.top = 28;
            banner.style.left = Length.Percent(50);
            banner.style.translate = new Translate(Length.Percent(-50), 0);
            banner.style.minWidth = 420;
            banner.style.height = 60;
            banner.style.display = DisplayStyle.None;
            HudStyle.Radius(banner, 6);
            banner.style.overflow = Overflow.Hidden;
            r.Add(banner);
            bannerMark = HudStyle.Box(HudStyle.Accent);
            bannerMark.style.width = 6;
            banner.Add(bannerMark);
            var texts = new VisualElement { pickingMode = PickingMode.Ignore };
            texts.style.justifyContent = Justify.Center;
            texts.style.paddingLeft = 18;
            texts.style.paddingRight = 26;
            banner.Add(texts);
            bannerTitle = HudStyle.Label("", 26, Color.white, true);
            texts.Add(bannerTitle);
            bannerDetail = HudStyle.Label("", 17, new Color(1f, 1f, 1f, 0.85f));
            texts.Add(bannerDetail);
        }

        /// <summary>
        /// Abajo al centro: luces de cambio arriba; debajo velocidad, marcha grande y rpm, y una barra fina de rpm.
        /// Freno y acelerador son dos barras finas a los costados.
        /// </summary>
        /// <summary>Compuesto puesto, agua bajo las ruedas y banda de la goma más gastada.</summary>
        private void UpdateCompound()
        {
            float water = 0f, wear = 0f;
            foreach (WheelData w in Car.Wheels)
            {
                water += w.Water * 0.25f;
                wear = Mathf.Max(wear, w.TreadWear);
            }
            Compound compound = Car.Setup.Compound;
            compoundLabel.text = $"{TireCompound.Names[(int)compound].ToUpperInvariant()} · AGUA {Mathf.RoundToInt(water * 100f)}%"
                + $" · BANDA {Mathf.FloorToInt((1f - wear) * 100f)}%";
            // En amarillo si hay un compuesto claramente mejor para esta agua
            compoundLabel.style.color = TireCompound.GripAt(TireCompound.Best(water), water)
                - TireCompound.GripAt(compound, water) > 0.05f ? Yellow : Text;
        }

        private void BuildDash(VisualElement r)
        {
            // Destello rojo en los bordes de la pantalla (limitador)
            edgeFlash = new VisualElement { pickingMode = PickingMode.Ignore };
            edgeFlash.style.position = Position.Absolute;
            edgeFlash.style.left = edgeFlash.style.right = edgeFlash.style.top = edgeFlash.style.bottom = 0;
            HudStyle.Border(edgeFlash, 10f, new Color(1f, 0.08f, 0.05f, 0.55f));
            edgeFlash.style.opacity = 0f;
            r.Add(edgeFlash);

            VisualElement dash = HudStyle.Row(Justify.Center, Align.FlexEnd);
            dash.style.position = Position.Absolute;
            dash.style.bottom = 28;
            dash.style.left = Length.Percent(50);
            dash.style.translate = new Translate(Length.Percent(-50), 0);
            r.Add(dash);

            dash.Add(Pedal(Red, out brakeBar));

            var center = new VisualElement { pickingMode = PickingMode.Ignore };
            center.style.width = 520;
            center.style.marginLeft = center.style.marginRight = 12;
            dash.Add(center);

            // Luces de cambio a todo el ancho, en paralelogramos
            VisualElement ledRow = HudStyle.Row(Justify.SpaceBetween);
            ledRow.style.height = 14;
            ledRow.style.marginBottom = 2;
            center.Add(ledRow);
            for (int i = 0; i < LedCount; i++)
            {
                leds[i] = new SlantBox(LedOff, 6f);
                leds[i].style.flexGrow = 1;
                leds[i].style.height = Length.Percent(100);
                leds[i].style.marginLeft = leds[i].style.marginRight = 1.5f;
                ledRow.Add(leds[i]);
            }

            VisualElement main = HudStyle.Row(Justify.SpaceBetween, Align.FlexEnd);
            center.Add(main);

            var speedCol = new VisualElement { pickingMode = PickingMode.Ignore };
            speedCol.style.width = 180;
            speedCol.style.alignItems = Align.FlexEnd;
            speedCol.style.marginBottom = 6;
            main.Add(speedCol);
            speedLabel = Italic(HudStyle.Shadow(HudStyle.Label("0", 76, Text, true)));
            speedLabel.style.marginBottom = -10;
            speedCol.Add(speedLabel);
            speedUnit = Italic(HudStyle.Shadow(HudStyle.Label("km/h", 17, Dim, true)));
            speedCol.Add(speedUnit);

            // Marcha sobre una placa roja inclinada
            var gearBox = new VisualElement { pickingMode = PickingMode.Ignore };
            gearBox.style.width = 132;
            gearBox.style.height = 128;
            main.Add(gearBox);
            gearPlate = new SlantBox(HudStyle.Accent, 22f);
            gearPlate.style.position = Position.Absolute;
            gearPlate.style.left = 0;
            gearPlate.style.right = 0;
            gearPlate.style.top = 18;
            gearPlate.style.bottom = 4;
            gearBox.Add(gearPlate);
            gearLabel = Italic(HudStyle.Shadow(HudStyle.Label("1", 124, Color.white, true), 10f));
            gearLabel.style.position = Position.Absolute;
            gearLabel.style.left = gearLabel.style.right = 0;
            gearLabel.style.bottom = -14;
            gearLabel.style.unityTextAlign = TextAnchor.LowerCenter;
            gearLabel.style.transformOrigin = new TransformOrigin(Length.Percent(50), Length.Percent(80));
            gearBox.Add(gearLabel);

            var rpmCol = new VisualElement { pickingMode = PickingMode.Ignore };
            rpmCol.style.width = 180;
            rpmCol.style.alignItems = Align.FlexStart;
            rpmCol.style.marginBottom = 6;
            main.Add(rpmCol);
            rpmLabel = Italic(HudStyle.Shadow(HudStyle.Label("850", 40, Text, true)));
            rpmCol.Add(rpmLabel);
            modeLabel = Italic(HudStyle.Shadow(HudStyle.Label("rpm · auto", 17, Dim, true)));
            rpmCol.Add(modeLabel);

            rpmBar = new SlantBox(Text, 8f) { TrackColor = new Color(1f, 1f, 1f, 0.16f) };
            rpmBar.style.height = 10;
            rpmBar.style.marginTop = 6;
            center.Add(rpmBar);
            var marker = new SlantBox(Red, 8f);
            marker.style.position = Position.Absolute;
            marker.style.left = Length.Percent(ShiftLightRpm / CarSpecs.RedlineRpm * 100f);
            marker.style.top = -3;
            marker.style.bottom = -3;
            marker.style.width = 10;
            rpmBar.Add(marker);

            dash.Add(Pedal(Green, out throttleBar));

            // Aviso de balance, a la derecha del tablero (del lado del control de tracción)
            balanceIcon = new BalanceGlyph { name = "balance" };
            balanceIcon.style.width = 70;
            balanceIcon.style.height = 104;
            balanceIcon.style.marginLeft = 40;
            dash.Add(balanceIcon);

            // ABS y TC sobre las luces de cambio, a los costados
            absLabel = AssistTag("ABS");
            absLabel.style.left = -60;
            center.Add(absLabel);
            tcLabel = AssistTag("TC");
            tcLabel.style.right = -60;
            center.Add(tcLabel);
        }

        /// <summary>Negrita en itálica: le da la inclinación de transmisión a los números.</summary>
        private static Label Italic(Label l)
        {
            l.style.unityFontStyleAndWeight = FontStyle.BoldAndItalic;
            return l;
        }

        private static Label AssistTag(string text)
        {
            Label l = HudStyle.Shadow(HudStyle.Label(text, 16, Dim, true));
            l.style.position = Position.Absolute;
            l.style.top = -5;
            l.style.width = 50;
            l.style.unityTextAlign = TextAnchor.MiddleCenter;
            return l;
        }

        /// <summary>Apagada si la ayuda no está en el setup; tenue si está; amarilla mientras actúa.</summary>
        private static void Assist(Label l, bool enabledInSetup, bool acting)
        {
            l.style.display = enabledInSetup ? DisplayStyle.Flex : DisplayStyle.None;
            l.style.color = acting ? Yellow : new Color(1f, 1f, 1f, 0.35f);
        }

        private static VisualElement Pedal(Color color, out SlantBox bar)
        {
            bar = new SlantBox(color, 5f) { Vertical = true, TrackColor = new Color(1f, 1f, 1f, 0.16f), Fill = 0f };
            bar.style.width = 14;
            bar.style.height = 110;
            bar.style.marginBottom = 4;
            return bar;
        }

        /// <summary>Abajo a la derecha: el auto visto de arriba con las cuatro cubiertas, y el medidor de G.</summary>
        private void BuildRightCluster(VisualElement r)
        {
            compoundLabel = HudStyle.Shadow(HudStyle.Label("", 16, Text, true));
            compoundLabel.style.position = Position.Absolute;
            compoundLabel.style.right = 36;
            compoundLabel.style.bottom = 238;
            r.Add(compoundLabel);

            VisualElement right = HudStyle.Row(Justify.FlexEnd, Align.FlexEnd);
            right.style.position = Position.Absolute;
            right.style.bottom = 56;   // deja libre la barra de botones del mando
            right.style.right = 36;
            r.Add(right);

            // Medidor de G
            var gCol = new VisualElement { pickingMode = PickingMode.Ignore };
            gCol.style.alignItems = Align.Center;
            gCol.style.marginRight = 28;
            right.Add(gCol);
            var gCircle = new VisualElement { pickingMode = PickingMode.Ignore };
            gCircle.style.width = gCircle.style.height = 110;
            HudStyle.Radius(gCircle, 55);
            HudStyle.Border(gCircle, 1.5f, new Color(1f, 1f, 1f, 0.35f));
            gCircle.style.backgroundColor = new Color(0f, 0f, 0f, 0.25f);
            gCol.Add(gCircle);
            VisualElement hLine = HudStyle.Fill(HudStyle.Track);
            hLine.style.left = hLine.style.right = 0;
            hLine.style.top = Length.Percent(50);
            hLine.style.height = 1;
            gCircle.Add(hLine);
            VisualElement vLine = HudStyle.Fill(HudStyle.Track);
            vLine.style.top = vLine.style.bottom = 0;
            vLine.style.left = Length.Percent(50);
            vLine.style.width = 1;
            gCircle.Add(vLine);
            for (int i = 0; i < TrailLength; i++)
            {
                trail[i] = Dot(5, Yellow);
                gCircle.Add(trail[i]);
            }
            gDot = Dot(12, Yellow);
            HudStyle.Border(gDot, 2, Color.black);
            gCircle.Add(gDot);
            gLabel = HudStyle.Shadow(HudStyle.Label("0.00 g", 16, Dim));
            gLabel.style.marginTop = 6;
            gCol.Add(gLabel);

            // Auto visto de arriba: carrocería en línea fina, cubiertas pintadas por temperatura y los discos adentro.
            var car = new VisualElement { pickingMode = PickingMode.Ignore };
            car.style.width = 360;
            car.style.height = 176;
            right.Add(car);
            var body = new VisualElement { pickingMode = PickingMode.Ignore };
            body.style.position = Position.Absolute;
            body.style.left = 146;
            body.style.width = 68;
            body.style.top = 4;
            body.style.bottom = 4;
            HudStyle.Radius(body, 20);
            HudStyle.Border(body, 1.5f, new Color(1f, 1f, 1f, 0.35f));
            body.style.backgroundColor = new Color(0f, 0f, 0f, 0.25f);
            car.Add(body);
            for (int i = 0; i < 4; i++)
            {
                bool front = i < 2, isLeft = i % 2 == 0;
                float top = front ? 12 : 112;
                tires[i] = new TyreGlyph();
                Place(tires[i], isLeft ? 94 : 244, top, 22, 48);
                car.Add(tires[i]);
                discs[i] = new DiscGlyph { CaliperOnRight = isLeft };   // el caliper mira al centro del auto
                Place(discs[i], isLeft ? 118 : 206, top + 6, 36, 36);
                car.Add(discs[i]);

                var labels = new VisualElement { pickingMode = PickingMode.Ignore };
                labels.style.position = Position.Absolute;
                labels.style.top = front ? 6 : 106;
                labels.style.width = 90;
                labels.style.alignItems = isLeft ? Align.FlexEnd : Align.FlexStart;
                labels.style.left = isLeft ? 0 : 270;
                car.Add(labels);
                tireTemp[i] = Italic(HudStyle.Shadow(HudStyle.Label("--", 25, Text, true)));
                labels.Add(tireTemp[i]);
                discTemp[i] = HudStyle.Shadow(HudStyle.Label("", 15, Dim, true));
                labels.Add(discTemp[i]);
                brakeInfo[i] = HudStyle.Shadow(HudStyle.Label("", 12, Dim));
                brakeInfo[i].style.whiteSpace = WhiteSpace.NoWrap;
                labels.Add(brakeInfo[i]);
                tireInfo[i] = HudStyle.Shadow(HudStyle.Label("", 13, Yellow));
                tireInfo[i].style.unityTextAlign = isLeft ? TextAnchor.UpperRight : TextAnchor.UpperLeft;
                tireInfo[i].style.whiteSpace = WhiteSpace.NoWrap;
                labels.Add(tireInfo[i]);
            }
        }

        private static void Place(VisualElement e, float left, float top, float width, float height)
        {
            e.style.position = Position.Absolute;
            e.style.left = left;
            e.style.top = top;
            e.style.width = width;
            e.style.height = height;
        }

        private static VisualElement Dot(float size, Color color)
        {
            VisualElement d = HudStyle.Box(color);
            d.style.position = Position.Absolute;
            d.style.width = d.style.height = size;
            d.style.translate = new Translate(-size / 2f, -size / 2f);
            HudStyle.Radius(d, size / 2f);
            return d;
        }
    }
}
