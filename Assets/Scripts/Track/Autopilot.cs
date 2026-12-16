using HotLaps.Physics;
using HotLaps.Vehicle;
using UnityEngine;
using UnityEngine.InputSystem;

namespace HotLaps.Track
{
    /// <summary>
    /// Piloto automático de depuración: sigue la línea central a velocidad limitada. Lo usan la tecla F9 y los tests.
    /// No es un piloto rápido: sirve para probar circuitos sin manejar.
    /// </summary>
    public static class Autopilot
    {
        public const float DefaultMaxSpeed = 60f / 3.6f;   // m/s
        private const float Mu = 0.65f;                     // adherencia supuesta para elegir la velocidad de curva
        private const float BrakeDecel = 4f;                // m/s² que se supone para frenar antes de una curva

        /// <summary>
        /// Dirección por persecución pura: apunta a un punto de la línea central a ld = 6 m + 0,45 s·v adelante,
        /// desplazado lateralTarget metros (positivo a la derecha). δ = atan(2·L·sen α / ld), con α el ángulo al punto
        /// visto desde el auto y L la distancia entre ejes.
        /// Velocidad objetivo: el mínimo entre maxSpeed y, en los próximos 150 m, √(v_curva² + 2·a·d) con v_curva = √(μ·g·R).
        /// </summary>
        public static CarControls Drive(TrackPath path, float s, Transform car, float speed, float maxSpeed, float lateralTarget = 0f)
        {
            float lookahead = 6f + 0.45f * speed;
            Vector3 forward = path.ForwardAt(s + lookahead);
            Vector3 right = Vector3.Cross(Vector3.up, forward).normalized;
            Vector3 target = path.PositionAt(s + lookahead) + right * lateralTarget;
            Vector3 local = car.InverseTransformPoint(target);
            float alpha = Mathf.Atan2(local.x, local.z);
            float delta = Mathf.Atan(2f * CarSpecs.Wheelbase * Mathf.Sin(alpha) / lookahead);
            float steer = Mathf.Clamp(delta / CarSpecs.MaxSteerAngle, -1f, 1f);

            float vTarget = maxSpeed;
            for (float d = 0f; d <= 150f; d += 2f)
            {
                float k = Mathf.Abs(path.Curvature(Mathf.RoundToInt((s + d) / path.Step)));
                if (k < 1e-4f) continue;
                float vCurve = Mathf.Sqrt(Mu * CarSpecs.Gravity / k);
                vTarget = Mathf.Min(vTarget, Mathf.Sqrt(vCurve * vCurve + 2f * BrakeDecel * d));
            }
            // Círculo de adherencia a ojo: con mucha dirección, poco acelerador y poco freno.
            float grip = Mathf.Clamp01(1.2f - 2f * Mathf.Abs(steer));
            return new CarControls
            {
                Steer = steer,
                Throttle = Mathf.Min(Mathf.Clamp01((vTarget - speed) * 0.3f), Mathf.Max(grip, 0.15f)),
                Brake = Mathf.Min(Mathf.Clamp01((speed - vTarget) * 0.3f), Mathf.Max(grip, 0.1f))
            };
        }
    
        /// <summary>
        /// Piloto rápido (Fase 9h): persecución pura sobre la trazada de mínima curvatura (desplazada offsetAt(s) de la
        /// central) y velocidad objetivo del perfil de la trazada multiplicada por speedFactor, mirando 0,3 s adelante
        /// para anticipar las frenadas. Acelerador y freno proporcionales al error de velocidad.
        /// </summary>
        public static CarControls DriveLine(TrackPath path, float s, Transform car, float speed, RacingLine line,
            System.Func<float, float> offsetAt, float speedFactor)
        {
            float lookahead = 5f + 0.35f * speed;
            float ahead = s + lookahead;
            Vector3 forward = path.ForwardAt(ahead);
            Vector3 right = Vector3.Cross(Vector3.up, forward).normalized;
            Vector3 target = path.PositionAt(ahead) + right * offsetAt(ahead);
            Vector3 local = car.InverseTransformPoint(target);
            float alpha = Mathf.Atan2(local.x, local.z);
            float delta = Mathf.Atan(2f * CarSpecs.Wheelbase * Mathf.Sin(alpha) / lookahead);
            float steer = Mathf.Clamp(delta / CarSpecs.MaxSteerAngle, -1f, 1f);

            int i = path.Wrap(Mathf.RoundToInt((s + 0.3f * speed) / path.Step));
            float vTarget = line.Speed[i] * speedFactor;
            float error = vTarget - speed;
            // Círculo de adherencia: con mucha dirección queda poco agarre para acelerar o frenar, así que los pedales
            // se limitan según |dirección| (sin esto sale de las curvas a fondo y trompea).
            // La carga lateral crece con v², así que a baja velocidad (arrancando) el límite casi no actúa.
            float steerUse = Mathf.Abs(steer) * Mathf.Clamp01(speed * speed / 225f);   // pleno desde 15 m/s
            return new CarControls
            {
                Steer = steer,
                Throttle = Mathf.Min(Mathf.Clamp01(error * 0.5f + 0.3f), Mathf.Max(0.15f, 1.1f - 1.6f * steerUse)),
                Brake = Mathf.Min(Mathf.Clamp01(-error * 0.5f), Mathf.Max(0.3f, 1.2f - 1.5f * steerUse))
            };
        }
}
}
