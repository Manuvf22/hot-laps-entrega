using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

namespace HotLaps.UI
{
    /// <summary>
    /// Paralelogramo con corte en diagonal (estilo transmisión). Puede llenarse de izquierda a derecha (barra de rpm)
    /// o de abajo hacia arriba (pedales); lo vacío se pinta con TrackColor.
    /// </summary>
    public sealed class SlantBox : VisualElement
    {
        private Color color, trackColor = Color.clear;
        private float fill = 1f;
        public float Slant;          // px que se corre el borde de arriba hacia la derecha
        public bool Vertical;

        public Color Color { get => color; set { if (color != value) { color = value; MarkDirtyRepaint(); } } }
        public Color TrackColor { get => trackColor; set { trackColor = value; MarkDirtyRepaint(); } }
        public float Fill { get => fill; set { value = Mathf.Clamp01(value); if (!Mathf.Approximately(fill, value)) { fill = value; MarkDirtyRepaint(); } } }

        public SlantBox(Color color, float slant)
        {
            pickingMode = PickingMode.Ignore;
            this.color = color;
            Slant = slant;
            generateVisualContent += Draw;
        }

        private void Draw(MeshGenerationContext ctx)
        {
            Rect r = contentRect;
            if (r.width <= 0f || r.height <= 0f) return;
            var shape = new List<Vector2>
            {
                new Vector2(Slant, 0f), new Vector2(r.width, 0f),
                new Vector2(r.width - Slant, r.height), new Vector2(0f, r.height)
            };
            Painter2D p = ctx.painter2D;
            if (trackColor.a > 0f && fill < 1f) Paint(p, shape, trackColor);
            if (fill <= 0f || color.a <= 0f) return;
            List<Vector2> part = Vertical ? Clip(shape, r.height * (1f - fill), false) : Clip(shape, r.width * fill, true);
            Paint(p, part, color);
        }

        private static void Paint(Painter2D p, List<Vector2> poly, Color c)
        {
            if (poly.Count < 3) return;
            p.fillColor = c;
            p.BeginPath();
            p.MoveTo(poly[0]);
            for (int i = 1; i < poly.Count; i++) p.LineTo(poly[i]);
            p.ClosePath();
            p.Fill();
        }

        /// <summary>Recorte de Sutherland–Hodgman contra un semiplano: x ≤ limit (horizontal) o y ≥ limit (vertical).</summary>
        private static List<Vector2> Clip(List<Vector2> poly, float limit, bool horizontal)
        {
            bool Inside(Vector2 v) => horizontal ? v.x <= limit : v.y >= limit;
            var result = new List<Vector2>();
            for (int i = 0; i < poly.Count; i++)
            {
                Vector2 a = poly[i], b = poly[(i + 1) % poly.Count];
                bool ia = Inside(a), ib = Inside(b);
                if (ia) result.Add(a);
                if (ia != ib)
                {
                    float t = horizontal ? (limit - a.x) / (b.x - a.x) : (limit - a.y) / (b.y - a.y);
                    result.Add(Vector2.Lerp(a, b, t));
                }
            }
            return result;
        }
    }
}
