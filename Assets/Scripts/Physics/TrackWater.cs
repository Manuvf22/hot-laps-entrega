using System;

namespace HotLaps.Physics
{
    /// <summary>
    /// Agua sobre la pista (0 seca, 1 inundada) en celdas de 10 m de largo y 1,5 m de ancho. El nivel general sube
    /// con la lluvia y baja sin ella; donde pasan las ruedas la celda se seca; en los puntos bajos y en los bordes
    /// hay charcos que suman agua.
    /// </summary>
    public sealed class TrackWater
    {
        public const float SegmentLength = 10f;
        public const float LaneWidth = 1.5f;
        public const float RiseRate = 0.03f;       // 1/s: la lluvia moja la pista en ~10 s
        public const float FallRate = 0.004f;      // 1/s: secar solo con el aire tarda más de un minuto
        public const float DryPerMeter = 0.01f;    // cada metro que rueda una cubierta seca esa parte de la celda
        public const float RewetRate = 0.02f;      // 1/s, lloviendo la huella se vuelve a mojar
        public const float MaxDried = 0.7f;
        public const float EdgePuddle = 0.4f;

        public float Level { get; private set; }
        public int Segments { get; }
        public int Lanes { get; }

        private readonly float halfWidth;
        private readonly float[] puddle;
        private readonly float[] dried;

        public TrackWater(float length, float width, float[] puddles)
        {
            Segments = Math.Max(1, (int)MathF.Ceiling(length / SegmentLength));
            Lanes = Math.Max(1, (int)MathF.Ceiling(width / LaneWidth));
            halfWidth = width * 0.5f;
            puddle = puddles ?? new float[Segments];
            dried = new float[Segments * Lanes];
        }

        /// <summary>Profundidad de charco (0 a 1) de cada tramo de 10 m, a partir de la altura del circuito.</summary>
        public static float[] PuddlesFromHeights(float[] heights)
        {
            int n = heights.Length;
            var result = new float[n];
            float min = float.MaxValue, max = float.MinValue;
            foreach (float h in heights) { min = MathF.Min(min, h); max = MathF.Max(max, h); }
            if (max - min < 1f)
            {
                // Circuito plano: cinco charcos repartidos
                for (int k = 0; k < 5; k++) Spread(result, (2 * k + 1) * n / 10, 0.8f);
                return result;
            }
            const int reach = 6;   // tramos (60 m) a cada lado
            for (int i = 0; i < n; i++)
            {
                bool lowest = true;
                for (int j = -reach; j <= reach && lowest; j++) lowest = heights[i] <= heights[((i + j) % n + n) % n] + 1e-3f;
                if (!lowest) continue;
                float around = (heights[((i - reach) % n + n) % n] + heights[(i + reach) % n]) * 0.5f;
                Spread(result, i, Math.Clamp((around - heights[i]) / 1f, 0.3f, 1f));
            }
            return result;
        }

        private static void Spread(float[] puddles, int center, float depth)
        {
            int n = puddles.Length;
            for (int j = -2; j <= 2; j++)
            {
                int i = ((center + j) % n + n) % n;
                puddles[i] = MathF.Max(puddles[i], depth * (1f - MathF.Abs(j) * 0.3f));
            }
        }

        public void Reset(float target)
        {
            Level = target;
            Array.Clear(dried, 0, dried.Length);
        }

        public void Step(float target, float dt)
        {
            float rate = (target > Level ? RiseRate : FallRate) * dt;
            Level = MathF.Abs(target - Level) <= rate ? target : Level + MathF.Sign(target - Level) * rate;
            if (target <= 0f) return;
            float rewet = RewetRate * target * dt;
            for (int i = 0; i < dried.Length; i++) dried[i] = MathF.Max(0f, dried[i] - rewet);
        }

        private int Segment(float s) => (((int)MathF.Floor(s / SegmentLength)) % Segments + Segments) % Segments;
        private int Lane(float lateral) => Math.Clamp((int)((lateral + halfWidth) / LaneWidth), 0, Lanes - 1);

        /// <summary>Una rueda rodó <paramref name="meters"/> por ahí.</summary>
        public void Pass(float s, float lateral, float meters)
        {
            if (MathF.Abs(lateral) > halfWidth) return;
            int i = Segment(s) * Lanes + Lane(lateral);
            dried[i] = MathF.Min(MaxDried, dried[i] + MathF.Abs(meters) * DryPerMeter);
        }

        public float Puddle(float s) => puddle[Segment(s)];

        /// <summary>Agua en el centro de una celda (para dibujarla).</summary>
        public float CellWater(int segment, int lane)
            => At((segment + 0.5f) * SegmentLength, Math.Min((lane + 0.5f) * LaneWidth, halfWidth * 2f) - halfWidth);

        /// <summary>Agua local (m desde la salida, m desde el centro).</summary>
        public float At(float s, float lateral)
        {
            int segment = Segment(s);
            float water = Level * (1f - dried[segment * Lanes + Lane(lateral)]);
            bool edge = MathF.Abs(lateral) > halfWidth - LaneWidth;
            float pool = edge ? MathF.Max(puddle[segment], EdgePuddle) : puddle[segment];
            return Math.Clamp(water + pool * Level, 0f, 1f);
        }
    }
}
