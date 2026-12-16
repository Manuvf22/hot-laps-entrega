using System.Globalization;
using HotLaps.Vehicle;
using HotLaps.Physics;
using UnityEngine.SceneManagement;
using UnityEngine;
using UnityEngine.UIElements;

namespace HotLaps.UI
{
    /// <summary>Panel de la escena Validación: botón que corre la prueba y tabla real / simulado / error % (Fase 6).</summary>
    [RequireComponent(typeof(UIDocument))]
    public sealed class ValidationScreen : MonoBehaviour
    {
        public ValidationRun Run;

        private static readonly Color Text = HudStyle.Text;
        private static readonly Color Dim = HudStyle.Dim;
        private static readonly Color Pass = HudStyle.Green;
        private static readonly Color Fail = HudStyle.Red;
        private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
        private static readonly int[] Widths = { 170, 120, 130, 100, 70 };

        private const string Prompt = "Pulsá el botón: el auto acelera solo en la recta.";

        private Label status, verdict;
        private Button runButton;
        private readonly Label[,] cells = new Label[2, 5];

        private void OnEnable()
        {
            if (Run == null) Run = FindFirstObjectByType<ValidationRun>();
            VisualElement root = GetComponent<UIDocument>().rootVisualElement;
            root.Clear();
            root.pickingMode = PickingMode.Ignore;
            root.style.position = Position.Absolute;
            root.style.left = root.style.right = root.style.top = root.style.bottom = 0;

            HudStyle.ApplyFont(root);
            var panel = new VisualElement();
            panel.style.position = Position.Absolute;
            panel.style.right = 24;
            panel.style.top = 24;
            panel.style.width = 640;
            root.Add(panel);

            VisualElement header = HudStyle.Row();
            header.style.backgroundColor = HudStyle.Strip;
            header.style.height = 48;
            panel.Add(header);
            VisualElement mark = HudStyle.Box(HudStyle.Accent);
            mark.style.width = 8;
            mark.style.height = Length.Percent(100);
            mark.style.marginRight = 14;
            header.Add(mark);
            Label title = HudStyle.Label("VALIDACIÓN", 28, Text, true);
            title.style.letterSpacing = 2f;
            header.Add(title);
            Label sub = HudStyle.Caption($"{CarSpecs.Current.DisplayName} · setup de fábrica", 12);
            sub.style.marginLeft = 14;
            header.Add(sub);

            VisualElement body = HudStyle.Box(HudStyle.Panel, 18, 12);
            panel.Add(body);
            body.Add(MakeLabel($"Aceptado: 0–100 en {Fmt(ValidationRun.RealZeroTo100, 1)} ± {Fmt(ValidationRun.ZeroTo100Tolerance, 1)} s · " +
                               $"máxima {ValidationRun.RealTopSpeedKmh:F0} ± {ValidationRun.TopSpeedTolerance:F0} km/h", 16, Dim));

            VisualElement head = Row(new[] { "", "Real", "Simulado", "Error", "" }, Dim, null);
            head.style.backgroundColor = HudStyle.Strip;
            head.style.marginTop = 10;
            foreach (VisualElement c in head.Children()) { c.style.fontSize = 13; c.style.unityFontStyleAndWeight = FontStyle.Bold; c.style.letterSpacing = 1.5f; }
            body.Add(head);
            body.Add(Row(new[] { "0–100 km/h", $"{Fmt(ValidationRun.RealZeroTo100, 1)} s", "–", "–", "" }, Text, 0));
            body.Add(Row(new[] { "Velocidad máxima", $"{ValidationRun.RealTopSpeedKmh:F0} km/h", "–", "–", "" }, Text, 1));

            status = MakeLabel(Prompt, 16, Dim);
            status.style.marginTop = 10;
            status.style.whiteSpace = WhiteSpace.Normal;
            body.Add(status);
            verdict = HudStyle.Label("", 26, Color.black, true);
            verdict.style.marginTop = 10;
            verdict.style.paddingLeft = verdict.style.paddingRight = 14;
            verdict.style.paddingTop = verdict.style.paddingBottom = 4;
            verdict.style.alignSelf = Align.FlexStart;
            verdict.style.letterSpacing = 3f;
            verdict.style.display = DisplayStyle.None;
            body.Add(verdict);

            runButton = HudStyle.FlatButton("Correr validación", OnRunClicked, "validation-run");
            runButton.style.marginLeft = 0;
            runButton.style.marginTop = 12;
            runButton.style.backgroundColor = HudStyle.Accent;
            runButton.style.borderBottomColor = HudStyle.Accent;
            body.Add(runButton);

            // Para validar el otro auto sin volver al menú: cambia el auto elegido y recarga la escena.
            Button other = HudStyle.FlatButton("Cambiar de auto", () =>
            {
                if (Run != null) Run.Cancel();
                CarData next = CarData.All[(System.Array.IndexOf(CarData.All, CarSpecs.Current) + 1) % CarData.All.Length];
                GameSettings.CarId = next.Id;
                SceneManager.LoadScene(gameObject.scene.name);
            }, "validation-car");
            other.style.marginLeft = 0;
            other.style.marginTop = 8;
            body.Add(other);
            navScope = panel;
            navigator = new GamepadNavigator(root);
        }

        private GamepadNavigator navigator;
        public GamepadNavigator Navigator => navigator;
        private VisualElement navScope;

