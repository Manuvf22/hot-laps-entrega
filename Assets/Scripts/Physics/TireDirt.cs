using System;

namespace HotLaps.Physics
{
    /// <summary>
    /// Tierra pegada en la banda de rodadura, 0 (limpia) a 1 (cubierta). Se junta rodando fuera de la pista y se limpia
    /// rodando sobre asfalto; sucia, la cubierta pierde hasta un 15 % de μ.
    /// </summary>
    public static class TireDirt
    {
        public const float DirtyDistance = 30f;    // m fuera de la pista para ensuciarse del todo
        public const float CleanDistance = 400f;   // m de asfalto para limpiarse del todo
        public const float MaxGripLoss = 0.15f;

        /// <summary>d' = d ± recorrido / distancia característica, entre 0 y 1. Recorrido en m.</summary>
        public static float Step(float dirt, bool offTrack, float distance)
        {
            float next = dirt + Math.Abs(distance) / (offTrack ? DirtyDistance : -CleanDistance);
            return Math.Max(0f, Math.Min(1f, next));
        }

        /// <summary>Factor de agarre: 1 − 0,15 · d.</summary>
        public static float GripFactor(float dirt) => 1f - MaxGripLoss * Math.Max(0f, Math.Min(1f, dirt));
    }
}
