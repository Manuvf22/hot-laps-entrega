using HotLaps.Physics;
using UnityEngine;
using UnityEngine.UIElements;

namespace HotLaps.UI
{
    /// <summary>Silueta de una cubierta vista de arriba: goma con surcos, pintada con el color de su temperatura.</summary>
    public sealed class TyreGlyph : VisualElement
    {
        private Color color = Color.gray;

        public TyreGlyph() { pickingMode = PickingMode.Ignore; generateVisualContent += Draw; }

        public Color Color
        {
            set { if (color != value) { color = value; MarkDirtyRepaint(); } }
        }

        private float dirt;

        /// <summary>Tierra pegada, 0..1: se dibuja como manchas marrones.</summary>
        public float Dirt
        {
            set { if (Mathf.Abs(dirt - value) > 0.04f || (value == 0f && dirt != 0f)) { dirt = value; MarkDirtyRepaint(); } }
        }

        private void Draw(MeshGenerationContext ctx)
        {
            float w = contentRect.width, h = contentRect.height, r = w * 0.32f;
            if (w <= 0f || h <= 0f) return;
            Painter2D p = ctx.painter2D;
            // Contorno de la goma: rectángulo con hombros redondeados
            p.fillColor = color;
            p.strokeColor = new Color(0.04f, 0.04f, 0.05f, 0.95f);
            p.lineWidth = 2.5f;
            p.BeginPath();
            p.MoveTo(new Vector2(r, 0f));
            p.LineTo(new Vector2(w - r, 0f));
            p.ArcTo(new Vector2(w, 0f), new Vector2(w, r), r);
            p.LineTo(new Vector2(w, h - r));
            p.ArcTo(new Vector2(w, h), new Vector2(w - r, h), r);
            p.LineTo(new Vector2(r, h));
            p.ArcTo(new Vector2(0f, h), new Vector2(0f, h - r), r);
            p.LineTo(new Vector2(0f, r));
            p.ArcTo(new Vector2(0f, 0f), new Vector2(r, 0f), r);
            p.ClosePath();
            p.Fill();
            p.Stroke();
            // Surcos: dos longitudinales y tacos cortos en los hombros
            p.lineWidth = 1.5f;
            p.strokeColor = new Color(0.04f, 0.04f, 0.05f, 0.7f);
            for (int i = 1; i <= 2; i++)
            {
                p.BeginPath();
                p.MoveTo(new Vector2(w * i / 3f, 2f));
                p.LineTo(new Vector2(w * i / 3f, h - 2f));
                p.Stroke();
            }
            for (float y = h * 0.2f; y < h * 0.9f; y += h * 0.2f)
            {
                p.BeginPath();
                p.MoveTo(new Vector2(0f, y));
                p.LineTo(new Vector2(w * 0.22f, y + 3f));
                p.MoveTo(new Vector2(w, y));
                p.LineTo(new Vector2(w * 0.78f, y + 3f));
                p.Stroke();
            }
            // Manchas: posiciones repartidas con la razón áurea, más manchas cuanto más sucia
            p.fillColor = new Color(0.48f, 0.34f, 0.18f, 0.95f);
            int spots = Mathf.RoundToInt(dirt * 24f);
            for (int i = 0; i < spots; i++)
            {
                var c = new Vector2(w * Mathf.Lerp(0.15f, 0.85f, Mathf.Repeat(i * 0.7549f, 1f)),
                    h * Mathf.Lerp(0.08f, 0.92f, Mathf.Repeat(i * 0.5698f + 0.13f, 1f)));
                p.BeginPath();
                p.Arc(c, 1.6f + i % 3 * 0.6f, 0f, 360f);
                p.Fill();
            }
        }
    }

    /// <summary>
    /// Disco de freno de frente con su caliper: el disco toma el color de la temperatura (bandas de
    /// <see cref="HotLaps.Physics.BrakeThermal"/>). El caliper va del lado que se pida (hacia el centro del auto).
    /// </summary>
    public sealed class DiscGlyph : VisualElement
    {
        private Color color = Color.gray;
        public bool CaliperOnRight = true;

        public DiscGlyph() { pickingMode = PickingMode.Ignore; generateVisualContent += Draw; }

        public Color Color
        {
            set { if (color != value) { color = value; MarkDirtyRepaint(); } }
        }

