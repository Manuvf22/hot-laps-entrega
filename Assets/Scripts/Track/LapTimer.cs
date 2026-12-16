using System;

namespace HotLaps.Track
{
    public struct LapResult
    {
        public int Number;
        public float Time;              // s
        public float[] Sectors;         // s, tres sectores
        public bool Valid;
        public string InvalidReason;
    }

    /// <summary>
    /// Cronometraje por distancia recorrida sobre la línea central (R5).
    /// Puertas: 0 = meta, 1 y 2 = intermedios. La vuelta cuenta solo si se pasan en orden y hacia adelante.
    /// El instante de cruce se interpola: t = t0 + Δt·(g − s0)/Δs, así hay milésimas aunque el paso sea de 5 ms.
    /// </summary>
    public sealed class LapTimer
    {
        /// <summary>Un salto mayor en un paso no es movimiento sino un reposicionamiento (m).</summary>
        public const float MaxStepDistance = 30f;

        public readonly float TrackLength;
        public readonly float[] Gates;   // distancias s de meta, intermedio 1 e intermedio 2

        public bool Running { get; private set; }
        public int LapNumber { get; private set; }          // vuelta en curso (1 = primera cronometrada)
        public float LapStartTime { get; private set; }
        public bool CurrentInvalid { get; private set; }
        public string InvalidReason { get; private set; } = "";
        public float[] CurrentSectors { get; } = { float.NaN, float.NaN, float.NaN };
        public LapResult? LastLap { get; private set; }
        public LapResult? BestLap { get; private set; }
        public float[] BestSectors { get; } = { float.NaN, float.NaN, float.NaN };
        public float LapDistance { get; private set; }      // m recorridos en la vuelta en curso

        /// <summary>Se cerró una vuelta al cruzar meta (válida o no). Se avisa antes de abrir la siguiente.</summary>
        public event Action<LapResult> LapCompleted;
        /// <summary>Arrancó una vuelta: número y tiempo de simulación del cruce (s).</summary>
        public event Action<int, float> LapStarted;

        private int nextGate;
        private float lastSplitTime;
        private float[] profile;        // tiempo de vuelta en cada metro de la vuelta en curso
        private float[] bestProfile;
        private int profileFilled;

        public LapTimer(float trackLength, float finish, float split1, float split2)
        {
            TrackLength = trackLength;
            Gates = new[] { finish, split1, split2 };
            profile = new float[(int)Math.Ceiling(trackLength) + 2];
        }

        public float CurrentLapTime(float now) => Running ? now - LapStartTime : 0f;

        /// <summary>Marca la vuelta en curso como inválida (límites de pista, contramano, volver a la pista).</summary>
        public void Invalidate(string reason)
        {
            if (!Running || CurrentInvalid) return;
            CurrentInvalid = true;
            InvalidReason = reason;
        }

        /// <summary>Descarta la vuelta en curso (volver a boxes). La próxima pasada por meta abre la siguiente.</summary>
        public void Abort()
        {
            Running = false;
            CurrentInvalid = false;
            InvalidReason = "";
            for (int i = 0; i < 3; i++) CurrentSectors[i] = float.NaN;
            LapDistance = 0f;
        }

        /// <summary>Delta contra la mejor vuelta válida en el mismo metro de la vuelta (s). NaN si no hay.</summary>
        public float Delta(float now)
        {
            if (!Running || bestProfile == null) return float.NaN;
            float d = Math.Min(LapDistance, TrackLength - 1e-3f);
            int i = (int)d;
            float best = bestProfile[i] + (bestProfile[i + 1] - bestProfile[i]) * (d - i);
            return CurrentLapTime(now) - best;
        }

