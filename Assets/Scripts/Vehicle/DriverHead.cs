using HotLaps.Physics;
using HotLaps.Track;
using UnityEngine;

namespace HotLaps.Vehicle
{
    /// <summary>
    /// Movimiento de la cabeza del piloto (D13): se va con las G y mira hacia el vértice de la curva que viene.
    /// Lo usan la cámara de casco y el muñeco. No toca la física.
    /// </summary>
    [DefaultExecutionOrder(-10)]   // antes que la cámara y el muñeco
    public sealed class DriverHead : MonoBehaviour
    {
        public const float MaxLookYaw = 35f;   // grados
        private const float Smooth = 0.15f;    // s, filtro de la aceleración y de la mirada
        private const float ApexRange = 120f;  // m: más lejos que esto no se mira el vértice
        private const float LookAhead = 35f;   // m: sin vértice cerca, se mira la pista más adelante

        public CarController Car;

        /// <summary>Aceleración filtrada en el espacio del auto (m/s²): x lateral (derecha +), z longitudinal.</summary>
        public Vector3 Acceleration { get; private set; }
        /// <summary>Corrimiento de la cabeza respecto de su lugar (m, espacio del auto).</summary>
        public Vector3 Offset { get; private set; }
        /// <summary>Giro de la cabeza: cabeceo, mirada al vértice e inclinación (grados).</summary>
        public Quaternion Rotation { get; private set; } = Quaternion.identity;

        private Rigidbody body;
        private TrackSession session;
        private RacingLineView line;
        private Vector3 lastVelocity;
        private float yaw;

        /// <summary>
        /// El cuello cede hacia afuera: la cabeza se corre y cabecea en contra de la aceleración.
        /// Por cada g: 3 cm de corrimiento, 4° de cabeceo al frenar o acelerar y 5° de inclinación en curva.
        /// </summary>
        public static (Vector3 offset, float pitch, float roll) Sway(Vector3 acceleration)
        {
            float lateral = Mathf.Clamp(acceleration.x / CarSpecs.Gravity, -1.5f, 1.5f);
            float longitudinal = Mathf.Clamp(acceleration.z / CarSpecs.Gravity, -1.5f, 1.5f);
            var offset = new Vector3(-0.03f * lateral, 0f, -0.03f * longitudinal);
            return (offset, -4f * longitudinal, 5f * lateral);
        }

        private void Start()
        {
            if (Car == null) Car = GetComponent<CarController>();
            body = GetComponent<Rigidbody>();
            session = FindFirstObjectByType<TrackSession>();
            line = FindFirstObjectByType<RacingLineView>();
        }

        private void FixedUpdate()
        {
            if (body == null) return;
            float dt = Time.fixedDeltaTime;
            Vector3 velocity = body.linearVelocity;
            Vector3 a = (velocity - lastVelocity) / dt;
            lastVelocity = velocity;
            if (a.sqrMagnitude > 900f) a = Vector3.zero;   // reubicación del auto, no una aceleración real
            Vector3 local = transform.InverseTransformDirection(a);
            Acceleration = Vector3.Lerp(Acceleration, local, 1f - Mathf.Exp(-dt / Smooth));
        }

        private void LateUpdate()
        {
            (Vector3 offset, float pitch, float roll) = Sway(Acceleration);
            Offset = offset;
            float target = 0f;
            if (session != null && session.Path != null && Car != null && Car.ForwardSpeed > 3f)
            {
                Vector3 local = transform.InverseTransformPoint(LookPoint());
                target = Mathf.Clamp(Mathf.Atan2(local.x, Mathf.Max(local.z, 1f)) * Mathf.Rad2Deg, -MaxLookYaw, MaxLookYaw);
            }
            yaw = Mathf.Lerp(yaw, target, 1f - Mathf.Exp(-Time.deltaTime / (2f * Smooth)));
            Rotation = Quaternion.Euler(pitch, yaw, roll);
        }

        /// <summary>El vértice que viene (trazada recomendada) o, si está lejos, la pista 35 m más adelante.</summary>
        private Vector3 LookPoint()
        {
            TrackPath path = session.Path;
            float s = session.Distance;
            float nearest = ApexRange;
            if (line != null && line.Line != null)
                foreach (int i in line.Line.Apexes)
                {
                    float ahead = path.WrapDistance(i * path.Step - s);
                    if (ahead > 5f && ahead < nearest) nearest = ahead;
                }
            if (nearest >= ApexRange) return path.PositionAt(path.WrapDistance(s + LookAhead));
            float at = path.WrapDistance(s + nearest);
            float offset = line.OffsetAt(path, at);
            return path.PositionAt(at) + path.Right(path.Wrap(Mathf.RoundToInt(at / path.Step))) * offset;
        }
    }
}