        private void Draw(MeshGenerationContext ctx)
        {
            float d = Mathf.Min(contentRect.width, contentRect.height);
            if (d <= 0f) return;
            Vector2 c = contentRect.size * 0.5f;
            float outer = d * 0.5f - 1f;
            Painter2D p = ctx.painter2D;

            // Pista de frenado (anillo) y campana
            p.strokeColor = color;
            p.lineWidth = outer * 0.45f;
            p.BeginPath();
            p.Arc(c, outer * 0.775f, 0f, 360f);
            p.Stroke();
            p.fillColor = new Color(0.16f, 0.17f, 0.19f, 0.95f);
            p.BeginPath();
            p.Arc(c, outer * 0.5f, 0f, 360f);
            p.Fill();
            // Ventilación: rayos oscuros sobre la pista
            p.strokeColor = new Color(0f, 0f, 0f, 0.35f);
            p.lineWidth = 1f;
            for (int i = 0; i < 12; i++)
            {
                Vector2 u = new Vector2(Mathf.Cos(i * Mathf.PI / 6f), Mathf.Sin(i * Mathf.PI / 6f));
                p.BeginPath();
                p.MoveTo(c + u * outer * 0.58f);
                p.LineTo(c + u * outer * 0.96f);
                p.Stroke();
            }
            // Bulones
            p.fillColor = new Color(0.75f, 0.76f, 0.8f);
            for (int i = 0; i < 4; i++)
            {
                Vector2 u = new Vector2(Mathf.Cos(i * Mathf.PI / 2f + 0.8f), Mathf.Sin(i * Mathf.PI / 2f + 0.8f));
                p.BeginPath();
                p.Arc(c + u * outer * 0.28f, 1.3f, 0f, 360f);
                p.Fill();
            }
            // Caliper: arco grueso que abraza el borde del disco
            float from = CaliperOnRight ? -48f : 132f;
            p.strokeColor = new Color(0.05f, 0.05f, 0.06f);
            p.lineWidth = outer * 0.42f;
            p.BeginPath();
            p.Arc(c, outer * 0.85f, from, from + 96f);
            p.Stroke();
            p.strokeColor = new Color(0.62f, 0.64f, 0.68f);
            p.lineWidth = outer * 0.16f;
            p.BeginPath();
            p.Arc(c, outer * 0.85f, from + 12f, from + 84f);
            p.Stroke();
        }
    }

    /// <summary>
    /// Aviso de balance: un auto visto de arriba. Si subvira, la trompa se va hacia afuera (ruedas delanteras
    /// amarillas); si sobrevira, se va la cola (traseras rojas). Sin aviso queda derecho y apagado.
    /// </summary>
    public sealed class BalanceGlyph : VisualElement
    {
        private const float Lean = 16f;       // grados que se inclina el dibujo
        private const float Wobble = 6f;      // grados de vaivén mientras dura
        private const float WobbleHz = 3f;
        private const float Tau = 0.08f;      // s de suavizado

        private Balance state = Balance.Neutral;
        private float angle, phase;           // grados, rad

        public BalanceGlyph() { pickingMode = PickingMode.Ignore; generateVisualContent += Draw; }

        /// <summary>side: +1 si el eje que desliza va hacia la derecha, −1 hacia la izquierda.</summary>
        public void Show(Balance balance, float side, float dt)
        {
            state = balance;
            phase += 2f * Mathf.PI * WobbleHz * dt;
            // Giro horario positivo: trompa a la derecha = positivo; cola a la derecha = negativo
            float turn = balance == Balance.Understeer ? side : balance == Balance.Oversteer ? -side : 0f;
            float target = turn * (Lean + Wobble * Mathf.Sin(phase));
            angle += (target - angle) * (1f - Mathf.Exp(-dt / Tau));
            MarkDirtyRepaint();
        }

        private void Draw(MeshGenerationContext context)
        {
            Rect r = contentRect;
            if (r.width < 4f) return;
            var center = new Vector2(r.width / 2f, r.height / 2f);
            float w = r.width * 0.46f, h = r.height * 0.8f;
            // Gira sobre el eje que todavía agarra: el trasero al subvirar, el delantero al sobrevirar
            float pivotY = state == Balance.Understeer ? 0.3f * h : state == Balance.Oversteer ? -0.3f * h : 0f;
            Vector2 pivot = center + new Vector2(0f, pivotY);
            float a = angle * Mathf.Deg2Rad, cos = Mathf.Cos(a), sin = Mathf.Sin(a);
            Vector2 At(float x, float y)
            {
                Vector2 d = center + new Vector2(x, y) - pivot;
                return pivot + new Vector2(d.x * cos - d.y * sin, d.x * sin + d.y * cos);
            }

            Painter2D p = context.painter2D;
            void Quad(float x0, float y0, float x1, float y1, Color color)
            {
                p.fillColor = color;
                p.BeginPath();
                p.MoveTo(At(x0, y0));
                p.LineTo(At(x1, y0));
                p.LineTo(At(x1, y1));
                p.LineTo(At(x0, y1));
                p.ClosePath();
                p.Fill();
            }

            bool active = state != Balance.Neutral;
            var dim = new Color(1f, 1f, 1f, 0.3f);
            Color body = active ? new Color(1f, 1f, 1f, 0.9f) : dim;
            // Carrocería y parabrisas
            Quad(-w / 2f, -h / 2f, w / 2f, h / 2f, body);
            Quad(-w * 0.36f, -h * 0.16f, w * 0.36f, h * 0.02f, new Color(0f, 0f, 0f, 0.55f));
            for (int i = 0; i < 4; i++)
            {
                bool front = i < 2, left = i % 2 == 0;
                Color tire = front && state == Balance.Understeer ? HudStyle.Yellow
                    : !front && state == Balance.Oversteer ? new Color(1f, 0.15f, 0.08f) : body;
                float x = left ? -w / 2f - 9f : w / 2f + 2f;
                float y = front ? -h * 0.4f : h * 0.18f;
                Quad(x, y, x + 7f, y + h * 0.22f, tire);
            }
        }
    }
}
