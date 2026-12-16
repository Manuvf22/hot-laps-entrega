using System.Collections.Generic;
using System.Globalization;
using UnityEngine;
using UnityEngine.UIElements;

namespace HotLaps.UI
{
    /// <summary>
    /// Un canal de telemetría contra la distancia (m), dibujado con Painter2D. Cada serie es una vuelta.
    /// El eje X va de 0 a XMax; el eje Y de YMin a YMax. Una línea vertical marca el cursor.
    /// </summary>
    public sealed class TelemetryChart : VisualElement
    {
        public sealed class Series
        {
            public float[] X;     // m
            public float[] Y;     // unidad del canal
            public Color Color;
            public string Name;
        }

        public float XMax = 1f;
        public float YMin, YMax = 1f;
        public float[] GridLines = new float[0];   // valores de Y con línea de referencia
        public bool Steps;                          // marcha: escalones en lugar de rectas
        public string Format = "0";
        public string Unit = "";

        private readonly List<Series> series = new List<Series>();
        private readonly Label title, readout, maxLabel, minLabel;
        private readonly VisualElement plot;
        private float cursor = float.NaN;
        private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

        public TelemetryChart(string caption, string name = null)
        {
            this.name = name;
            style.flexGrow = 1;
            style.flexBasis = 0;
            style.minHeight = 70;
            style.marginBottom = 6;
            style.flexDirection = FlexDirection.Row;

            var side = new VisualElement { pickingMode = PickingMode.Ignore };
            side.style.width = 150;
            side.style.paddingLeft = side.style.paddingRight = 10;
            side.style.paddingTop = 4;
            side.style.backgroundColor = HudStyle.Strip;
            side.style.borderLeftWidth = 4;
            side.style.borderLeftColor = HudStyle.Accent;
            Add(side);
            title = HudStyle.Caption(caption, 13, HudStyle.Text);
            side.Add(title);
            readout = HudStyle.Label("", 15, HudStyle.Text, true);
            readout.style.marginTop = 4;
            readout.enableRichText = true;
            side.Add(readout);

            plot = new VisualElement { pickingMode = PickingMode.Ignore };
            plot.style.flexGrow = 1;
            plot.style.backgroundColor = HudStyle.PanelDark;
            plot.generateVisualContent += Draw;
            Add(plot);
            maxLabel = Corner(true);
            minLabel = Corner(false);
        }

        private Label Corner(bool top)
        {
            Label l = HudStyle.Label("", 11, HudStyle.Dim);
            l.style.position = Position.Absolute;
            l.style.left = 4;
            if (top) l.style.top = 2; else l.style.bottom = 2;
            plot.Add(l);
            return l;
        }

        public void SetSeries(IEnumerable<Series> list)
        {
            series.Clear();
            series.AddRange(list);
            maxLabel.text = YMax.ToString(Format, Inv) + " " + Unit;
            minLabel.text = YMin.ToString(Format, Inv) + " " + Unit;
            SetCursor(float.NaN);
        }

        /// <summary>Pone la línea del cursor en la distancia d (m) y muestra el valor de cada vuelta ahí.</summary>
        public void SetCursor(float d)
        {
            cursor = d;
            if (float.IsNaN(d)) readout.text = "";
            else
            {
                string text = "";
                foreach (Series s in series)
                {
                    float v = ValueAt(s.X, s.Y, d, Steps);
                    string hex = ColorUtility.ToHtmlStringRGB(s.Color);
                    text += $"<color=#{hex}>{s.Name}</color>  {(float.IsNaN(v) ? "—" : v.ToString(Format, Inv))}\n";
                }
                readout.text = text.TrimEnd('\n') + (Unit.Length > 0 ? $"  <size=11>{Unit}</size>" : "");
            }
            plot.MarkDirtyRepaint();
        }

        /// <summary>Distancia (m) bajo una posición horizontal del mouse en coordenadas de este elemento.</summary>
        public float DistanceAt(float localX)
        {
            float px = localX - plot.layout.x;
            if (plot.layout.width <= 1f) return float.NaN;
            return Mathf.Clamp01(px / plot.layout.width) * XMax;
        }

        /// <summary>Interpolación lineal y = y0 + (y1 − y0)·(d − x0)/(x1 − x0); con escalones, el valor anterior.</summary>
        public static float ValueAt(float[] x, float[] y, float d, bool steps)
        {
            if (x == null || x.Length == 0) return float.NaN;
            if (d <= x[0]) return y[0];
            for (int i = 1; i < x.Length; i++)
            {
                if (x[i] < d) continue;
                if (steps || x[i] - x[i - 1] < 1e-6f) return y[i - 1];
                return y[i - 1] + (y[i] - y[i - 1]) * (d - x[i - 1]) / (x[i] - x[i - 1]);
            }
            return y[y.Length - 1];
        }

        private void Draw(MeshGenerationContext ctx)
        {
            Rect r = plot.contentRect;
            if (r.width < 2f || r.height < 2f || XMax <= 0f || YMax <= YMin) return;
            Painter2D p = ctx.painter2D;

            float X(float v) => r.xMin + v / XMax * r.width;
            float Y(float v) => r.yMax - (Mathf.Clamp(v, YMin, YMax) - YMin) / (YMax - YMin) * r.height;

            // Líneas de referencia
            p.lineWidth = 1f;
            p.strokeColor = HudStyle.Track;
            foreach (float g in GridLines)
            {
                p.BeginPath();
                p.MoveTo(new Vector2(r.xMin, Y(g)));
                p.LineTo(new Vector2(r.xMax, Y(g)));
                p.Stroke();
            }
            // Cada 500 m, una vertical tenue
            for (float d = 500f; d < XMax; d += 500f)
            {
                p.BeginPath();
                p.MoveTo(new Vector2(X(d), r.yMin));
                p.LineTo(new Vector2(X(d), r.yMax));
                p.Stroke();
            }

            p.lineWidth = 2f;
            p.lineJoin = LineJoin.Round;
            foreach (Series s in series)
            {
                if (s.X == null || s.X.Length < 2) continue;
                p.strokeColor = s.Color;
                p.BeginPath();
                p.MoveTo(new Vector2(X(s.X[0]), Y(s.Y[0])));
                for (int i = 1; i < s.X.Length; i++)
                {
                    if (Steps) p.LineTo(new Vector2(X(s.X[i]), Y(s.Y[i - 1])));
                    p.LineTo(new Vector2(X(s.X[i]), Y(s.Y[i])));
                }
                p.Stroke();
            }

            if (!float.IsNaN(cursor))
            {
                p.lineWidth = 1f;
                p.strokeColor = HudStyle.Text;
                p.BeginPath();
                p.MoveTo(new Vector2(X(cursor), r.yMin));
                p.LineTo(new Vector2(X(cursor), r.yMax));
                p.Stroke();
            }
        }
    }
}
