using HotLaps.Track;
using UnityEngine;
using UnityEngine.UIElements;

namespace HotLaps.UI
{
    /// <summary>
    /// Minimapa del circuito (Fase 9b): el trazado de TrackPath visto desde arriba, la meta en rojo y el auto
    /// como punto. Escala uniforme para que el trazado no se deforme.
    /// </summary>
    public sealed class TrackMap : VisualElement
    {
        public const float SampleStep = 10f;   // m entre puntos del trazado dibujado

        private Vector2[] points = new Vector2[0];   // en XZ del mundo (m)
        private Vector2 finish, finishDir;
        private Vector2 min, max;
        private Vector2 car;
        private bool hasCar;

        public TrackMap()
        {
            pickingMode = PickingMode.Ignore;
            generateVisualContent += Draw;
        }

        public void SetPath(TrackPath path) => SetPath(path, TrackLayout.FinishDistance);

        public void SetPath(TrackPath path, float finishDistance)
        {
            int n = Mathf.Max(2, Mathf.CeilToInt(path.Length / SampleStep));
            points = new Vector2[n];
            min = new Vector2(float.MaxValue, float.MaxValue);
            max = new Vector2(float.MinValue, float.MinValue);
            for (int i = 0; i < n; i++)
            {
                Vector3 p = path.PositionAt(i * path.Length / n);
                points[i] = new Vector2(p.x, p.z);
                min = Vector2.Min(min, points[i]);
                max = Vector2.Max(max, points[i]);
            }
            Vector3 f = path.PositionAt(finishDistance);
            Vector3 d = path.ForwardAt(finishDistance);
            finish = new Vector2(f.x, f.z);
            finishDir = new Vector2(d.x, d.z).normalized;
            MarkDirtyRepaint();
        }

        public void SetCar(Vector3 position)
        {
            car = new Vector2(position.x, position.z);
            hasCar = true;
            MarkDirtyRepaint();
        }

        private void Draw(MeshGenerationContext ctx)
        {
            Rect r = contentRect;
            if (points.Length < 2 || r.width < 4f || r.height < 4f) return;
            const float margin = 12f;
            Vector2 size = max - min;
            // Escala uniforme: el lado que más ocupa define los píxeles por metro.
            float scale = Mathf.Min((r.width - 2f * margin) / Mathf.Max(size.x, 1f), (r.height - 2f * margin) / Mathf.Max(size.y, 1f));
            Vector2 offset = new Vector2(r.xMin + (r.width - size.x * scale) * 0.5f, r.yMin + (r.height - size.y * scale) * 0.5f);
            // Z del mundo hacia arriba en pantalla
            Vector2 Map(Vector2 p) => new Vector2(offset.x + (p.x - min.x) * scale, offset.y + (max.y - p.y) * scale);

            Painter2D painter = ctx.painter2D;
            painter.lineJoin = LineJoin.Round;
            foreach ((float width, Color color) in new[] { (9f, new Color(0f, 0f, 0f, 0.8f)), (5f, new Color(0.85f, 0.86f, 0.9f)) })
            {
                painter.lineWidth = width;
                painter.strokeColor = color;
                painter.BeginPath();
                painter.MoveTo(Map(points[0]));
                for (int i = 1; i < points.Length; i++) painter.LineTo(Map(points[i]));
                painter.ClosePath();
                painter.Stroke();
            }

            // Meta: raya roja perpendicular al trazado
            Vector2 across = new Vector2(-finishDir.y, finishDir.x) * (7f / scale);
            painter.lineWidth = 4f;
            painter.strokeColor = HudStyle.Accent;
            painter.BeginPath();
            painter.MoveTo(Map(finish - across));
            painter.LineTo(Map(finish + across));
            painter.Stroke();

            if (!hasCar) return;
            painter.fillColor = Color.black;
            painter.BeginPath();
            painter.Arc(Map(car), 9f, 0f, 360f);
            painter.Fill();
            painter.fillColor = HudStyle.Yellow;
            painter.BeginPath();
            painter.Arc(Map(car), 6.5f, 0f, 360f);
            painter.Fill();
        }
    }
}
