namespace HotLaps.Wheel
{
    /// <summary>Se usa cuando no hay volante: guarda el último torque para mostrarlo y no hace nada más.</summary>
    public sealed class NullForceFeedback : IForceFeedback
    {
        public float LastTorque { get; private set; }

        public bool Connect() => false;
        public void SetTorque(float normalized) => LastTorque = normalized;
        public void Stop() => LastTorque = 0f;
    }
}
