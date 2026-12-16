using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.DualShock;
using UnityEngine.UIElements;

namespace HotLaps.UI
{
    public enum PadButton { South, East, West, North, Shoulders, Start, Horizontal, Vertical, Triggers }

    /// <summary>Barra de abajo con los botones disponibles; los íconos son de Xbox o PlayStation según el mando.</summary>
    public sealed class HintBar
    {
        /// <summary>Para las capturas: muestra la barra aunque no haya mando (true = PlayStation).</summary>
        public static bool? ForcedPlayStation;

        private readonly VisualElement bar;
        private string shown = "";

        public HintBar(VisualElement root)
        {
            bar = new VisualElement { name = "hint-bar", pickingMode = PickingMode.Ignore };
            bar.style.position = Position.Absolute;
            bar.style.right = 24;
            bar.style.bottom = 6;
            bar.style.flexDirection = FlexDirection.Row;
            bar.style.alignItems = Align.Center;
            bar.style.backgroundColor = new Color(0.02f, 0.02f, 0.03f, 0.92f);
            bar.style.paddingLeft = 18;
            bar.style.paddingRight = 4;
            bar.style.height = 42;
            HudStyle.Radius(bar, 21);
            bar.style.display = DisplayStyle.None;
            root.Add(bar);
        }

        /// <summary>Muestra estos botones; null o sin mando: se oculta.</summary>
        public void Show(List<(PadButton button, string text)> hints)
        {
            Gamepad pad = Gamepad.current;
            if (hints == null || (pad == null && ForcedPlayStation == null))
            {
                bar.style.display = DisplayStyle.None;
                return;
            }
            bool ps = ForcedPlayStation ?? pad is DualShockGamepad;
            bar.style.display = DisplayStyle.Flex;
            bar.BringToFront();
            string signature = ps + "|" + string.Join("|", hints);
            if (signature == shown) return;
            shown = signature;
            bar.Clear();
            foreach ((PadButton button, string text) in hints)
            {
                bar.Add(Glyph(button, ps));
                Label label = HudStyle.Label(text, 18, HudStyle.Text);
                label.style.marginLeft = 8;
                label.style.marginRight = 20;
                bar.Add(label);
            }
        }

        private static VisualElement Glyph(PadButton button, bool ps)
        {
            switch (button)
            {
                case PadButton.South: return Face(ps, "A", new Color(0.35f, 0.75f, 0.25f), 0);
                case PadButton.East: return Face(ps, "B", new Color(0.85f, 0.20f, 0.18f), 1);
                case PadButton.West: return Face(ps, "X", new Color(0.18f, 0.45f, 0.90f), 2);
                case PadButton.North: return Face(ps, "Y", new Color(0.95f, 0.70f, 0.10f), 3);
                case PadButton.Shoulders: return Cap(ps ? "L1  R1" : "LB  RB");
                case PadButton.Triggers: return Cap(ps ? "L2  R2" : "LT  RT");
                case PadButton.Start: return Cap(ps ? "OPTIONS" : "MENU");
                case PadButton.Vertical: return Cap("▲▼");
                default: return Cap("◄►");
            }
        }

        private static VisualElement Cap(string text)
        {
            Label l = HudStyle.Label(text, 16, Color.black, true);
            l.style.backgroundColor = new Color(0.86f, 0.87f, 0.90f);
            l.style.paddingLeft = l.style.paddingRight = 8;
            l.style.height = 26;
            l.style.unityTextAlign = TextAnchor.MiddleCenter;
            HudStyle.Radius(l, 7);
            return l;
        }

        /// <summary>Botón redondo: letra de color (Xbox) o cruz, círculo, cuadrado y triángulo dibujados (PlayStation).</summary>
        private static VisualElement Face(bool ps, string letter, Color color, int shape)
        {
            var circle = new VisualElement { pickingMode = PickingMode.Ignore };
            circle.style.width = circle.style.height = 30;
            circle.style.alignItems = Align.Center;
            circle.style.justifyContent = Justify.Center;
            HudStyle.Radius(circle, 15);
            if (!ps)
            {
                circle.style.backgroundColor = color;
                circle.Add(HudStyle.Label(letter, 18, Color.white, true));
                return circle;
            }
            circle.style.backgroundColor = new Color(0.16f, 0.17f, 0.20f);
            Color[] ink =
            {
                new Color(0.55f, 0.70f, 1f), new Color(1f, 0.45f, 0.42f), new Color(0.95f, 0.60f, 0.85f),
                new Color(0.35f, 0.90f, 0.70f),
            };
            circle.generateVisualContent += context =>
            {
                Painter2D p = context.painter2D;
                p.strokeColor = ink[shape];
                p.lineWidth = 2.5f;
                p.BeginPath();
                var c = new Vector2(15f, 15f);
                const float r = 7f;
                switch (shape)
                {
                    case 0:   // cruz
                        p.MoveTo(c + new Vector2(-r, -r)); p.LineTo(c + new Vector2(r, r));
                        p.MoveTo(c + new Vector2(r, -r)); p.LineTo(c + new Vector2(-r, r));
                        break;
                    case 1:   // círculo
                        p.Arc(c, r + 1f, 0f, 360f);
                        break;
                    case 2:   // cuadrado
                        p.MoveTo(c + new Vector2(-r, -r)); p.LineTo(c + new Vector2(r, -r));
                        p.LineTo(c + new Vector2(r, r)); p.LineTo(c + new Vector2(-r, r));
                        p.ClosePath();
                        break;
                    default:  // triángulo
                        p.MoveTo(c + new Vector2(0f, -r - 1f)); p.LineTo(c + new Vector2(r + 1f, r - 1f));
                        p.LineTo(c + new Vector2(-r - 1f, r - 1f));
                        p.ClosePath();
                        break;
                }
                p.Stroke();
            };
            return circle;
        }
    }
}