        /// <summary>
        /// El mando maneja el panel con el auto quieto o durante la corrida; si se está manejando a mano, los botones son
        /// del auto.
        /// </summary>
        private void TickNavigator()
        {
            bool busy = Run != null && (Run.State == ValidationRun.Phase.Settling || Run.State == ValidationRun.Phase.Running);
            var car = Run != null ? Run.GetComponent<CarController>() : null;
            if (car == null) car = FindFirstObjectByType<CarController>();
            bool menu = !PauseMenu.IsPaused && (busy || car == null || Mathf.Abs(car.Speed) < 1f);
            navigator?.Tick(menu
                ? new NavScreen
                {
                    Key = "validation", Scope = navScope, BackHint = "Menú", Back = () => SceneSwitcher.Load(SceneSwitcher.MenuScene),
                    StartHint = FindFirstObjectByType<PauseMenu>() != null ? "Pausa" : null,
                }
                : (NavScreen?)null);
        }

        private void OnRunClicked()
        {
            if (Run == null) return;
            if (Run.State == ValidationRun.Phase.Settling || Run.State == ValidationRun.Phase.Running) Run.Cancel();
            else Run.Begin();
        }

        private void Update()
        {
            TickNavigator();
            if (Run == null || status == null) return;
            bool busy = Run.State == ValidationRun.Phase.Settling || Run.State == ValidationRun.Phase.Running;
            runButton.text = busy ? "CANCELAR" : (Run.State == ValidationRun.Phase.Done ? "REPETIR VALIDACIÓN" : "CORRER VALIDACIÓN");

            switch (Run.State)
            {
                case ValidationRun.Phase.Settling:
                    status.text = "Asentando la suspensión…";
                    break;
                case ValidationRun.Phase.Running:
                    status.text = $"A fondo: {Fmt(Run.Elapsed, 1)} / {Run.RunDuration:F0} s (x{Run.TimeScale:F0}) · " +
                                  $"{Run.Car.ForwardSpeed * 3.6f:F0} km/h · marcha {Run.Car.GearLabel}";
                    break;
                case ValidationRun.Phase.Done:
                    status.text = Run.HasNaN ? "La simulación dio NaN." : "Prueba terminada.";
                    break;
            }

            if (Run.State == ValidationRun.Phase.Idle)
            {
                status.text = Prompt;
                ShowResult(0, float.NaN, 0f, 0f, "", 0);
                ShowResult(1, float.NaN, 0f, 0f, "", 0);
                verdict.style.display = DisplayStyle.None;
                return;
            }
            ShowResult(0, Run.ZeroTo100, ValidationRun.RealZeroTo100, ValidationRun.ZeroTo100Tolerance, " s", 2);
            ShowResult(1, Run.TopSpeedKmh, ValidationRun.RealTopSpeedKmh, ValidationRun.TopSpeedTolerance, " km/h", 1);

            if (Run.State == ValidationRun.Phase.Done)
            {
                verdict.text = Run.Passed ? "PASA" : "NO PASA";
                verdict.style.backgroundColor = Run.Passed ? Pass : Fail;
                verdict.style.color = Run.Passed ? Color.black : Color.white;
                verdict.style.display = DisplayStyle.Flex;
            }
            else verdict.style.display = DisplayStyle.None;
        }

        private void ShowResult(int row, float simulated, float real, float tolerance, string unit, int decimals)
        {
            if (float.IsNaN(simulated) || simulated <= 0f)
            {
                cells[row, 2].text = cells[row, 3].text = "–";
                cells[row, 4].text = "";
                return;
            }
            float error = ValidationRun.ErrorPercent(simulated, real);
            cells[row, 2].text = Fmt(simulated, decimals) + unit;
            // Mientras acelera, la máxima todavía no es un resultado: sin error ni veredicto
            if (row == 1 && Run.State != ValidationRun.Phase.Done)
            {
                cells[row, 3].text = "–";
                cells[row, 4].text = "";
                return;
            }
            cells[row, 3].text = (error >= 0f ? "+" : "") + Fmt(error, 1) + " %";
            bool ok = Mathf.Abs(simulated - real) <= tolerance;
            cells[row, 4].text = ok ? "OK" : "fuera";
            cells[row, 4].style.color = ok ? Pass : Fail;
        }

        private VisualElement Row(string[] texts, Color color, int? cellRow)
        {
            var row = new VisualElement();
            row.style.flexDirection = FlexDirection.Row;
            row.style.paddingTop = row.style.paddingBottom = 4;
            row.style.paddingLeft = 6;
            for (int i = 0; i < texts.Length; i++)
            {
                Label l = MakeLabel(texts[i], 19, color, i == 2 ? FontStyle.Bold : FontStyle.Normal);
                l.style.width = Widths[i];
                row.Add(l);
                if (cellRow.HasValue) cells[cellRow.Value, i] = l;
            }
            return row;
        }

        private static Label MakeLabel(string text, int size, Color color, FontStyle style = FontStyle.Normal)
        {
            var l = new Label(text);
            l.style.fontSize = size;
            l.style.color = color;
            l.style.unityFontStyleAndWeight = style;
            return l;
        }

        // Punto decimal, igual que el HUD.
        private static string Fmt(float value, int decimals) => value.ToString("F" + decimals, Inv);
    }
}
