using System;

namespace HotLaps.Physics
{
    /// <summary>Qué tiene que hacer el piloto en cada tramo de la trazada.</summary>
    public enum LinePhase { Accelerate, Hold, Brake }

    /// <summary>
    /// Perfil de velocidad recomendado sobre la línea central de un circuito cerrado (Fase 9f), el mismo cálculo de
    /// los carteles de frenada. Entra la curvatura κ (1/m) cada <see cref="Step"/> metros y sale la velocidad
    /// recomendada en cada punto y si ahí se acelera, se mantiene o se frena.
    /// </summary>
    public sealed class RacingLine
    {
        public const float DefaultLaunchAccel = 3.5f;   // m/s² a baja velocidad (0-100 km/h en unos 9 s)
        public const float DefaultTopSpeed = 52f;       // m/s (187 km/h, velocidad máxima del MX-5 NA)
        public const float SmoothDistance = 10f;        // m: la curvatura se promedia en ±10 m

        public int Count { get; }
        public float Step { get; }
        public float Mu { get; }
        public float BrakeDecel { get; }
        public float[] Curvature { get; }      // 1/m, promediada
        public float[] CornerSpeed { get; }    // m/s, límite por agarre lateral
        public float[] Speed { get; }          // m/s, perfil recomendado
        public LinePhase[] Phase { get; }
        public float[] BrakeStrength { get; }  // 0..1 en los tramos de frenada (caída de velocidad / 25 m/s)

        private readonly float launchAccel, topSpeed;

        /// <param name="curvature">κ en cada punto (1/m), separados <paramref name="step"/> m; el último se une con el primero.</param>
        /// <param name="mu">Coeficiente de agarre de la pista (1 seco, 0,7 mojado).</param>
        public RacingLine(float[] curvature, float step, float mu = 1f,
            float launchAccel = DefaultLaunchAccel, float topSpeed = DefaultTopSpeed)
        {
            if (curvature == null || curvature.Length < 3) throw new ArgumentException("Hacen falta al menos 3 puntos.");
            Count = curvature.Length;
            Step = step;
            Mu = mu;
            BrakeDecel = mu * CarSpecs.Gravity;
            this.launchAccel = launchAccel;
            this.topSpeed = topSpeed;

            Curvature = Smooth(curvature, Math.Max(1, (int)Math.Round(SmoothDistance / step)));
            CornerSpeed = new float[Count];
            for (int i = 0; i < Count; i++)
            {
                // En curva: m·v²·|κ| = μ·m·g  →  v = √(μ·g/|κ|), con tope en la velocidad máxima del auto.
                float k = Math.Abs(Curvature[i]);
                CornerSpeed[i] = k < 1e-5f ? topSpeed : Math.Min(topSpeed, (float)Math.Sqrt(BrakeDecel / k));
            }

            Speed = Profile();
            Phase = new LinePhase[Count];
            BrakeStrength = new float[Count];
            Classify();
        }

        /// <summary>
        /// Velocidad (m/s) en un punto yendo en vuelta lanzada: el perfil normal arranca parado en el primer punto,
        /// así que se calcula sobre dos vueltas seguidas y se toma la segunda.
        /// </summary>
        public static float FlyingSpeed(float[] curvature, float step, int index)
        {
            var two = new float[curvature.Length * 2];
            curvature.CopyTo(two, 0);
            curvature.CopyTo(two, curvature.Length);
            return new RacingLine(two, step).Speed[curvature.Length + index];
        }

        /// <summary>
        /// Aceleración disponible a velocidad v: a(v) = a₀·(1 − (v/v_máx)²). Cae con v² porque el arrastre crece con v²
        /// y llega a cero en la velocidad máxima.
        /// </summary>
        public float Accel(float v) => launchAccel * Math.Max(0f, 1f - (v / topSpeed) * (v / topSpeed));

