using UnityEngine;

namespace HotLaps.Vehicle
{
    /// <summary>
    /// Dónde va cada mano sobre el aro. El ángulo se mide desde arriba, horario visto por el piloto (grados): las nueve
    /// y cuarto son −90 y +90. La mano gira con el volante; cuando se aleja demasiado de su lugar, suelta, cruza y
    /// vuelve a agarrar (mano sobre mano), de a una.
    /// </summary>
    public sealed class WheelHands
    {
        private const float DownLimit = 100f, UpLimit = 130f;   // grados de giro antes de soltar (la que baja suelta antes)
        private const float Slip = 170f;          // la que no puede soltar todavía resbala acá
        private const float MoveTime = 0.2f;      // s en soltar, cruzar y agarrar
        private const float WheelSpeed = 900f;    // grados/s como mucho que siguen las manos (sin saltos)

        private struct Hand
        {
            public float Home, Offset;     // lugar de reposo y dónde agarra, en el sistema del volante
            public float From, Progress;   // cambio de agarre en curso: ángulo de partida y avance 0–1
            public bool Moving;
        }

        private readonly Hand[] hands = new Hand[2];
        private float wheel;

        /// <summary>Ángulo de cada mano desde arriba (0 = izquierda, 1 = derecha), en el espacio del auto.</summary>
        public float Angle(int i)
        {
            Hand h = hands[i];
            float held = h.Offset + wheel;
            return h.Moving ? Mathf.Lerp(h.From, held, Mathf.SmoothStep(0f, 1f, h.Progress)) : held;
        }

        /// <summary>0 = agarrando; 1 = a mitad de camino, separada del aro.</summary>
        public float Lift(int i) => hands[i].Moving ? Mathf.Sin(Mathf.PI * hands[i].Progress) : 0f;

        public WheelHands() => Reset(0f);

        public void Reset(float degrees)
        {
            wheel = degrees;
            for (int i = 0; i < 2; i++)
            {
                float home = i == 0 ? -90f : 90f;
                hands[i] = new Hand { Home = home, Offset = home - degrees };
            }
        }

        public void Update(float degrees, float dt)
        {
            wheel = Mathf.MoveTowards(wheel, degrees, WheelSpeed * dt);
            for (int i = 0; i < 2; i++)
                if (hands[i].Moving)
                {
                    hands[i].Progress += dt / MoveTime;
                    if (hands[i].Progress >= 1f) hands[i].Moving = false;
                }

            for (int i = 0; i < 2; i++)
            {
                ref Hand h = ref hands[i];
                if (h.Moving) continue;
                float delta = h.Offset + wheel - h.Home;
                if (!hands[1 - i].Moving)
                {
                    float side = Mathf.Sign(delta);
                    bool down = side == Mathf.Sign(h.Home);   // la derecha baja al girar a la derecha
                    if (Mathf.Abs(delta) > (down ? DownLimit : UpLimit))
                    {
                        // La que bajaba cruza por arriba al otro lado para tirar; la que subía vuelve abajo de su lado
                        Regrab(ref h, h.Home - side * (down ? 105f : 65f));
                        continue;
                    }
                    if (Mathf.Abs(wheel) < 45f && Mathf.Abs(delta) > 40f)
                    {
                        Regrab(ref h, h.Home);   // volante casi derecho: cada una a su lugar
                        continue;
                    }
                }
                h.Offset = h.Home + Mathf.Clamp(delta, -Slip, Slip) - wheel;
            }
        }

        private void Regrab(ref Hand h, float angle)
        {
            h.From = h.Offset + wheel;
            h.Offset = angle - wheel;
            h.Progress = 0f;
            h.Moving = true;
        }
    }
}
