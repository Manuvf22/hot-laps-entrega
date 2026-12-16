namespace HotLaps.Wheel
{
    /// <summary>Salida de fuerza al volante. El juego nunca depende de que exista uno.</summary>
    public interface IForceFeedback
    {
        bool Connect();
        /// <summary>Torque normalizado −1..1 (positivo = gira a la derecha).</summary>
        void SetTorque(float normalized);
        void Stop();
    }
}