        /// <summary>Un paso: el auto fue de s0 (en t0) a s1 (en t1).</summary>
        public void Update(float s0, float s1, float t0, float t1)
        {
            float ds = Wrap(s1 - s0);
            if (ds > TrackLength * 0.5f) ds -= TrackLength;
            if (Math.Abs(ds) > MaxStepDistance)
            {
                Invalidate("reposicionado");
                return;
            }
            if (ds == 0f) return;

            // Puertas en el orden en que se cruzan dentro del paso (como mucho una o dos).
            for (int k = 0; k < 3; k++)
            {
                float g = Gates[k];
                if (ds > 0f)
                {
                    float u = Wrap(g - s0);          // metros hasta la puerta
                    if (u > 0f && u <= ds) ForwardCrossing(k, t0 + (t1 - t0) * u / ds);
                }
                else
                {
                    float v = Wrap(s0 - g);          // metros que hay que retroceder hasta la puerta
                    if (v < -ds) Invalidate("contramano");
                }
            }

            if (Running && ds > 0f) AdvanceProfile(s1, t1);
        }

        private void ForwardCrossing(int gate, float time)
        {
            if (!Running)
            {
                // La primera pasada por meta inicia el crono; la vuelta de salida no cuenta.
                if (gate == 0) StartLap(time, LapNumber + 1);
                return;
            }
            if (gate != nextGate)
            {
                // Saltearse una puerta (atajo o volver tras ir en contramano) invalida.
                Invalidate("puertas fuera de orden");
                return;
            }

            CurrentSectors[(gate + 2) % 3] = time - lastSplitTime;   // puerta 1 cierra S1, 2 cierra S2, meta cierra S3
            lastSplitTime = time;
            if (gate != 0)
            {
                nextGate = (gate + 1) % 3;
                return;
            }

            var lap = new LapResult
            {
                Number = LapNumber,
                Time = time - LapStartTime,
                Sectors = (float[])CurrentSectors.Clone(),
                Valid = !CurrentInvalid,
                InvalidReason = InvalidReason
            };
            LastLap = lap;
            if (lap.Valid)
            {
                for (int i = 0; i < 3; i++)
                    if (float.IsNaN(BestSectors[i]) || lap.Sectors[i] < BestSectors[i]) BestSectors[i] = lap.Sectors[i];
                if (BestLap == null || lap.Time < BestLap.Value.Time)
                {
                    BestLap = lap;
                    FinishProfile(lap.Time);
                    bestProfile = (float[])profile.Clone();
                }
            }
            LapCompleted?.Invoke(lap);
            StartLap(time, LapNumber + 1);
        }

        private void StartLap(float time, int number)
        {
            Running = true;
            LapNumber = number;
            LapStartTime = lastSplitTime = time;
            nextGate = 1;
            CurrentInvalid = false;
            InvalidReason = "";
            for (int i = 0; i < 3; i++) CurrentSectors[i] = float.NaN;
            LapDistance = 0f;
            lapDistanceTime = 0f;
            profile[0] = 0f;
            profileFilled = 0;
            LapStarted?.Invoke(number, time);
        }

        /// <summary>
        /// Guarda el tiempo de vuelta en cada metro entero que se pasó en este paso, interpolando
        /// linealmente entre (d0, t0) y (d1, t1). El delta compara contra esta tabla de la mejor vuelta.
        /// </summary>
        private void AdvanceProfile(float s1, float t1)
        {
            float distance = Wrap(s1 - Gates[0]);
            float lapTime = t1 - LapStartTime;
            if (distance <= LapDistance || distance - LapDistance > MaxStepDistance) return;
            int last = Math.Min((int)distance, profile.Length - 2);
            for (int m = profileFilled + 1; m <= last; m++)
            {
                float u = (m - LapDistance) / (distance - LapDistance);
                profile[m] = lapDistanceTime + (lapTime - lapDistanceTime) * u;
            }
            if (last > profileFilled) profileFilled = last;
            LapDistance = distance;
            lapDistanceTime = lapTime;
        }

        private float lapDistanceTime;

        private void FinishProfile(float lapTime)
        {
            for (int m = profileFilled + 1; m < profile.Length; m++) profile[m] = lapTime;
        }

        private float Wrap(float s) => ((s % TrackLength) + TrackLength) % TrackLength;
    }
}
