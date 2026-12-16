using UnityEngine;
using UnityEngine.TextCore.Text;
using UnityEngine.UIElements;

namespace HotLaps.UI
{
    /// <summary>
    /// Estilo de transmisión (F1 / Automobilista 2) compartido por el HUD y los resultados:
    /// paneles planos casi negros, franja de acento, títulos chicos en mayúsculas y fuente Bahnschrift.
    /// </summary>
    public static class HudStyle
    {
        public static readonly Color Panel = new Color(0.06f, 0.065f, 0.08f, 0.78f);
        public static readonly Color PanelDark = new Color(0.03f, 0.035f, 0.045f, 0.88f);
        public static readonly Color Strip = new Color(0.13f, 0.135f, 0.16f, 0.90f);
        public static readonly Color Edge = new Color(1f, 1f, 1f, 0.07f);           // borde fino de las tarjetas
        public const float CardRadius = 14f;
        public static readonly Color Track = new Color(1f, 1f, 1f, 0.10f);
        public static readonly Color Text = new Color(0.96f, 0.96f, 0.97f);
        public static readonly Color Dim = new Color(0.60f, 0.61f, 0.66f);
        public static readonly Color Accent = new Color(0.88f, 0.02f, 0f);          // rojo de transmisión
        public static readonly Color Green = new Color(0f, 0.82f, 0.42f);
        public static readonly Color Yellow = new Color(1f, 0.83f, 0f);
        public static readonly Color Red = new Color(1f, 0.16f, 0.12f);
        public static readonly Color Purple = new Color(0.69f, 0.30f, 1f);         // mejor de la sesión
        public static readonly Color Blue = new Color(0.20f, 0.55f, 1f);
        public static readonly Color LapA = new Color(0.25f, 0.66f, 0.96f);        // vuelta A en los gráficos
        public static readonly Color LapB = new Color(1f, 0.55f, 0.10f);           // vuelta B

        private static FontDefinition? font;

        /// <summary>Bahnschrift de Windows (tipo DIN); si no está, la fuente de Unity.</summary>
        public static FontDefinition Font
        {
            get
            {
                if (font == null)
                {
                    FontAsset asset = null;
                    try { asset = FontAsset.CreateFontAsset("Bahnschrift", "Regular"); }
                    catch (System.Exception) { asset = null; }
                    font = asset != null ? FontDefinition.FromSDFFont(asset) : new FontDefinition();
                }
                return font.Value;
            }
        }

        public static void ApplyFont(VisualElement root)
        {
            FontDefinition f = Font;
            if (f.fontAsset != null) root.style.unityFontDefinition = f;
        }

        public static Label Label(string text, int size, Color color, bool bold = false, string name = null)
        {
            var l = new Label(text) { name = name, pickingMode = PickingMode.Ignore };
            l.style.fontSize = size;
            l.style.color = color;
            l.style.unityFontStyleAndWeight = bold ? FontStyle.Bold : FontStyle.Normal;
            l.style.marginLeft = l.style.marginRight = l.style.marginTop = l.style.marginBottom = 0;
            l.style.paddingLeft = l.style.paddingRight = l.style.paddingTop = l.style.paddingBottom = 0;
            return l;
        }

        /// <summary>Título chico en mayúsculas con espaciado, como en los gráficos de TV.</summary>
        public static Label Caption(string text, int size = 14, Color? color = null)
        {
            Label l = Label(text.ToUpperInvariant(), size, color ?? Dim, true);
            l.style.letterSpacing = 1.5f;
            return l;
        }

        public static VisualElement Box(Color background, float padX = 0, float padY = 0)
        {
            var e = new VisualElement { pickingMode = PickingMode.Ignore };
            e.style.backgroundColor = background;
            e.style.paddingLeft = e.style.paddingRight = padX;
            e.style.paddingTop = e.style.paddingBottom = padY;
            return e;
        }

        public static VisualElement Row(Justify justify = Justify.FlexStart, Align align = Align.Center)
        {
            var e = new VisualElement { pickingMode = PickingMode.Ignore };
            e.style.flexDirection = FlexDirection.Row;
            e.style.justifyContent = justify;
            e.style.alignItems = align;
            return e;
        }

        /// <summary>Encabezado de panel: franja gris con un bloque de acento a la izquierda.</summary>
        public static VisualElement Header(string title, out Label titleLabel, Color? accent = null)
        {
            VisualElement row = Row();
            row.style.backgroundColor = Strip;
            row.style.height = 32;
            row.style.paddingLeft = 12;
            var mark = new VisualElement { pickingMode = PickingMode.Ignore };
            mark.style.width = 4;
            mark.style.height = 14;
            Radius(mark, 2);
            mark.style.backgroundColor = accent ?? Accent;
            mark.style.marginRight = 10;
            row.Add(mark);
            titleLabel = Caption(title, 15, Text);
            row.Add(titleLabel);
            return row;
        }

