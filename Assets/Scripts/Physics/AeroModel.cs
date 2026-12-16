namespace HotLaps.Physics
{
    /// <summary>Arrastre aerodinámico (R3).</summary>
    public static class AeroModel
    {
        /// <summary>Módulo de la fuerza de arrastre (N): F = ½ · ρ · Cd·A · v².</summary>
        public static float DragForce(float dragArea, float speed)
        {
            return 0.5f * CarSpecs.AirDensity * dragArea * speed * speed;
        }
    }
}