        /// <summary>
        /// Pasada hacia adelante: v²(i+1) = v²(i) + 2·a(v)·Δs, sin pasar el límite de la curva. Pasada hacia atrás:
        /// v²(i) ≤ v²(i+1) + 2·μ·g·Δs (lo más rápido que se puede ir y todavía frenar a tiempo). Dos vueltas en cada
        /// sentido para que el circuito cerrado empalme en la largada.
        /// </summary>
        private float[] Profile()
        {
            var v = (float[])CornerSpeed.Clone();
            float current = 0f;
            for (int n = 0; n < 2 * Count; n++)
            {
                int i = n % Count;
                current = Math.Min(v[i], current);
                v[i] = current;
                current = (float)Math.Sqrt(current * current + 2f * Accel(current) * Step);
            }
            current = topSpeed;
            for (int n = 2 * Count - 1; n >= 0; n--)
            {
                int i = n % Count;
                current = Math.Min(v[i], current);
                v[i] = current;
                current = (float)Math.Sqrt(current * current + 2f * BrakeDecel * Step);
            }
            return v;
        }

        /// <summary>
        /// Frenar donde v² baja más que la mitad de lo que permite la frenada máxima (2·μ·g·Δs), acelerar donde sube más
        /// que la mitad de 2·a(v)·Δs, y mantener en el resto (el vértice de la curva). La fuerza de cada frenada es la
        /// caída de velocidad de toda la curva sobre 25 m/s (90 km/h).
        /// </summary>
        private void Classify()
        {
            for (int i = 0; i < Count; i++)
            {
                float a = Speed[i], b = Speed[(i + 1) % Count];
                float dv2 = b * b - a * a;
                Phase[i] = dv2 < -BrakeDecel * Step ? LinePhase.Brake
                    : dv2 > Accel(a) * Step ? LinePhase.Accelerate : LinePhase.Hold;
            }
            // Cada curva es un tramo sin acelerar (frenar + mantener). Su caída es la velocidad al entrar menos la mínima
            // del tramo; se recorre desde un punto que acelera para no cortar una curva en la largada.
            int start = 0;
            while (start < Count && Phase[start] != LinePhase.Accelerate) start++;
            if (start == Count) return;
            for (int n = 1; n <= Count; n++)
            {
                int i = (start + n) % Count;
                if (Phase[i] == LinePhase.Accelerate || Phase[(i - 1 + Count) % Count] != LinePhase.Accelerate) continue;
                int length = 0;
                float min = Speed[i];
                int apex = i;
                bool brakes = false;
                while (Phase[(i + length) % Count] != LinePhase.Accelerate && length < Count)
                {
                    int m = (i + length) % Count;
                    if (Speed[m] < min) { min = Speed[m]; apex = m; }
                    brakes |= Phase[m] == LinePhase.Brake;
                    length++;
                }
                if (!brakes) continue;
                float drop = Speed[i] - min;
                BrakeDrops.Add(drop);
                Apexes.Add(apex);
                float strength = Math.Min(1f, drop / 25f);
                for (int m = 0; m < length; m++)
                    if (Phase[(i + m) % Count] == LinePhase.Brake) BrakeStrength[(i + m) % Count] = strength;
            }
        }

        /// <summary>Distancia de frenada de v0 a v1: d = (v0² − v1²) / (2·μ·g).</summary>
        public float BrakingDistance(float v0, float v1) => (v0 * v0 - v1 * v1) / (2f * BrakeDecel);

        /// <summary>Caída de velocidad de cada zona de frenada (m/s), en el orden del recorrido.</summary>
        public System.Collections.Generic.List<float> BrakeDrops { get; } = new System.Collections.Generic.List<float>();

        /// <summary>Punto de menor velocidad (vértice) de cada zona de frenada, en el mismo orden que BrakeDrops.</summary>
        public System.Collections.Generic.List<int> Apexes { get; } = new System.Collections.Generic.List<int>();

        /// <summary>Curvas que obligan a frenar más de <paramref name="minDrop"/> m/s.</summary>
        public int CountCorners(float minDrop)
        {
            int count = 0;
            foreach (float drop in BrakeDrops) if (drop > minDrop) count++;
            return count;
        }

        private static float[] Smooth(float[] x, int half)
        {
            int n = x.Length;
            var y = new float[n];
            for (int i = 0; i < n; i++)
            {
                float sum = 0f;
                for (int d = -half; d <= half; d++) sum += x[((i + d) % n + n) % n];
                y[i] = sum / (2 * half + 1);
            }
            return y;
        }
    }
}