        /// <summary>Sombra suave abajo del texto: se lee sobre el cielo o el asfalto sin poner un panel atrás.</summary>
        public static T Shadow<T>(T e, float blur = 6f) where T : VisualElement
        {
            e.style.textShadow = new TextShadow { offset = new Vector2(0f, 2f), blurRadius = blur, color = new Color(0f, 0f, 0f, 0.8f) };
            return e;
        }

        /// <summary>Tarjeta: esquinas redondeadas, borde fino translúcido; recorta a los hijos para que sigan la curva.</summary>
        public static void Card(VisualElement e, float radius = CardRadius)
        {
            Radius(e, radius);
            Border(e, 1, Edge);
            e.style.overflow = Overflow.Hidden;
        }

        /// <summary>Suavizado exponencial independiente de los cuadros: alcanza el 63 % del objetivo en tau segundos.</summary>
        public static float Smooth(float current, float target, float tau, float dt) =>
            current + (target - current) * (1f - Mathf.Exp(-dt / tau));

        public static VisualElement Fill(Color color)
        {
            var e = new VisualElement { pickingMode = PickingMode.Ignore };
            e.style.position = Position.Absolute;
            e.style.backgroundColor = color;
            return e;
        }

        public static void Border(VisualElement e, float width, Color color)
        {
            e.style.borderLeftWidth = e.style.borderRightWidth = e.style.borderTopWidth = e.style.borderBottomWidth = width;
            e.style.borderLeftColor = e.style.borderRightColor = e.style.borderTopColor = e.style.borderBottomColor = color;
        }

        public static void Radius(VisualElement e, float r)
        {
            e.style.borderTopLeftRadius = e.style.borderTopRightRadius = r;
            e.style.borderBottomLeftRadius = e.style.borderBottomRightRadius = r;
        }

        /// <summary>Botón plano: gris oscuro, texto en mayúsculas; el activo lleva una línea de acento abajo.</summary>
        public static Button FlatButton(string text, System.Action onClick, string name = null)
        {
            var b = new Button(onClick) { text = text.ToUpperInvariant(), name = name };
            b.style.fontSize = 18;
            b.style.unityFontStyleAndWeight = FontStyle.Bold;
            b.style.letterSpacing = 1f;
            b.style.color = Text;
            b.style.backgroundColor = Strip;
            b.style.height = 44;
            b.style.paddingLeft = b.style.paddingRight = 18;
            b.style.marginLeft = 8;
            Radius(b, 10);
            Border(b, 0, Color.clear);
            b.style.borderBottomWidth = 3;
            b.style.borderBottomColor = Strip;
            return b;
        }

        /// <summary>Campo de texto o desplegable plano: fondo oscuro, sin bordes, línea de color abajo.</summary>
        public static void StyleField(VisualElement field, Color underline)
        {
            VisualElement input = field.Q(className: "unity-base-popup-field__input")
                ?? field.Q(className: "unity-base-text-field__input");
            if (input != null)
            {
                input.style.backgroundColor = PanelDark;
                input.style.color = Text;
                Border(input, 0, Color.clear);
                input.style.borderBottomWidth = 3;
                input.style.borderBottomColor = underline;
                Radius(input, 8);
                input.style.height = 36;
                input.style.paddingTop = input.style.paddingBottom = 0;
                input.style.paddingLeft = 10;
            }
            field.Query<UnityEngine.UIElements.TextElement>().ForEach(t =>
            {
                t.style.fontSize = 18;
                t.style.color = Text;
                t.style.unityTextAlign = TextAnchor.MiddleLeft;
            });
        }

        /// <summary>Slider plano: pista gris fina, parte recorrida no hay (UI Toolkit no la dibuja), perilla de acento.</summary>
        public static void StyleSlider(Slider slider)
        {
            VisualElement tracker = slider.Q("unity-tracker");
            if (tracker != null)
            {
                tracker.style.backgroundColor = Track;
                Border(tracker, 0, Color.clear);
                Radius(tracker, 3);
                tracker.style.height = 6;
                tracker.style.marginTop = -3;
            }
            VisualElement dragger = slider.Q("unity-dragger");
            if (dragger != null)
            {
                dragger.style.backgroundColor = Accent;
                Border(dragger, 2, Text);
                Radius(dragger, 11);
                dragger.style.width = 22;
                dragger.style.height = 22;
                dragger.style.marginTop = -12;
            }
        }

        public static void SetActive(Button b, bool active)
        {
            b.style.borderBottomColor = active ? Accent : Strip;
            b.style.color = active ? Text : Dim;
        }
    }
}
